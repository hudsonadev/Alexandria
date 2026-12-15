using System.Buffers;
using System.Security.Cryptography;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Parte 1 da restauracao (E6-3, ARCHITECTURE 5.5 passo 2, DATA-MODEL 6.3 e 6.4): prepara e verifica, numa area separada, tudo o que a
/// restauracao instalara. NUNCA toca em <c>dados\</c>, em <c>config.json</c> nem no banco aberto (a unica coisa lida do banco em uso e a
/// contagem para a tela "atual x backup"); grava so dentro de <c>restauracao-&lt;guid&gt;\</c>.
///
/// Ordem: (1) varre areas orfas; (2) abre o pacote e confere estrutura, manifesto e tamanhos declarados (a mesma inspecao do
/// <see cref="InspetorDeBackup"/>), sem gravar nada; (3) escolhe a pasta da area NO MESMO VOLUME de <c>dados\</c> (<c>temp\</c> se for o mesmo
/// volume; senao a raiz do aplicativo, ao lado de <c>dados\</c>; nunca em outro volume) e confere o espaco livre; (4) extrai o BANCO,
/// confere o SHA-256, roda integridade/chaves/FTS/identidade e confere o inventario contra o manifesto; (5) se o esquema do backup for mais
/// antigo, migra SO A COPIA (sem backup pre-migracao: a copia e descartavel, DATA-MODEL 6.4) e confere que passou na integridade e que
/// contagens e PDFs continuam os mesmos; (6) extrai os PDFs em fluxo, cada um conferido por SHA-256 durante a gravacao; (7) audita a area
/// (cada livro do banco tem o seu PDF ou consta como ausente; nada alem do esperado; nada de -wal/-shm; nenhum ponto de reanalise).
///
/// PDF no pacote que o banco do pacote nao conhece: RECUSADO como pacote inconsistente (nao ha como o aplicativo usar ou apagar um arquivo
/// que nenhum livro referencia). Livro do banco sem PDF no pacote e SEM registro em <c>ausentes</c>: recusado; COM registro (D3): aceito, vai em
/// <see cref="RestauracaoPreparada.Ausentes"/>.
///
/// Falha ou cancelamento apagam a area inteira (so a que ESTA execucao criou). O marcador <c>.preparando</c>, aberto com exclusao total
/// durante o preparo, impede que a varredura de outra execucao apague uma area em andamento.
/// </summary>
public sealed partial class PrepararRestauracao : IPrepararRestauracao
{
    public const string PrefixoDaArea = "restauracao-";
    public const string NomeDoDiario = "diario.json";
    public const string NomeDoMarcadorDeUso = ".preparando";
    internal const string NomeDaPastaDeDadosDaArea = "dados";
    private const string NomeDaPastaDeDados = NomeDaPastaDeDadosDaArea;

    private readonly PastasDoAplicativo _pastas;
    private readonly IBancoDeDados _banco;
    private readonly IReadOnlyList<ScriptDeMigracao> _scripts;
    private readonly TimeProvider _relogio;
    private readonly string _versaoDoApp;
    private readonly OpcoesDoBackup _opcoes;
    private readonly LeitorDePacote _leitor;
    private readonly ExtratorDoPacote _extrator;
    private readonly ILogger _log;

    public PrepararRestauracao(
        PastasDoAplicativo pastas, IBancoDeDados banco, IReadOnlyList<ScriptDeMigracao> scripts, TimeProvider relogio, string versaoDoApp,
        ILogger<PrepararRestauracao>? log = null)
        : this(pastas, banco, scripts, relogio, versaoDoApp, new OpcoesDoBackup(), log)
    {
    }

    internal PrepararRestauracao(
        PastasDoAplicativo pastas, IBancoDeDados banco, IReadOnlyList<ScriptDeMigracao> scripts, TimeProvider relogio, string versaoDoApp,
        OpcoesDoBackup opcoes, ILogger? log = null)
    {
        ArgumentNullException.ThrowIfNull(pastas);
        ArgumentNullException.ThrowIfNull(banco);
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentException.ThrowIfNullOrWhiteSpace(versaoDoApp);
        ArgumentNullException.ThrowIfNull(opcoes);
        if (scripts.Count == 0 || scripts.Select((s, i) => s.Versao == i + 1).Contains(false))
        {
            throw new ArgumentException("Os scripts devem ser nao vazios, em ordem e contiguos a partir da versao 1.", nameof(scripts));
        }

        _pastas = pastas;
        _banco = banco;
        _scripts = scripts;
        _relogio = relogio;
        _versaoDoApp = versaoDoApp;
        _opcoes = opcoes;
        _log = log ?? NullLogger.Instance;
        _leitor = new LeitorDePacote(opcoes, scripts[^1].Versao, _log);
        _extrator = new ExtratorDoPacote(opcoes);
    }

    public Task<Resultado<RestauracaoPreparada>> ExecutarAsync(string arquivoBackup, IProgress<ProgressoDaRestauracao>? progresso, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // E/S bloqueante de disco: sai da thread de quem chamou (a UI).
        return Task.Run(() => PrepararAsync(arquivoBackup, new Relator(progresso), ct), CancellationToken.None);
    }

    private static Resultado<RestauracaoPreparada> Falha(Erro erro) => Resultado<RestauracaoPreparada>.Falha(erro);

    private static Resultado<RestauracaoPreparada> Falha(CodigoErro codigo, string detalhe) => LeitorDePacote.Falha<RestauracaoPreparada>(codigo, detalhe);

    // ---------------------------------------------------------------- 1 a 3: pacote, local e espaco

    private async Task<Resultado<RestauracaoPreparada>> PrepararAsync(string arquivo, Relator relator, CancellationToken ct)
    {
        LimparAreasOrfas();
        if (CopiaAnteriorPendente.Existe(_pastas))
        {
            _log.LogWarning("Preparo recusado: ha uma dados.anterior pendente de uma troca que nao terminou");
            return Falha(CopiaAnteriorPendente.Erro());
        }

        relator.Relatar(EtapaDaRestauracao.Inspecionando, 0, 1, 0, 0);

        var aberto = _leitor.Abrir(arquivo, ct);
        if (aberto.Falhou)
        {
            return Falha(aberto.Erro);
        }

        using var pacote = aberto.Valor;
        var contagensAtuais = await ContarAtuaisAsync(ct).ConfigureAwait(false);
        var info = _leitor.MontarInfo(pacote, contagensAtuais);
        var manifesto = pacote.Exame.Manifesto;

        var local = EscolherPastaDaArea();
        if (local.Falhou)
        {
            return Falha(local.Erro);
        }

        var tamanhoDoBanco = manifesto.Arquivos.First(a => a.Caminho == ManifestoDoBackup.NomeDoBanco).Tamanho;
        var totalDoPacote = manifesto.Arquivos.Sum(a => a.Tamanho);
        var precisaMigrar = manifesto.VersaoEsquema < _leitor.VersaoDoEsquemaDoApp;
        // Migrar reescreve o banco (reconstrucao de tabela, indices): folga de mais uma copia dele.
        var exigido = totalDoPacote + _opcoes.MargemDeEspacoEmBytes + (precisaMigrar ? tamanhoDoBanco : 0);
        var volume = _opcoes.ConsultarVolume(local.Valor.Pasta);
        if (volume.EspacoLivreEmBytes is { } livre && livre < exigido)
        {
            return Falha(CodigosDeErro.ErroPadrao(
                CodigosDeErro.Restauracao.SemEspaco, new DetalheDoErro(SubcausaDoErro.EspacoInsuficienteParaPrepararRestauracao, exigido, livre)));
        }

        ct.ThrowIfCancellationRequested();
        relator.Relatar(EtapaDaRestauracao.Inspecionando, 1, 1, 0, 0);
        return await PrepararNaAreaAsync(pacote, info, local.Valor, relator, ct).ConfigureAwait(false);
    }

    private async Task<ContagensDoBackup?> ContarAtuaisAsync(CancellationToken ct)
    {
        try
        {
            return await _banco.ContarEmUsoAsync(ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FalhaDePersistenciaException or SqliteException)
        {
            _log.LogWarning(e, "Nao foi possivel contar o conteudo atual da biblioteca para o preparo da restauracao");
            return null;
        }
    }

    private sealed record LocalDaArea(string Pasta, bool NaRaizDoApp);

    /// <summary>
    /// A area tem que estar no mesmo volume de <c>dados\</c> (a troca da restauracao e uma renomeacao). Prefere <c>temp\</c>; se ela estiver em
    /// outro volume, usa a raiz do aplicativo (pasta irma de <c>dados\</c>); se nem isso, recusa. Nunca grava em outro volume.
    /// </summary>
    private Resultado<LocalDaArea> EscolherPastaDaArea()
    {
        try
        {
            if (Directory.Exists(_pastas.Dados) && (new DirectoryInfo(_pastas.Dados).Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return Indisponivel("a pasta de dados do aplicativo e um atalho do sistema de arquivos");
            }

            var volumeDosDados = _opcoes.IdentificarVolume(_pastas.Dados);
            if (volumeDosDados is null)
            {
                return Indisponivel("nao foi possivel identificar o volume da pasta de dados");
            }

            Directory.CreateDirectory(_pastas.Temporaria);
            if (string.Equals(_opcoes.IdentificarVolume(_pastas.Temporaria), volumeDosDados, StringComparison.OrdinalIgnoreCase))
            {
                return Resultado<LocalDaArea>.Ok(new LocalDaArea(_pastas.Temporaria, NaRaizDoApp: false));
            }

            if (string.Equals(_opcoes.IdentificarVolume(_pastas.Raiz), volumeDosDados, StringComparison.OrdinalIgnoreCase))
            {
                _log.LogInformation("A pasta temporaria esta em outro volume que os dados; a area de restauracao fica na raiz do aplicativo");
                return Resultado<LocalDaArea>.Ok(new LocalDaArea(_pastas.Raiz, NaRaizDoApp: true));
            }

            return Indisponivel("nao ha pasta do aplicativo no mesmo volume dos dados");
        }
        catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
        {
            _log.LogError(e, "A pasta temporaria do aplicativo nao esta disponivel para a restauracao");
            return Indisponivel("a pasta temporaria do aplicativo nao esta disponivel");
        }

        static Resultado<LocalDaArea> Indisponivel(string detalhe) => LeitorDePacote.Falha<LocalDaArea>(CodigosDeErro.Restauracao.FalhaNaArea, detalhe);
    }

    // ---------------------------------------------------------------- 4 a 7: a area

    private async Task<Resultado<RestauracaoPreparada>> PrepararNaAreaAsync(
        PacoteAberto pacote, InfoBackup info, LocalDaArea local, Relator relator, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var area = Path.Combine(local.Pasta, PrefixoDaArea + id.ToString("N"));
        var dadosDaArea = Path.Combine(area, NomeDaPastaDeDados);
        FileStream? marcador = null;
        var pronto = false;
        try
        {
            try
            {
                if (Directory.Exists(area) || File.Exists(area))
                {
                    throw new IOException("A area de restauracao ja existe.");
                }

                Directory.CreateDirectory(area);
                marcador = new FileStream(Path.Combine(area, NomeDoMarcadorDeUso), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
                Directory.CreateDirectory(dadosDaArea);
            }
            catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
            {
                _log.LogError(e, "Nao foi possivel criar a area de restauracao");
                return EhDiscoCheio(e)
                    ? Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.SemEspaco, new DetalheDoErro(SubcausaDoErro.DiscoCheioDuranteAGravacao)))
                    : Falha(CodigosDeErro.Restauracao.FalhaNaArea, "nao foi possivel criar a area de restauracao");
            }

            var preparada = await ExecutarNaAreaAsync(pacote, info, id, area, dadosDaArea, local.NaRaizDoApp, relator, ct).ConfigureAwait(false);
            if (preparada.Sucesso)
            {
                // Ate aqui o cancelamento vence: quem cancelou nao fica com uma area pronta que nao pediu para manter.
                ct.ThrowIfCancellationRequested();

                // A area pronta nao leva o marcador: so dados\ (o E6-4 acrescenta o diario).
                marcador.Dispose();
                marcador = null;
                File.Delete(Path.Combine(area, NomeDoMarcadorDeUso));
                pronto = true;
            }

            return preparada;
        }
        catch (FalhaNaGravacaoDaAreaException e)
        {
            _log.LogError(e.InnerException, "Falha de gravacao na area de restauracao");
            return EhDiscoCheio(e.InnerException!)
                ? Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.SemEspaco, new DetalheDoErro(SubcausaDoErro.DiscoCheioDuranteAGravacao)))
                : Falha(CodigosDeErro.Restauracao.FalhaNaArea, "nao foi possivel gravar na area de restauracao");
        }
        catch (FalhaNaLeituraDoPacoteException e)
        {
            _log.LogError(e.InnerException, "Falha de leitura do arquivo de backup durante o preparo");
            return Falha(CodigosDeErro.Restauracao.ArquivoInacessivel, "falha de leitura do arquivo de backup durante a extracao");
        }
        catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
        {
            _log.LogError(e, "Falha de arquivo ao fechar a area de restauracao");
            return Falha(CodigosDeErro.Restauracao.FalhaNaArea, "nao foi possivel concluir a area de restauracao");
        }
        finally
        {
            marcador?.Dispose();
            if (!pronto)
            {
                ApagarArea(area);
            }
        }
    }

    private async Task<Resultado<RestauracaoPreparada>> ExecutarNaAreaAsync(
        PacoteAberto pacote, InfoBackup info, Guid id, string area, string dadosDaArea, bool naRaiz, Relator relator, CancellationToken ct)
    {
        var manifesto = pacote.Exame.Manifesto;
        var entradaDoBanco = manifesto.Arquivos.First(a => a.Caminho == ManifestoDoBackup.NomeDoBanco);
        var pdfs = manifesto.Arquivos.Where(a => a.Caminho != ManifestoDoBackup.NomeDoBanco).ToList();
        var buffer = ArrayPool<byte>.Shared.Rent(_opcoes.TamanhoDoBuffer);
        try
        {
            // ---- 4 e 5. banco: extrai, confere, verifica e (se preciso) migra a copia
            relator.Relatar(EtapaDaRestauracao.VerificandoBanco, 0, 1, 0, entradaDoBanco.Tamanho);
            var arquivoDoBanco = ExtratorDoPacote.ResolverDestino(dadosDaArea, entradaDoBanco.Caminho)!;
            long relatadoDoBanco = 0;
            var extraidoBanco = await ExtrairAsync(
                pacote, entradaDoBanco, dadosDaArea, buffer,
                bytes =>
                {
                    if (bytes - relatadoDoBanco >= _opcoes.PassoDoProgressoEmBytes)
                    {
                        relatadoDoBanco = bytes;
                        relator.Relatar(EtapaDaRestauracao.VerificandoBanco, 0, 1, bytes, entradaDoBanco.Tamanho);
                    }
                },
                ct).ConfigureAwait(false);
            if (extraidoBanco is { } erroDoBanco)
            {
                return Falha(erroDoBanco);
            }

            var bancoVerificado = await VerificarEMigrarBancoAsync(manifesto, arquivoDoBanco, ct).ConfigureAwait(false);
            if (bancoVerificado.Falhou)
            {
                return Falha(bancoVerificado.Erro);
            }

            relator.Relatar(EtapaDaRestauracao.VerificandoBanco, 1, 1, entradaDoBanco.Tamanho, entradaDoBanco.Tamanho);

            // ---- 6. PDFs
            var bytesTotais = pdfs.Sum(p => p.Tamanho);
            long gravados = 0;
            long relatadoDosPdfs = 0;
            relator.Relatar(EtapaDaRestauracao.Extraindo, 0, pdfs.Count, 0, bytesTotais);
            for (var i = 0; i < pdfs.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var atual = i;
                var extraido = await ExtrairAsync(
                    pacote, pdfs[i], dadosDaArea, buffer,
                    n =>
                    {
                        gravados += n;
                        if (gravados - relatadoDosPdfs >= _opcoes.PassoDoProgressoEmBytes)
                        {
                            relatadoDosPdfs = gravados;
                            relator.Relatar(EtapaDaRestauracao.Extraindo, atual, pdfs.Count, gravados, bytesTotais);
                        }
                    },
                    ct).ConfigureAwait(false);
                if (extraido is { } erro)
                {
                    return Falha(erro);
                }

                relator.Relatar(EtapaDaRestauracao.Extraindo, i + 1, pdfs.Count, gravados, bytesTotais);
            }

            // ---- 7. auditoria da area
            ct.ThrowIfCancellationRequested();
            relator.Relatar(EtapaDaRestauracao.Conferindo, 0, 1, 0, 0);
            var auditoria = AuditarArea(manifesto, bancoVerificado.Valor.Inventario, area, dadosDaArea, arquivoDoBanco);
            if (!auditoria.Vazio)
            {
                return Falha(LeitorDePacote.ErroDos(auditoria));
            }

            var shaDoBanco = await Sha256DoArquivoAsync(arquivoDoBanco, ct).ConfigureAwait(false);
            var tamanhoDoBancoPronto = new FileInfo(arquivoDoBanco).Length;
            var arquivos = new List<ArquivoPreparado> { new(ManifestoDoBackup.NomeDoBanco, tamanhoDoBancoPronto, shaDoBanco) };
            arquivos.AddRange(pdfs.Select(p => new ArquivoPreparado(p.Caminho, p.Tamanho, p.Sha256.ToLowerInvariant())));
            relator.Relatar(EtapaDaRestauracao.Conferindo, 1, 1, 0, 0);

            var inventario = bancoVerificado.Valor.Inventario;
            var preparada = new RestauracaoPreparada(
                id, area, dadosDaArea, naRaiz, info, manifesto.VersaoEsquema, inventario.VersaoDoEsquema, bancoVerificado.Valor.Migrado,
                inventario.Contagens, arquivos, manifesto.Ausentes, manifesto.Arquivos.Sum(a => a.Tamanho), _relogio.GetUtcNow());
            return Resultado<RestauracaoPreparada>.Ok(preparada);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Extrai uma entrada do pacote para a area; devolve o erro tipado se a entrada nao confere (null = ok).</summary>
    private async Task<Erro?> ExtrairAsync(
        PacoteAberto pacote, EntradaDoManifesto esperado, string dadosDaArea, byte[] buffer, Action<long> aoAvancar, CancellationToken ct)
    {
        long acumulado = 0;
        var problema = await _extrator.ExtrairAsync(
            pacote.Exame.PorNome[esperado.Caminho], esperado, dadosDaArea, buffer,
            n =>
            {
                acumulado += n;
                aoAvancar(acumulado);
            },
            ct).ConfigureAwait(false);
        if (problema is null)
        {
            return null;
        }

        var problemas = new ColetorDeProblemas();
        problemas.Add(esperado.Caminho, problema.Value.Descricao, problema.Value.Motivo);
        return LeitorDePacote.ErroDos(problemas);
    }

    // ---------------------------------------------------------------- banco: verificacao e migracao da copia

    private sealed record BancoVerificado(InventarioDoBanco Inventario, bool Migrado);

    private async Task<Resultado<BancoVerificado>> VerificarEMigrarBancoAsync(ManifestoDoBackup manifesto, string arquivoDoBanco, CancellationToken ct)
    {
        var problemas = new ColetorDeProblemas();
        InventarioDoBanco inventario;
        try
        {
            var integridade = await _banco.VerificarIntegridadeAsync(arquivoDoBanco, ct).ConfigureAwait(false);
            if (!integridade.Integro)
            {
                foreach (var p in integridade.Problemas.Take(10))
                {
                    problemas.Add(ManifestoDoBackup.NomeDoBanco, $"checagem do banco: {p}");
                }

                return Resultado<BancoVerificado>.Falha(LeitorDePacote.ErroDos(problemas));
            }

            inventario = await _banco.LerInventarioAsync(arquivoDoBanco, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FalhaDePersistenciaException or SqliteException)
        {
            _log.LogError(e, "O banco do pacote nao pode ser verificado");
            problemas.Add(ManifestoDoBackup.NomeDoBanco, "o SQLite nao conseguiu ler o banco do pacote");
            return Resultado<BancoVerificado>.Falha(LeitorDePacote.ErroDos(problemas));
        }

        ExameDoPacote.ConferirBancoContraManifesto(inventario, manifesto, problemas);
        if (!problemas.Vazio)
        {
            return Resultado<BancoVerificado>.Falha(LeitorDePacote.ErroDos(problemas));
        }

        if (inventario.VersaoDoEsquema >= _leitor.VersaoDoEsquemaDoApp)
        {
            return Resultado<BancoVerificado>.Ok(new BancoVerificado(inventario, Migrado: false));
        }

        ct.ThrowIfCancellationRequested();
        var migrado = await MigrarACopiaAsync(manifesto, arquivoDoBanco, inventario, ct).ConfigureAwait(false);
        return migrado.Falhou ? Resultado<BancoVerificado>.Falha(migrado.Erro) : Resultado<BancoVerificado>.Ok(new BancoVerificado(migrado.Valor, Migrado: true));
    }

    /// <summary>Migra o banco EXTRAIDO (nunca o em uso) ate a versao do aplicativo e prova que nada se perdeu.</summary>
    private async Task<Resultado<InventarioDoBanco>> MigrarACopiaAsync(
        ManifestoDoBackup manifesto, string arquivoDoBanco, InventarioDoBanco antes, CancellationToken ct)
    {
        try
        {
            var migrador = new MigradorDeBanco(new FabricaDeConexaoSqlite(arquivoDoBanco), _scripts, _relogio, _versaoDoApp);
            migrador.Migrar();
            NormalizarJournal(arquivoDoBanco);
        }
        catch (FalhaDeMigracaoException e)
        {
            _log.LogError(e, "A migracao da copia do banco restaurado falhou");
            return MigracaoFalhou($"motivo {e.Motivo}" + (e.Versao is { } v ? $" na migracao {v}" : string.Empty));
        }
        catch (SqliteException e)
        {
            _log.LogError(e, "A migracao da copia do banco restaurado falhou no SQLite");
            return MigracaoFalhou($"o SQLite recusou a migracao (codigo {e.SqliteErrorCode})");
        }

        ct.ThrowIfCancellationRequested();
        ResultadoDeIntegridade integridade;
        InventarioDoBanco depois;
        try
        {
            integridade = await _banco.VerificarIntegridadeAsync(arquivoDoBanco, ct).ConfigureAwait(false);
            depois = await _banco.LerInventarioAsync(arquivoDoBanco, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FalhaDePersistenciaException or SqliteException)
        {
            _log.LogError(e, "O banco migrado nao pode ser verificado");
            return MigracaoFalhou("o SQLite nao conseguiu ler o banco migrado");
        }

        if (!integridade.Integro)
        {
            return MigracaoFalhou("o banco migrado nao passou nas checagens de integridade");
        }

        if (depois.VersaoDoEsquema != _leitor.VersaoDoEsquemaDoApp)
        {
            return MigracaoFalhou($"o banco migrado ficou no esquema {depois.VersaoDoEsquema}");
        }

        var m = manifesto.Contagens;
        var k = depois.Contagens;
        if (k.Livros != m.Livros || k.Marcadores != m.Marcadores || k.Destaques != m.Destaques || k.Notas != m.Notas)
        {
            return MigracaoFalhou("a migracao alterou as contagens de livros, marcadores, destaques ou notas");
        }

        var arquivosAntes = antes.Arquivos.Select(a => (a.CaminhoRelativo, a.TamanhoEmBytes, a.Sha256)).Order().ToList();
        var arquivosDepois = depois.Arquivos.Select(a => (a.CaminhoRelativo, a.TamanhoEmBytes, a.Sha256)).Order().ToList();
        return arquivosAntes.SequenceEqual(arquivosDepois)
            ? Resultado<InventarioDoBanco>.Ok(depois)
            : MigracaoFalhou("a migracao alterou a lista de PDFs do banco");

    }

    /// <summary>
    /// O migrador deixa o banco em WAL; a copia que o E6-4 vai renomear fica como o snapshot de um backup: checkpoint total e journal
    /// "delete", sem -wal nem -shm ao lado (um -wal alheio ao lado do .db restaurado corromperia o banco, DATA-MODEL 6.4).
    /// </summary>
    private static void NormalizarJournal(string arquivoDoBanco)
    {
        using var conexao = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = arquivoDoBanco,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
        }.ToString());
        conexao.Open();
        using var comando = conexao.CreateCommand();
        comando.CommandText = "PRAGMA wal_checkpoint(TRUNCATE); PRAGMA journal_mode = DELETE;";
        comando.ExecuteNonQuery();
    }

    private static Resultado<InventarioDoBanco> MigracaoFalhou(string detalhe) =>
        LeitorDePacote.Falha<InventarioDoBanco>(CodigosDeErro.Restauracao.MigracaoFalhou, detalhe);

    // ---------------------------------------------------------------- 7. auditoria da area

    /// <summary>
    /// O que esta em disco na area tem que ser exatamente o esperado: cada arquivo do manifesto com o tamanho certo, cada livro do banco com o
    /// seu PDF (ou na lista de ausentes), nada alem disso (nem -wal/-shm/-journal), nenhum ponto de reanalise, e na raiz da area so dados\
    /// (e o marcador de uso). Nao le o conteudo dos PDFs (ja conferidos por SHA-256 ao extrair).
    /// </summary>
    private static ColetorDeProblemas AuditarArea(ManifestoDoBackup manifesto, InventarioDoBanco inventario, string area, string dadosDaArea, string arquivoDoBanco)
    {
        var problemas = new ColetorDeProblemas();
        var esperados = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var arquivo in manifesto.Arquivos)
        {
            var destino = ExtratorDoPacote.ResolverDestino(dadosDaArea, arquivo.Caminho);
            if (destino is null)
            {
                problemas.Add(arquivo.Caminho, "o caminho da entrada nao segue o layout do backup", MotivoDaRecusa.Hostil);
                continue;
            }

            esperados[destino] = arquivo.Tamanho;
        }

        // O banco migrado muda de tamanho de proposito (o hash do extraido ja foi conferido antes da migracao): vale o que esta no disco.
        if (File.Exists(arquivoDoBanco) && ExtratorDoPacote.ResolverDestino(dadosDaArea, ManifestoDoBackup.NomeDoBanco) is { } destinoDoBanco)
        {
            esperados[destinoDoBanco] = new FileInfo(arquivoDoBanco).Length;
        }

        var ausentes = new HashSet<string>(manifesto.Ausentes, StringComparer.Ordinal);
        foreach (var livro in inventario.Arquivos.Where(a => !ausentes.Contains(a.CaminhoRelativo)))
        {
            var destino = ExtratorDoPacote.ResolverDestino(dadosDaArea, livro.CaminhoRelativo);
            if (destino is null || !File.Exists(destino))
            {
                problemas.Add(livro.CaminhoRelativo, "o livro do banco nao tem o PDF na area preparada");
            }
        }

        try
        {
            foreach (var entrada in new DirectoryInfo(area).EnumerateFileSystemInfos())
            {
                if (entrada.Name is not (NomeDaPastaDeDados or NomeDoMarcadorDeUso))
                {
                    problemas.Add(null, "a area de restauracao tem um item que nao deveria estar la");
                }
            }

            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Percorrer(new DirectoryInfo(dadosDaArea), esperados, vistos, problemas);
            var faltando = esperados.Keys.Count(k => !vistos.Contains(k));
            if (faltando > 0)
            {
                problemas.Add(null, $"faltam {faltando} arquivo(s) na area preparada");
            }
        }
        catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
        {
            problemas.Add(null, "nao foi possivel conferir a area preparada");
        }

        return problemas;
    }

    private static void Percorrer(DirectoryInfo pasta, Dictionary<string, long> esperados, HashSet<string> vistos, ColetorDeProblemas problemas)
    {
        foreach (var item in pasta.EnumerateFileSystemInfos())
        {
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                problemas.Add(null, "a area preparada tem um atalho do sistema de arquivos (link simbolico ou junction)", MotivoDaRecusa.Hostil);
                continue;
            }

            if (item is DirectoryInfo subpasta)
            {
                Percorrer(subpasta, esperados, vistos, problemas);
                continue;
            }

            var arquivo = (FileInfo)item;
            if (!esperados.TryGetValue(arquivo.FullName, out var tamanho))
            {
                problemas.Add(null, "a area preparada tem um arquivo que o manifesto nao descreve");
            }
            else if (arquivo.Length != tamanho)
            {
                problemas.Add(null, "um arquivo da area preparada nao tem o tamanho do manifesto");
            }
            else
            {
                vistos.Add(arquivo.FullName);
            }
        }
    }

    private static async Task<string> Sha256DoArquivoAsync(string caminho, CancellationToken ct)
    {
        await using var fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan | FileOptions.Asynchronous);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(fluxo, ct).ConfigureAwait(false));
    }

    // ---------------------------------------------------------------- limpeza

    private static bool EhDiscoCheio(Exception e) => ExtratorDoPacote.EhDiscoCheio(e);

    /// <summary>Apaga a area criada por ESTA execucao (melhor esforco, 3 tentativas: antivirus e indexador seguram arquivo por um instante).</summary>
    private void ApagarArea(string area)
    {
        for (var tentativa = 1; tentativa <= 3; tentativa++)
        {
            try
            {
                if (Directory.Exists(area))
                {
                    Directory.Delete(area, recursive: true);
                }

                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (tentativa == 3)
                {
                    _log.LogWarning(e, "Nao foi possivel apagar a area de restauracao; a varredura de areas orfas a removera depois");
                    return;
                }

                Thread.Sleep(100 * tentativa);
            }
        }
    }

    /// <summary>Politica de area orfa (execucao anterior morta): veja <see cref="AreasOrfasDeRestauracao"/>.</summary>
    internal int LimparAreasOrfas() => new AreasOrfasDeRestauracao(_pastas, _relogio, _opcoes.IdadeMinimaDaAreaOrfa, _log).Limpar();

    // ---------------------------------------------------------------- progresso

    /// <summary>Garante o progresso monotonico: a etapa nunca recua e, dentro dela, contagem e bytes nunca diminuem.</summary>
    private sealed class Relator
    {
        private readonly IProgress<ProgressoDaRestauracao>? _destino;
        private ProgressoDaRestauracao? _ultimo;

        public Relator(IProgress<ProgressoDaRestauracao>? destino) => _destino = destino;

        public void Relatar(EtapaDaRestauracao etapa, int atual, int total, long bytes, long bytesTotais)
        {
            if (_destino is null)
            {
                return;
            }

            bytes = Math.Min(bytes, Math.Max(bytesTotais, 0));
            if (_ultimo is { } anterior)
            {
                if (etapa < anterior.Etapa)
                {
                    return;
                }

                if (etapa == anterior.Etapa)
                {
                    atual = Math.Max(atual, anterior.Atual);
                    bytes = Math.Max(bytes, anterior.BytesProcessados);
                }
            }

            var novo = new ProgressoDaRestauracao(etapa, atual, total, bytes, bytesTotais);
            if (novo == _ultimo)
            {
                return;
            }

            _ultimo = novo;
            _destino.Report(novo);
        }
    }
}
