using System.Buffers;
using System.IO.Compression;
using System.Security;
using System.Security.Cryptography;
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
/// Verificacao profunda de um pacote de backup (E6-2, ARCHITECTURE 5.4 passo 4). Usada pelo proprio <see cref="CriarBackup"/> sobre o
/// <c>.partial</c> antes de renomear e, depois, pela inspecao do E6-3 sobre qualquer arquivo escolhido pela pessoa.
///
/// Ordem: (1) arquivo nao vazio e ZIP legivel; (2) estrutura: nomes de entrada seguros e dentro do formato, sem duplicatas, tamanhos
/// declarados dentro dos limites de descompressao (ZIP-bomb); (3) manifesto: unico, dentro do limite, CRC-32 do ZIP conferido, JSON valido,
/// formato 1, campos completos, caminhos seguros e unicos, mesmo conjunto de entradas do ZIP; (4) cada entrada relida em blocos
/// (nome, tamanho e SHA-256 contra o manifesto), com a leitura LIMITADA ao tamanho do manifesto (declaracao mentirosa nao vira leitura
/// ilimitada); (5) o <c>alexandria.db</c>, extraido durante a leitura para uma pasta propria em temp\, passa por integrity_check,
/// foreign_key_check, FTS5 integrity-check, application_id, user_version, contagens e inventario de PDFs contra o manifesto.
///
/// Seguranca: nenhum nome de entrada vira caminho em disco (o unico arquivo extraido tem nome fixo numa pasta com guid); problemas de
/// estrutura encerram a verificacao ANTES de ler dados (o pacote ja esta recusado). Nada e gravado fora da pasta temporaria do app, e
/// ela e limpa ao final, inclusive em cancelamento e falha. Mensagens nao levam caminho absoluto.
/// </summary>
public sealed class VerificadorDeBackup : IVerificarBackup
{
    private const int ErroDeDiscoCheio = 0x70;
    private const int ErroDeDiscoCheioNoHandle = 0x27;

    private readonly PastasDoAplicativo _pastas;
    private readonly IBancoDeDados _banco;
    private readonly OpcoesDoBackup _opcoes;
    private readonly ILogger _log;

    public VerificadorDeBackup(PastasDoAplicativo pastas, IBancoDeDados banco, ILogger<VerificadorDeBackup>? log = null)
        : this(pastas, banco, new OpcoesDoBackup(), log)
    {
    }

    internal VerificadorDeBackup(PastasDoAplicativo pastas, IBancoDeDados banco, OpcoesDoBackup opcoes, ILogger? log = null)
    {
        ArgumentNullException.ThrowIfNull(pastas);
        ArgumentNullException.ThrowIfNull(banco);
        ArgumentNullException.ThrowIfNull(opcoes);
        _pastas = pastas;
        _banco = banco;
        _opcoes = opcoes;
        _log = log ?? NullLogger.Instance;
    }

    public Task<Resultado<RelatorioDeVerificacao>> ExecutarAsync(string arquivoBackup, IProgress<ProgressoBackup>? progresso, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(
            () => VerificarAsync(arquivoBackup, progresso is null ? null : (a, t, b, bt) => progresso.Report(new ProgressoBackup(EtapaDoBackup.Verificando, a, t, b, bt)), ct),
            CancellationToken.None);
    }

    /// <param name="arquivo">Caminho completo do pacote.</param>
    /// <param name="aoAvancar">(atual, total, bytes, bytesTotais). O primeiro aviso sai ANTES de o arquivo ser aberto.</param>
    /// <param name="ct">Cancelamento.</param>
    internal async Task<Resultado<RelatorioDeVerificacao>> VerificarAsync(string arquivo, Action<int, int, long, long>? aoAvancar, CancellationToken ct)
    {
        aoAvancar?.Invoke(0, 1, 0, 0);
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(arquivo) || !Path.IsPathFullyQualified(arquivo))
        {
            return Falha(CodigosDeErro.Backup.VerificacaoFalhou, "o caminho do arquivo de backup nao e valido");
        }

        Stream fluxo;
        try
        {
            fluxo = _opcoes.AbrirPacote(arquivo);
        }
        catch (Exception e) when (EhFalhaDeArquivo(e))
        {
            _log.LogError(e, "Nao foi possivel abrir o pacote para verificar");
            return Falha(
                CodigosDeErro.Backup.VerificacaoFalhou,
                e is FileNotFoundException or DirectoryNotFoundException
                    ? "o arquivo de backup nao foi encontrado"
                    : "nao foi possivel abrir o arquivo de backup para leitura");
        }

        var contexto = new Contexto(aoAvancar, ct);
        try
        {
            await using (fluxo.ConfigureAwait(false))
            {
                return await VerificarFluxoAsync(fluxo, contexto).ConfigureAwait(false);
            }
        }
        finally
        {
            ApagarPasta(contexto.PastaDeExtracao);
        }
    }

    // ---------------------------------------------------------------- estado de uma verificacao

    private sealed class Contexto
    {
        public Contexto(Action<int, int, long, long>? aoAvancar, CancellationToken ct)
        {
            AoAvancar = aoAvancar;
            Ct = ct;
        }

        public Action<int, int, long, long>? AoAvancar { get; }

        public CancellationToken Ct { get; }

        public ColetorDeProblemas Problemas { get; } = new();

        public string? PastaDeExtracao { get; set; }
    }

    /// <summary>A escrita do banco extraido falhou (a leitura do pacote nao): erro do disco temporario, nao do pacote.</summary>
    private sealed class FalhaNaExtracaoException : Exception
    {
        public FalhaNaExtracaoException(Exception causa)
            : base("Falha ao gravar o banco extraido para a verificacao.", causa)
        {
        }
    }

    private static Resultado<RelatorioDeVerificacao> Falha(CodigoErro codigo, string detalhe) =>
        Resultado<RelatorioDeVerificacao>.Falha(new Erro(codigo, $"{CodigosDeErro.MensagemPadrao(codigo)} Detalhe: {detalhe}."));

    private static Resultado<RelatorioDeVerificacao> Relatorio(Contexto c, int entradas, long bytes) =>
        Resultado<RelatorioDeVerificacao>.Ok(new RelatorioDeVerificacao(c.Problemas.Lista, c.Problemas.Omitidos, entradas, bytes));

    // ---------------------------------------------------------------- 1. ZIP

    private async Task<Resultado<RelatorioDeVerificacao>> VerificarFluxoAsync(Stream fluxo, Contexto c)
    {
        try
        {
            using var zip = ExameDoPacote.Abrir(fluxo, c.Problemas, out var entradas);
            if (zip is null)
            {
                return Relatorio(c, 0, 0);
            }

            // ---- 2 e 3. estrutura e manifesto (compartilhados com a inspecao e o preparo da restauracao, E6-3)
            var exame = ExameDoPacote.Examinar(entradas, _opcoes, c.Problemas, c.Ct);
            if (exame is null)
            {
                return Relatorio(c, entradas.Count, 0);
            }

            // ---- 4 e 5. conteudo
            return await ConferirConteudoAsync(exame.Manifesto, exame.PorNome, exame.TamanhoDoManifesto, exame.TotalDeEntradas, c).ConfigureAwait(false);
        }
        catch (Exception e) when (EhFalhaDeArquivo(e) || e is InvalidDataException)
        {
            // Erro de E/S ao ler o pacote no meio do caminho: a verificacao nao conseguiu terminar.
            _log.LogError(e, "Falha de leitura ao verificar o pacote");
            return Falha(CodigosDeErro.Backup.VerificacaoFalhou, "falha de leitura do arquivo de backup durante a verificacao");
        }
    }

    // ---------------------------------------------------------------- 4. conteudo

    private async Task<Resultado<RelatorioDeVerificacao>> ConferirConteudoAsync(
        ManifestoDoBackup manifesto, Dictionary<string, ZipArchiveEntry> porNome, long tamanhoDoManifesto, int totalDeEntradas, Contexto c)
    {
        var bytesTotais = manifesto.Arquivos.Sum(a => a.Tamanho) + tamanhoDoManifesto;
        long verificados = tamanhoDoManifesto;
        long ultimoRelato = 0;
        var concluidas = 1;
        var total = manifesto.Arquivos.Count + 1;
        c.AoAvancar?.Invoke(concluidas, total, verificados, bytesTotais);

        void AoLer(int bloco)
        {
            verificados += bloco;
            if (verificados - ultimoRelato >= _opcoes.PassoDoProgressoEmBytes)
            {
                ultimoRelato = verificados;
                c.AoAvancar?.Invoke(concluidas, total, verificados, bytesTotais);
            }
        }

        string? bancoExtraido = null;
        var buffer = ArrayPool<byte>.Shared.Rent(_opcoes.TamanhoDoBuffer);
        try
        {
            foreach (var esperado in manifesto.Arquivos)
            {
                c.Ct.ThrowIfCancellationRequested();
                var entrada = porNome[esperado.Caminho];
                var ehBanco = esperado.Caminho == ManifestoDoBackup.NomeDoBanco;
                if (entrada.Length != esperado.Tamanho)
                {
                    c.Problemas.Add(esperado.Caminho, $"tamanho declarado no ZIP ({entrada.Length}) difere do manifesto ({esperado.Tamanho})");
                }
                else
                {
                    string? destinoDaExtracao = null;
                    if (ehBanco)
                    {
                        var preparo = PrepararExtracao(esperado.Tamanho, c);
                        if (preparo.Falhou)
                        {
                            return Resultado<RelatorioDeVerificacao>.Falha(preparo.Erro);
                        }

                        destinoDaExtracao = preparo.Valor;
                    }

                    try
                    {
                        var conferiu = await ConferirEntradaAsync(entrada, esperado, destinoDaExtracao, buffer, AoLer, c).ConfigureAwait(false);
                        if (conferiu && ehBanco)
                        {
                            bancoExtraido = destinoDaExtracao;
                        }
                    }
                    catch (FalhaNaExtracaoException e)
                    {
                        _log.LogError(e.InnerException, "Falha ao extrair o banco do pacote para a verificacao");
                        return EhDiscoCheio(e.InnerException!)
                            ? Resultado<RelatorioDeVerificacao>.Falha(CodigosDeErro.ErroPadrao(
                                CodigosDeErro.Backup.SemEspaco, new DetalheDoErro(SubcausaDoErro.DiscoCheioDuranteAGravacao)))
                            : Falha(CodigosDeErro.Backup.VerificacaoFalhou, "nao foi possivel gravar o banco extraido na pasta temporaria do aplicativo");
                    }
                }

                concluidas++;
                c.AoAvancar?.Invoke(concluidas, total, verificados, bytesTotais);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        if (bancoExtraido is not null && c.Problemas.Vazio)
        {
            await ConferirBancoAsync(bancoExtraido, manifesto, c).ConfigureAwait(false);
        }

        return Relatorio(c, totalDeEntradas, verificados);
    }

    /// <summary>Le a entrada em blocos, LIMITADA a tamanho esperado + 1 byte, e confere tamanho e SHA-256. Devolve true se tudo confere.</summary>
    private async Task<bool> ConferirEntradaAsync(
        ZipArchiveEntry entrada, EntradaDoManifesto esperado, string? extrairPara, byte[] buffer, Action<int> aoLer, Contexto c)
    {
        Stream origem;
        try
        {
            origem = entrada.Open();
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or IOException)
        {
            c.Problemas.Add(esperado.Caminho, "os dados da entrada estao corrompidos ou em formato nao suportado");
            return false;
        }

        Stream? extracao = null;
        try
        {
            if (extrairPara is not null)
            {
                try
                {
                    extracao = _opcoes.CriarArquivoDaExtracao(extrairPara);
                }
                catch (Exception e) when (EhFalhaDeArquivo(e))
                {
                    throw new FalhaNaExtracaoException(e);
                }
            }

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long lidos = 0;
            var limite = esperado.Tamanho + 1; // um byte a mais basta para provar "maior que o manifesto"
            await using (origem.ConfigureAwait(false))
            {
                while (lidos < limite)
                {
                    c.Ct.ThrowIfCancellationRequested();
                    var pedido = (int)Math.Min(buffer.Length, limite - lidos);
                    int n;
                    try
                    {
                        n = await origem.ReadAsync(buffer.AsMemory(0, pedido), c.Ct).ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is InvalidDataException or EndOfStreamException or IOException or NotSupportedException)
                    {
                        c.Problemas.Add(esperado.Caminho, "os dados da entrada estao corrompidos ou truncados");
                        return false;
                    }

                    if (n == 0)
                    {
                        break;
                    }

                    hash.AppendData(buffer, 0, n);
                    if (extracao is not null)
                    {
                        try
                        {
                            await extracao.WriteAsync(buffer.AsMemory(0, n), c.Ct).ConfigureAwait(false);
                        }
                        catch (Exception e) when (EhFalhaDeArquivo(e))
                        {
                            throw new FalhaNaExtracaoException(e);
                        }
                    }

                    lidos += n;
                    aoLer(n);
                }
            }

            if (extracao is not null)
            {
                var aFechar = extracao;
                extracao = null;
                try
                {
                    await aFechar.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception e) when (EhFalhaDeArquivo(e))
                {
                    throw new FalhaNaExtracaoException(e);
                }
            }

            if (lidos != esperado.Tamanho)
            {
                c.Problemas.Add(
                    esperado.Caminho,
                    lidos > esperado.Tamanho
                        ? "o conteudo e maior que o tamanho do manifesto"
                        : $"o conteudo tem {lidos} bytes e o manifesto declara {esperado.Tamanho}");
                return false;
            }

            if (!string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), esperado.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                c.Problemas.Add(esperado.Caminho, "o SHA-256 do conteudo nao confere com o manifesto");
                return false;
            }

            return true;
        }
        finally
        {
            if (extracao is not null)
            {
                try
                {
                    await extracao.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception e) when (EhFalhaDeArquivo(e))
                {
                    // O arquivo e a pasta de extracao sao apagados ao final.
                }
            }
        }
    }

    private Resultado<string> PrepararExtracao(long tamanhoDoBanco, Contexto c)
    {
        var volume = _opcoes.ConsultarVolume(_pastas.Temporaria);
        var necessario = tamanhoDoBanco + _opcoes.MargemDeEspacoEmBytes;
        if (volume.EspacoLivreEmBytes is { } livre && livre < necessario)
        {
            return Resultado<string>.Falha(CodigosDeErro.ErroPadrao(
                CodigosDeErro.Backup.SemEspaco, new DetalheDoErro(SubcausaDoErro.EspacoInsuficienteNaPastaDoAplicativo, necessario, livre)));
        }

        try
        {
            var pasta = Path.Combine(_pastas.Temporaria, $"verificacao-{Guid.NewGuid():N}");
            Directory.CreateDirectory(pasta);
            c.PastaDeExtracao = pasta;
            return Resultado<string>.Ok(Path.Combine(pasta, ManifestoDoBackup.NomeDoBanco));
        }
        catch (Exception e) when (EhFalhaDeArquivo(e))
        {
            _log.LogError(e, "A pasta temporaria do aplicativo nao esta disponivel para a verificacao");
            return Resultado<string>.Falha(new Erro(
                CodigosDeErro.Backup.VerificacaoFalhou,
                $"{CodigosDeErro.MensagemPadrao(CodigosDeErro.Backup.VerificacaoFalhou)} Detalhe: a pasta temporaria do aplicativo nao esta disponivel."));
        }
    }

    // ---------------------------------------------------------------- 5. banco extraido

    private async Task ConferirBancoAsync(string arquivoDoBanco, ManifestoDoBackup manifesto, Contexto c)
    {
        const string Nome = ManifestoDoBackup.NomeDoBanco;
        InventarioDoBanco inventario;
        try
        {
            var integridade = await _banco.VerificarIntegridadeAsync(arquivoDoBanco, c.Ct).ConfigureAwait(false);
            if (!integridade.Integro)
            {
                foreach (var problema in integridade.Problemas.Take(10))
                {
                    c.Problemas.Add(Nome, $"checagem do banco: {problema}");
                }

                return;
            }

            inventario = await _banco.LerInventarioAsync(arquivoDoBanco, c.Ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FalhaDePersistenciaException or SqliteException)
        {
            _log.LogError(e, "O banco do pacote nao pode ser verificado");
            c.Problemas.Add(Nome, "o SQLite nao conseguiu ler o banco do pacote");
            return;
        }

        ExameDoPacote.ConferirBancoContraManifesto(inventario, manifesto, c.Problemas);
    }

    // ---------------------------------------------------------------- utilidades

    private static bool EhFalhaDeArquivo(Exception e) =>
        e is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException;

    private static bool EhDiscoCheio(Exception e) =>
        e is IOException && (e.HResult & 0xFFFF) is ErroDeDiscoCheio or ErroDeDiscoCheioNoHandle;

    private static void ApagarPasta(string? pasta)
    {
        if (pasta is null)
        {
            return;
        }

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
}
