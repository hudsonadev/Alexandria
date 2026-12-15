using System.Diagnostics;
using System.IO.Compression;
using System.Security;
using System.Text.RegularExpressions;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Backup (E6-1, ARCHITECTURE 5.4): snapshot do banco em uso, PDFs da biblioteca e manifesto, num unico ZIP
/// <c>ALEXANDRIA-AAAA-MM-DD-HHmm.alexandria-backup</c> na pasta de destino.
///
/// Pacote (espelha dados\, que e a unidade de backup): <c>alexandria.db</c>, <c>livros/&lt;id&gt;/&lt;nome&gt;.pdf</c> e <c>manifesto.json</c>
/// (gravado por ultimo, porque leva o hash de todo o resto). Nao entram config.json, logs, temp, -wal/-shm, copias pre-migracao nem PDF que
/// o banco nao conheca. Os PDFs do pacote sao os do snapshot (o que o banco sabia naquele instante).
///
/// Gravacao segura (E6-2): o pacote e escrito em <c>&lt;nome-final&gt;.partial</c> na pasta de destino (aberto com exclusao de
/// compartilhamento, nome ja resolvido contra colisao de final E de .partial), relido e verificado por inteiro
/// (<see cref="VerificadorDeBackup"/>: hash de cada entrada, manifesto, integridade do banco extraido) e SO ENTAO renomeado, sem
/// sobrescrever, para o nome final: o final ou nao existe ou e um pacote completo e verificado. Em qualquer falha ou cancelamento
/// ate a renomeacao, o .partial, a copia do banco e a extracao da verificacao sao apagados (pasta de destino e temp\ ficam como estavam).
/// Depois da renomeacao nao se cancela mais: o backup existe e o resultado e sucesso.
/// Ao iniciar, .partial orfao do proprio app no destino (execucao morta) e removido com criterio conservador (ver <see cref="LimparPartiaisOrfaos"/>).
/// </summary>
public sealed partial class CriarBackup : ICriarBackup
{
    public const int VersaoDoFormato = 1;

    private const int ErroDeDiscoCheio = 0x70;
    private const int ErroDeDiscoCheioNoHandle = 0x27;
    private const int ErroDeArquivoGrandeDemais = 0xDF;
    private const int SqliteFull = 13;

    private readonly PastasDoAplicativo _pastas;
    private readonly IBancoDeDados _banco;
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly TimeProvider _relogio;
    private readonly string _versaoDoApp;
    private readonly OpcoesDoBackup _opcoes;
    private readonly VerificadorDeBackup _verificador;
    private readonly ILogger<CriarBackup> _log;

    public CriarBackup(
        PastasDoAplicativo pastas, IBancoDeDados banco, IArmazenamentoArquivos armazenamento, TimeProvider relogio, string versaoDoApp,
        ILogger<CriarBackup>? log = null)
        : this(pastas, banco, armazenamento, relogio, versaoDoApp, new OpcoesDoBackup(), log)
    {
    }

    internal CriarBackup(
        PastasDoAplicativo pastas, IBancoDeDados banco, IArmazenamentoArquivos armazenamento, TimeProvider relogio, string versaoDoApp,
        OpcoesDoBackup opcoes, ILogger<CriarBackup>? log = null)
    {
        ArgumentNullException.ThrowIfNull(pastas);
        ArgumentNullException.ThrowIfNull(banco);
        ArgumentNullException.ThrowIfNull(armazenamento);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentException.ThrowIfNullOrWhiteSpace(versaoDoApp);
        ArgumentNullException.ThrowIfNull(opcoes);
        _pastas = pastas;
        _banco = banco;
        _armazenamento = armazenamento;
        _relogio = relogio;
        _versaoDoApp = versaoDoApp;
        _opcoes = opcoes;
        _verificador = new VerificadorDeBackup(pastas, banco, opcoes, log);
        _log = log ?? NullLogger<CriarBackup>.Instance;
    }

    public Task<Resultado<InfoBackup>> ExecutarAsync(string pastaDestino, IProgress<ProgressoBackup>? progresso, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Quase tudo aqui e E/S bloqueante de disco: sai da thread de quem chamou (a UI).
        return Task.Run(() => ExecutarAsync(pastaDestino, new Relator(progresso), ct), CancellationToken.None);
    }

    private async Task<Resultado<InfoBackup>> ExecutarAsync(string pastaDestino, Relator relator, CancellationToken ct)
    {
        var cronometro = Stopwatch.StartNew();
        var iniciadoEm = _relogio.GetUtcNow();

        var destino = ValidarDestino(pastaDestino);
        if (destino.Falhou)
        {
            return Resultado<InfoBackup>.Falha(destino.Erro);
        }

        LimparPartiaisOrfaos(destino.Valor);

        var pastaDoSnapshot = Path.Combine(_pastas.Temporaria, $"backup-{Guid.NewGuid():N}");
        Stream? saida = null;
        string? parcial = null; // so e apagado se FOI este backup que o criou
        try
        {
            ct.ThrowIfCancellationRequested();
            var reserva = ReservarNome(destino.Valor, iniciadoEm);
            if (reserva.Falhou)
            {
                return Resultado<InfoBackup>.Falha(reserva.Erro);
            }

            saida = reserva.Valor.Saida;
            parcial = reserva.Valor.CaminhoDoParcial;

            // 1. Snapshot do banco em uso, verificado na copia.
            relator.Relatar(EtapaDoBackup.Snapshot, 0, 1, 0, 0);
            var snapshot = await FazerSnapshotAsync(pastaDoSnapshot, ct).ConfigureAwait(false);
            if (snapshot.Falhou)
            {
                return Resultado<InfoBackup>.Falha(snapshot.Erro);
            }

            relator.Relatar(EtapaDoBackup.Snapshot, 1, 1, 0, 0);

            // 2. O que sera empacotado: so PDFs que o snapshot conhece e que estao no disco (D3: o resto vira "ausente").
            var plano = PlanejarPdfs(snapshot.Valor.Inventario);
            var bytesTotais = snapshot.Valor.Tamanho + plano.Presentes.Sum(p => p.Tamanho);
            var preparo = ConferirDestino(destino.Valor, bytesTotais);
            if (preparo.Falhou)
            {
                return Resultado<InfoBackup>.Falha(preparo.Erro);
            }

            // 3. Empacotamento em fluxo, no .partial.
            var empacotado = await EmpacotarAsync(saida, snapshot.Valor, plano, iniciadoEm, bytesTotais, relator, ct).ConfigureAwait(false);
            if (empacotado.Falhou)
            {
                return Resultado<InfoBackup>.Falha(empacotado.Erro);
            }

            await saida.FlushAsync(ct).ConfigureAwait(false);
            if (saida is FileStream arquivo)
            {
                arquivo.Flush(flushToDisk: true);
            }

            await saida.DisposeAsync().ConfigureAwait(false);
            saida = null;

            // 4. Verificacao profunda: o .partial ja fechado e reaberto, cada entrada relida contra o manifesto.
            var verificacao = await VerificarParcialAsync(parcial, empacotado.Valor.Manifesto, relator, ct).ConfigureAwait(false);
            if (verificacao.Falhou)
            {
                return Resultado<InfoBackup>.Falha(verificacao.Erro);
            }

            // 5. Nome definitivo. Ate o Move o backup e cancelavel; depois dele ja existe e o resultado e sucesso.
            relator.Relatar(EtapaDoBackup.Concluindo, 0, 1, 0, 0);
            var tamanhoDoPacote = new FileInfo(parcial).Length;
            var final = await PublicarAsync(parcial, destino.Valor, iniciadoEm, reserva.Valor.Ordem, ct).ConfigureAwait(false);
            if (final.Falhou)
            {
                return Resultado<InfoBackup>.Falha(final.Erro);
            }

            parcial = null; // o .partial virou o final: nao existe mais com aquele nome
            var m = empacotado.Valor.Manifesto;
            var info = new InfoBackup(
                final.Valor, tamanhoDoPacote, iniciadoEm, VersaoDoFormato, _versaoDoApp, snapshot.Valor.Inventario.VersaoDoEsquema,
                snapshot.Valor.Inventario.Contagens, m.Arquivos.Count - 1, m.Ausentes, m.Divergentes);
            relator.Relatar(EtapaDoBackup.Concluindo, 1, 1, 0, 0);
            _log.LogInformation(
                "Backup concluido: {Livros} livros, {Pdfs} PDFs, {Ausentes} ausentes, {Divergentes} divergentes, {Bytes} bytes, {Ms} ms",
                info.Contagens.Livros, info.PdfsNoPacote, info.Ausentes.Count, info.Divergentes.Count, info.TamanhoEmBytes, cronometro.ElapsedMilliseconds);
            return Resultado<InfoBackup>.Ok(info);
        }
        finally
        {
            if (saida is not null)
            {
                await saida.DisposeAsync().ConfigureAwait(false);
            }

            if (parcial is not null)
            {
                Apagar(parcial);
            }

            ApagarPasta(pastaDoSnapshot);
        }
    }

    // ---------------------------------------------------------------- verificacao

    private async Task<Resultado> VerificarParcialAsync(string parcial, ManifestoDoBackup manifesto, Relator relator, CancellationToken ct)
    {
        var relatorio = await _verificador.VerificarAsync(
            parcial, (atual, total, bytes, bytesTotais) => relator.Relatar(EtapaDoBackup.Verificando, atual, total, bytes, bytesTotais), ct).ConfigureAwait(false);
        if (relatorio.Falhou)
        {
            _log.LogError("A verificacao do backup nao pode ser concluida: {Codigo}", relatorio.Erro.Codigo.Valor);
            return Resultado.Falha(relatorio.Erro);
        }

        var r = relatorio.Valor;
        if (r.Integro && r.Entradas == manifesto.Arquivos.Count + 1)
        {
            return Resultado.Ok();
        }

        var problemas = r.Problemas.Count > 0
            ? r.Problemas
            : [new ProblemaDoBackup(null, $"o pacote tem {r.Entradas} entradas e o backup gravou {manifesto.Arquivos.Count + 1}")];
        _log.LogError("O pacote gravado foi recusado pela verificacao: {Problemas}", string.Join(" | ", problemas.Take(20)));
        var detalhe = string.Join("; ", problemas.Take(3));
        var restantes = problemas.Count + r.ProblemasOmitidos - Math.Min(3, problemas.Count);
        return Resultado.Falha(new Erro(
            CodigosDeErro.Backup.VerificacaoFalhou,
            $"{CodigosDeErro.MensagemPadrao(CodigosDeErro.Backup.VerificacaoFalhou)} Detalhe: {detalhe}{(restantes > 0 ? $" (e mais {restantes})" : string.Empty)}."));
    }

    // ---------------------------------------------------------------- destino

    private Resultado<string> ValidarDestino(string? pastaDestino)
    {
        if (string.IsNullOrWhiteSpace(pastaDestino))
        {
            return FalhaDe<string>(CodigosDeErro.Backup.DestinoInvalido, SubcausaDoErro.PastaNaoInformada);
        }

        string completo;
        try
        {
            if (!Path.IsPathFullyQualified(pastaDestino))
            {
                return FalhaDe<string>(CodigosDeErro.Backup.DestinoInvalido, SubcausaDoErro.CaminhoInvalido);
            }

            completo = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pastaDestino));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return FalhaDe<string>(CodigosDeErro.Backup.DestinoInvalido, SubcausaDoErro.CaminhoInvalido);
        }

        // A pasta do proprio aplicativo nunca e destino: config.json, logs e temp (limpo na partida) vivem nela, e dentro de dados\ o
        // pacote entraria no proximo backup.
        if (EstaDentro(_pastas.Raiz, completo))
        {
            return FalhaDe<string>(CodigosDeErro.Backup.DestinoInvalido, SubcausaDoErro.DentroDoAplicativo);
        }

        if (!Directory.Exists(completo))
        {
            return FalhaDe<string>(CodigosDeErro.Backup.DestinoInvalido, SubcausaDoErro.PastaInexistente);
        }

        return Resultado<string>.Ok(completo);
    }

    private Resultado ConferirDestino(string destino, long bytesDoPacote)
    {
        var volume = _opcoes.ConsultarVolume(destino);
        if (string.Equals(volume.SistemaDeArquivos, "FAT32", StringComparison.OrdinalIgnoreCase) && bytesDoPacote > _opcoes.LimiteDoArquivoNoFat32)
        {
            return Resultado.Falha(CodigosDeErro.ErroPadrao(
                CodigosDeErro.Backup.DestinoInvalido, new DetalheDoErro(SubcausaDoErro.ArquivoGrandeDemaisParaOVolume, bytesDoPacote, null)));
        }

        var necessario = bytesDoPacote + _opcoes.MargemDeEspacoEmBytes;
        if (volume.EspacoLivreEmBytes is { } livre && livre < necessario)
        {
            return Resultado.Falha(CodigosDeErro.ErroPadrao(
                CodigosDeErro.Backup.SemEspaco, new DetalheDoErro(SubcausaDoErro.EspacoInsuficienteNoDestino, necessario, livre)));
        }

        return Resultado.Ok();
    }

    // ---------------------------------------------------------------- snapshot

    private sealed record SnapshotPronto(string Arquivo, long Tamanho, InventarioDoBanco Inventario);

    private async Task<Resultado<SnapshotPronto>> FazerSnapshotAsync(string pasta, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(pasta);
            var arquivo = Path.Combine(pasta, ManifestoDoBackup.NomeDoBanco);
            await _banco.CriarSnapshotAsync(arquivo, ct).ConfigureAwait(false);

            var integridade = await _banco.VerificarIntegridadeAsync(arquivo, ct).ConfigureAwait(false);
            if (!integridade.Integro)
            {
                // As linhas do SQLite nao levam caminho: vao ao log para diagnostico.
                _log.LogError("O snapshot do banco nao passou nas checagens: {Problemas}", string.Join(" | ", integridade.Problemas.Take(10)));
                return FalhaDe<SnapshotPronto>(CodigosDeErro.Backup.FalhaNoSnapshot);
            }

            var inventario = await _banco.LerInventarioAsync(arquivo, ct).ConfigureAwait(false);
            return Resultado<SnapshotPronto>.Ok(new SnapshotPronto(arquivo, new FileInfo(arquivo).Length, inventario));
        }
        catch (Exception e) when (e is FalhaDePersistenciaException or SqliteException or IOException or UnauthorizedAccessException or SecurityException)
        {
            _log.LogError(e, "A copia consistente do banco falhou");
            return EhDiscoCheio(e)
                ? FalhaDe<SnapshotPronto>(CodigosDeErro.Backup.SemEspaco, SubcausaDoErro.EspacoInsuficienteNaPastaDoAplicativo)
                : FalhaDe<SnapshotPronto>(CodigosDeErro.Backup.FalhaNoSnapshot);
        }
    }

    // ---------------------------------------------------------------- empacotamento

    private sealed record PdfParaEmpacotar(ArquivoDoInventario Esperado, string CaminhoNoDisco, long Tamanho);

    private sealed record PlanoDosPdfs(List<PdfParaEmpacotar> Presentes, List<string> Ausentes);

    private PlanoDosPdfs PlanejarPdfs(InventarioDoBanco inventario)
    {
        var presentes = new List<PdfParaEmpacotar>();
        var ausentes = new List<string>();
        foreach (var arquivo in inventario.Arquivos)
        {
            // ResolverCaminho valida o formato exato livros/<id>/<nome> (sem '..', unidade, '\' ou ponto de reanalise). O que nao passa
            // nao pode ser lido com seguranca: conta como ausente em vez de abortar o backup inteiro (D3).
            var resolvido = _armazenamento.ResolverCaminho(arquivo.CaminhoRelativo);
            if (resolvido.Falhou || !NomeDeEntradaDoPacote.EhSeguro(arquivo.CaminhoRelativo) || !File.Exists(resolvido.Valor))
            {
                ausentes.Add(arquivo.CaminhoRelativo);
                continue;
            }

            try
            {
                presentes.Add(new PdfParaEmpacotar(arquivo, resolvido.Valor, new FileInfo(resolvido.Valor).Length));
            }
            catch (Exception e) when (EhFalhaDeArquivo(e))
            {
                ausentes.Add(arquivo.CaminhoRelativo);
            }
        }

        return new PlanoDosPdfs(presentes, ausentes);
    }

    private sealed record Empacotado(ManifestoDoBackup Manifesto);

    private async Task<Resultado<Empacotado>> EmpacotarAsync(
        Stream saida, SnapshotPronto snapshot, PlanoDosPdfs plano, DateTimeOffset criadoEm, long bytesTotais, Relator relator, CancellationToken ct)
    {
        var entradas = new List<EntradaDoManifesto>();
        var ausentes = new List<string>(plano.Ausentes);
        var divergentes = new List<string>();
        var totalDeArquivos = 1 + plano.Presentes.Count;
        long gravados = 0;
        long ultimoRelato = 0;

        void AoGravar(int bloco)
        {
            gravados += bloco;
            if (gravados - ultimoRelato >= _opcoes.PassoDoProgressoEmBytes)
            {
                ultimoRelato = gravados;
                relator.Relatar(EtapaDoBackup.Empacotando, entradas.Count, totalDeArquivos, gravados, bytesTotais);
            }
        }

        try
        {
            relator.Relatar(EtapaDoBackup.Empacotando, 0, totalDeArquivos, 0, bytesTotais);
            using var pacote = new PacoteZip(saida, TimeZoneInfo.ConvertTime(criadoEm, _relogio.LocalTimeZone), _opcoes.TamanhoDoBuffer);

            await using (var banco = new FileStream(snapshot.Arquivo, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan | FileOptions.Asynchronous))
            {
                var gravada = await pacote.AdicionarAsync(ManifestoDoBackup.NomeDoBanco, banco, _opcoes.NivelDoBanco, AoGravar, ct).ConfigureAwait(false);
                entradas.Add(new EntradaDoManifesto(gravada.Nome, gravada.Tamanho, gravada.Sha256));
            }

            relator.Relatar(EtapaDoBackup.Empacotando, entradas.Count, totalDeArquivos, gravados, bytesTotais);

            var processados = 1;
            foreach (var pdf in plano.Presentes)
            {
                Stream origem;
                try
                {
                    origem = _opcoes.AbrirPdf(pdf.CaminhoNoDisco);
                }
                catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
                {
                    ausentes.Add(pdf.Esperado.CaminhoRelativo); // sumiu entre o planejamento e a leitura
                    processados++;
                    continue;
                }
                catch (Exception e) when (EhFalhaDeArquivo(e))
                {
                    throw new FalhaDeLeituraDaOrigemException(e);
                }

                await using (origem.ConfigureAwait(false))
                {
                    var gravada = await pacote.AdicionarAsync(pdf.Esperado.CaminhoRelativo, origem, _opcoes.NivelDosPdfs, AoGravar, ct).ConfigureAwait(false);
                    entradas.Add(new EntradaDoManifesto(gravada.Nome, gravada.Tamanho, gravada.Sha256));
                    if (!string.Equals(gravada.Sha256, pdf.Esperado.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        divergentes.Add(pdf.Esperado.CaminhoRelativo);
                    }
                }

                processados++;
                relator.Relatar(EtapaDoBackup.Empacotando, processados, totalDeArquivos, gravados, bytesTotais);
            }

            var manifesto = ManifestoDoBackup.Criar(
                criadoEm, _versaoDoApp, snapshot.Inventario.VersaoDoEsquema, snapshot.Inventario.Contagens, entradas, ausentes, divergentes);
            await pacote.AdicionarBytesAsync(ManifestoDoBackup.NomeDaEntrada, manifesto.ParaBytes(), _opcoes.NivelDoBanco, ct).ConfigureAwait(false);
            relator.Relatar(EtapaDoBackup.Empacotando, totalDeArquivos, totalDeArquivos, bytesTotais, bytesTotais);
            return Resultado<Empacotado>.Ok(new Empacotado(manifesto));
        }
        catch (FalhaDeLeituraDaOrigemException e)
        {
            _log.LogError(e.InnerException, "Falha ao ler um arquivo para o backup");
            return FalhaDe<Empacotado>(CodigosDeErro.Backup.FalhaAoEmpacotar);
        }
        catch (Exception e) when (EhFalhaDeArquivo(e) || e is InvalidDataException)
        {
            _log.LogError(e, "Falha ao gravar o pacote de backup");
            return MapearFalhaDeEscrita<Empacotado>(e, aoCriar: false);
        }
    }

    // ---------------------------------------------------------------- nome, .partial e renomeacao

    private const string SufixoDoParcial = ".partial";
    private const int ErroDeViolacaoDeCompartilhamento = 0x20;
    private const int ErroDeViolacaoDeBloqueio = 0x21;

    [GeneratedRegex(@"^ALEXANDRIA-\d{4}-\d{2}-\d{2}-\d{4}(-\d+)?\.alexandria-backup\.partial$")]
    private static partial Regex PadraoDoParcialDoApp();

    private sealed record Reserva(string CaminhoDoParcial, Stream Saida, int Ordem);

    /// <summary>
    /// Escolhe o nome do backup e RESERVA o <c>.partial</c> correspondente criando-o (CreateNew, exclusao total): ordem 1 e o nome puro,
    /// depois -2, -3... Pula ordem cujo nome final ja existe ou cujo .partial ja existe (de outro backup em andamento, de outro processo
    /// ou orfao ainda nao limpo). A criacao atomica do .partial e o que impede dois backups simultaneos de escolherem o mesmo nome.
    /// </summary>
    private Resultado<Reserva> ReservarNome(string destino, DateTimeOffset instante)
    {
        var horaLocal = TimeZoneInfo.ConvertTime(instante, _relogio.LocalTimeZone);
        for (var ordem = 1; ordem <= NomeDoBackup.LimiteDeSufixo; ordem++)
        {
            var final = Path.Combine(destino, NomeDoBackup.Compor(horaLocal, ordem));
            var parcial = final + SufixoDoParcial;
            if (File.Exists(final) || File.Exists(parcial))
            {
                continue;
            }

            try
            {
                return Resultado<Reserva>.Ok(new Reserva(parcial, _opcoes.CriarSaida(parcial), ordem));
            }
            catch (IOException) when (File.Exists(parcial))
            {
                // Outro backup criou este .partial agora: proximo sufixo.
            }
            catch (Exception e) when (EhFalhaDeArquivo(e))
            {
                return MapearFalhaDeEscrita<Reserva>(e, aoCriar: true);
            }
        }

        return FalhaDe<Reserva>(CodigosDeErro.Backup.DestinoInvalido, SubcausaDoErro.NomesEsgotados);
    }

    /// <summary>
    /// Renomeia o <c>.partial</c> para o nome final SEM sobrescrever, na mesma pasta (mesmo volume): troca de nome atomica. Se o nome final
    /// apareceu no meio tempo (corrida com outro processo ou copia manual), tenta o proximo sufixo; a propria falha do Move por "ja existe"
    /// e a verificacao, entao nao ha janela entre checar e criar. Violacao de compartilhamento (antivirus, indexador segurando o arquivo
    /// por um instante) e repetida algumas vezes. O cancelamento so vale ANTES de cada tentativa de Move: um Move bem-sucedido nunca e desfeito.
    /// </summary>
    private async Task<Resultado<string>> PublicarAsync(string parcial, string destino, DateTimeOffset instante, int ordemInicial, CancellationToken ct)
    {
        var horaLocal = TimeZoneInfo.ConvertTime(instante, _relogio.LocalTimeZone);
        for (var ordem = ordemInicial; ordem <= NomeDoBackup.LimiteDeSufixo; ordem++)
        {
            var candidato = Path.Combine(destino, NomeDoBackup.Compor(horaLocal, ordem));
            for (var tentativa = 1; ; tentativa++)
            {
                ct.ThrowIfCancellationRequested();
                if (File.Exists(candidato))
                {
                    break; // proximo sufixo
                }

                try
                {
                    _opcoes.Mover(parcial, candidato);
                    return Resultado<string>.Ok(candidato);
                }
                catch (IOException) when (File.Exists(candidato) && File.Exists(parcial))
                {
                    break; // perdeu a corrida para outro backup no mesmo minuto: proximo sufixo
                }
                catch (IOException e) when (EhViolacaoDeCompartilhamento(e) && tentativa < _opcoes.TentativasDeRenomeacao)
                {
                    await Task.Delay(_opcoes.PausaEntreTentativasDeRenomeacao * tentativa, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception e) when (EhFalhaDeArquivo(e))
                {
                    _log.LogError(e, "Nao foi possivel dar o nome definitivo ao backup");
                    return MapearFalhaDeEscrita<string>(e, aoCriar: false);
                }
            }
        }

        return FalhaDe<string>(CodigosDeErro.Backup.DestinoInvalido, SubcausaDoErro.NomesEsgotados);
    }

    private static bool EhViolacaoDeCompartilhamento(IOException e) =>
        (e.HResult & 0xFFFF) is ErroDeViolacaoDeCompartilhamento or ErroDeViolacaoDeBloqueio;

    /// <summary>
    /// Politica de .partial orfao (execucao anterior morta no mesmo destino). CONSERVADORA: so remove um arquivo se TODAS as condicoes valem:
    /// (1) e um arquivo comum (nao pasta, nao atalho/ponto de reanalise) com nome EXATO do padrao que este app gera
    /// (<c>ALEXANDRIA-AAAA-MM-DD-HHmm[-n].alexandria-backup.partial</c>); (2) a ultima gravacao e mais velha que
    /// <see cref="OpcoesDoBackup.IdadeMinimaDoPartialOrfao"/> (10 min: cobre a fresta entre o fim da escrita e a reabertura da verificacao em
    /// outro processo); (3) abre com exclusao total (nenhum outro processo o usa; o do backup vivo esta aberto). Qualquer outro arquivo,
    /// inclusive um .partial parecido de outro programa ou pacote final, nunca e tocado. Melhor esforco: falha de limpeza nunca derruba o backup.
    /// </summary>
    internal int LimparPartiaisOrfaos(string destino)
    {
        var removidos = 0;
        try
        {
            var limite = _relogio.GetUtcNow() - _opcoes.IdadeMinimaDoPartialOrfao;
            foreach (var caminho in Directory.EnumerateFiles(destino, "ALEXANDRIA-*" + SufixoDoParcial))
            {
                if (!PadraoDoParcialDoApp().IsMatch(Path.GetFileName(caminho)))
                {
                    continue;
                }

                try
                {
                    var info = new FileInfo(caminho);
                    if ((info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 || info.LastWriteTimeUtc > limite)
                    {
                        continue;
                    }

                    // Abrir com FileShare.None falha se alguem o esta usando; fechar apaga (DeleteOnClose).
                    using (new FileStream(caminho, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose))
                    {
                        removidos++;
                    }
                }
                catch (Exception e) when (EhFalhaDeArquivo(e))
                {
                    // Em uso, sem permissao ou ja removido por outro: nao e problema deste backup.
                }
            }
        }
        catch (Exception e) when (EhFalhaDeArquivo(e))
        {
            _log.LogWarning(e, "Nao foi possivel varrer o destino em busca de .partial orfao");
        }

        if (removidos > 0)
        {
            _log.LogInformation("Removido(s) {Quantidade} .partial orfao(s) de backup anterior", removidos);
        }

        return removidos;
    }

    // ---------------------------------------------------------------- utilidades

    private static bool EstaDentro(string pasta, string caminho) =>
        string.Equals(pasta, caminho, StringComparison.OrdinalIgnoreCase)
        || caminho.StartsWith(pasta + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool EhFalhaDeArquivo(Exception e) =>
        e is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException;

    private static bool EhDiscoCheio(Exception e) =>
        e is SqliteException { SqliteErrorCode: SqliteFull }
        || e.InnerException is SqliteException { SqliteErrorCode: SqliteFull }
        || (e is IOException && (e.HResult & 0xFFFF) is ErroDeDiscoCheio or ErroDeDiscoCheioNoHandle);

    private static Resultado<T> MapearFalhaDeEscrita<T>(Exception e, bool aoCriar)
    {
        if (EhDiscoCheio(e))
        {
            return FalhaDe<T>(CodigosDeErro.Backup.SemEspaco, SubcausaDoErro.DiscoCheioDuranteAGravacao);
        }

        if (e is IOException && (e.HResult & 0xFFFF) == ErroDeArquivoGrandeDemais)
        {
            return FalhaDe<T>(CodigosDeErro.Backup.DestinoInvalido, SubcausaDoErro.ArquivoGrandeDemaisParaOVolume); // limite de tamanho de arquivo do volume (FAT32)
        }

        if (!aoCriar)
        {
            return FalhaDe<T>(CodigosDeErro.Backup.FalhaAoEmpacotar);
        }

        // Ao criar o arquivo, qualquer recusa do destino (permissao, pasta sumida, nome, unidade) e problema do destino.
        var subcausa = e switch
        {
            UnauthorizedAccessException or SecurityException => SubcausaDoErro.SemPermissao,
            DirectoryNotFoundException or DriveNotFoundException => SubcausaDoErro.PastaInexistente,
            _ => SubcausaDoErro.DestinoRecusado,
        };
        return FalhaDe<T>(CodigosDeErro.Backup.DestinoInvalido, subcausa);
    }

    private static Resultado<T> FalhaDe<T>(CodigoErro codigo) => Resultado<T>.Falha(CodigosDeErro.ErroPadrao(codigo));

    private static Resultado<T> FalhaDe<T>(CodigoErro codigo, SubcausaDoErro subcausa) =>
        Resultado<T>.Falha(CodigosDeErro.ErroPadrao(codigo, new DetalheDoErro(subcausa)));

    private static void Apagar(string arquivo)
    {
        try
        {
            File.Delete(arquivo);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Melhor esforco: o temporario tem nome unico e nao e confundido com um backup (extensao .tmp).
        }
    }

    private static void ApagarPasta(string pasta)
    {
        try
        {
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A pasta temp\ do app e limpa na partida (ARCHITECTURE 5.1).
        }
    }

    /// <summary>Garante o progresso monotonico: a etapa nunca recua e, dentro dela, contagem e bytes nunca diminuem.</summary>
    private sealed class Relator
    {
        private readonly IProgress<ProgressoBackup>? _destino;
        private ProgressoBackup? _ultimo;

        public Relator(IProgress<ProgressoBackup>? destino) => _destino = destino;

        public void Relatar(EtapaDoBackup etapa, int atual, int total, long bytes, long bytesTotais)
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
                // Etapa nova: cada etapa conta os proprios bytes a partir de zero.
            }

            var novo = new ProgressoBackup(etapa, atual, total, bytes, bytesTotais);
            if (novo == _ultimo)
            {
                return;
            }

            _ultimo = novo;
            _destino.Report(novo);
        }
    }
}
