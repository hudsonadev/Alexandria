using System.Buffers;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Armazenamento;

/// <summary>
/// Implementacao de <see cref="IArmazenamentoArquivos"/> sobre a pasta de dados (ARCHITECTURE 4.1, 5.1 e 6.5).
/// Fluxo: origem -> temp\import-&lt;guid&gt;.part (hash na mesma leitura) -> rename atomico para livros\&lt;id&gt;\&lt;nome&gt;.pdf.
/// A pasta temp fica no mesmo volume de dados\livros, entao o move final e uma renomeacao.
/// </summary>
public sealed class ArmazenamentoDeArquivos : IArmazenamentoArquivos
{
    private const int TamanhoDoBuffer = 81_920;
    private const long MargemDeEspaco = 64L * 1024 * 1024;
    private const string PrefixoDoStaging = "import-";
    private const string ExtensaoDoStaging = ".part";

    private readonly PastasDoAplicativo _pastas;
    private readonly ILixeira _lixeira;
    private readonly Func<long> _espacoLivre;
    private readonly ConcurrentDictionary<Guid, long> _emAndamento = new();

    public ArmazenamentoDeArquivos(PastasDoAplicativo pastas, ILixeira lixeira, Func<long>? espacoLivre = null)
    {
        _pastas = pastas ?? throw new ArgumentNullException(nameof(pastas));
        _lixeira = lixeira ?? throw new ArgumentNullException(nameof(lixeira));
        _espacoLivre = espacoLivre ?? EspacoLivreDoVolumeDeDados;
    }

    public long EspacoLivreBytes() => _espacoLivre();

    public async Task<Resultado<ArquivoEmStaging>> CopiarParaStagingAsync(string origem, IProgress<long>? bytes, CancellationToken ct)
    {
        var validacao = ValidarOrigem(origem);
        if (validacao.Falhou)
        {
            return Resultado<ArquivoEmStaging>.Falha(validacao.Erro);
        }

        ct.ThrowIfCancellationRequested();
        var id = Guid.NewGuid();
        var staging = CaminhoDoStaging(id);
        _emAndamento[id] = -1; // reservado: o limpador de orfaos nao toca em copia em andamento
        try
        {
            Directory.CreateDirectory(_pastas.Temporaria);
            return await CopiarAsync(validacao.Valor, staging, id, bytes, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Abandonar(id, staging);
            throw;
        }
        catch (Exception e) when (MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(e))
        {
            Abandonar(id, staging);
            return Resultado<ArquivoEmStaging>.Falha(MapeadorDeErrosDeArquivo.Mapear(e, daOrigem: false));
        }
        catch
        {
            Abandonar(id, staging);
            throw;
        }
    }

    public Task<Resultado> ValidarOrigemPdfAsync(string origem, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => ValidarOrigemPdf(origem, ct), CancellationToken.None);
    }

    public Resultado<string> ResolverCaminhoDoStaging(ArquivoEmStaging staging)
    {
        ArgumentNullException.ThrowIfNull(staging);
        var caminho = CaminhoDoStaging(staging.Identificador);
        return StagingEhValido(staging, caminho)
            ? Resultado<string>.Ok(caminho)
            : Resultado<string>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.StagingInexistente));
    }

    public Task<Resultado<string>> ConfirmarAsync(ArquivoEmStaging staging, LivroId id, string nomeOriginal, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(staging);
        ArgumentNullException.ThrowIfNull(nomeOriginal);
        if (id.Valor == Guid.Empty)
        {
            throw new ArgumentException("Livro invalido (default).", nameof(id));
        }

        return Task.Run(() => Confirmar(staging, id, nomeOriginal, ct), CancellationToken.None);
    }

    public Task DescartarStagingAsync(ArquivoEmStaging staging)
    {
        ArgumentNullException.ThrowIfNull(staging);
        Abandonar(staging.Identificador, CaminhoDoStaging(staging.Identificador));
        return Task.CompletedTask;
    }

    public Task<int> LimparStagingOrfaoAsync(CancellationToken ct) => Task.Run(() => LimparOrfaos(ct), CancellationToken.None);

    public Resultado<string> ResolverCaminho(string caminhoRelativo)
    {
        if (!CaminhoRelativoDeLivro.TentarSeparar(caminhoRelativo, out var segmentos))
        {
            return FalhaDeCaminho(CodigosDeErro.Armazenamento.CaminhoInvalido, "O caminho do arquivo da biblioteca e invalido.");
        }

        var dados = Path.GetFullPath(_pastas.Dados);
        var completo = Path.GetFullPath(Path.Combine(dados, string.Join(Path.DirectorySeparatorChar, segmentos)));
        if (!completo.StartsWith(dados + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return FalhaDeCaminho(CodigosDeErro.Armazenamento.CaminhoInvalido, "O caminho do arquivo da biblioteca e invalido.");
        }

        return ContemPontoDeReanalise(dados, segmentos)
            ? FalhaDeCaminho(CodigosDeErro.Armazenamento.PontoDeReanalise, "O caminho do arquivo passa por um atalho do sistema de arquivos e foi recusado.")
            : Resultado<string>.Ok(completo);
    }

    public bool Existe(string caminhoRelativo)
    {
        var resolvido = ResolverCaminho(caminhoRelativo);
        return resolvido.Sucesso && File.Exists(resolvido.Valor);
    }

    public Task<Resultado> EnviarParaLixeiraAsync(string caminhoRelativo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => EnviarParaLixeira(caminhoRelativo), CancellationToken.None);
    }

    public Task<Resultado> ApagarDefinitivamenteAsync(string caminhoRelativo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => ApagarDefinitivamente(caminhoRelativo), CancellationToken.None);
    }

    private static string RaizDoVolume(string pasta) => Path.GetPathRoot(Path.GetFullPath(pasta))!;

    private long EspacoLivreDoVolumeDeDados() => new DriveInfo(RaizDoVolume(_pastas.Dados)).AvailableFreeSpace;

    private string CaminhoDoStaging(Guid id) =>
        Path.Combine(_pastas.Temporaria, $"{PrefixoDoStaging}{id:N}{ExtensaoDoStaging}");

    private async Task<Resultado<ArquivoEmStaging>> CopiarAsync(
        string origem, string staging, Guid id, IProgress<long>? progresso, CancellationToken ct)
    {
        var aberta = AbrirOrigem(origem);
        if (aberta.Falhou)
        {
            Abandonar(id, staging);
            return Resultado<ArquivoEmStaging>.Falha(aberta.Erro);
        }

        await using var entrada = aberta.Valor;
        var tamanho = entrada.Length;
        if (_espacoLivre() < tamanho + MargemDeEspaco)
        {
            Abandonar(id, staging);
            return Resultado<ArquivoEmStaging>.Falha(
                CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.EspacoInsuficiente));
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var copiados = 0L;
        var buffer = ArrayPool<byte>.Shared.Rent(TamanhoDoBuffer);
        try
        {
            await using var saida = new FileStream(
                staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, TamanhoDoBuffer, FileOptions.Asynchronous);
            int lidos;
            while ((lidos = await entrada.ReadAsync(buffer.AsMemory(0, TamanhoDoBuffer), ct).ConfigureAwait(false)) > 0)
            {
                hash.AppendData(buffer, 0, lidos);
                await saida.WriteAsync(buffer.AsMemory(0, lidos), ct).ConfigureAwait(false);
                copiados += lidos;
                progresso?.Report(copiados);
            }

            saida.Flush(flushToDisk: true);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        _emAndamento[id] = copiados;
        return Resultado<ArquivoEmStaging>.Ok(new ArquivoEmStaging(id, new HashSha256(Convert.ToHexStringLower(hash.GetHashAndReset())), copiados));
    }

    private static Resultado<FileStream> AbrirOrigem(string origem)
    {
        try
        {
            return Resultado<FileStream>.Ok(new FileStream(
                origem, FileMode.Open, FileAccess.Read, FileShare.Read, TamanhoDoBuffer, FileOptions.Asynchronous | FileOptions.SequentialScan));
        }
        catch (Exception e) when (MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(e))
        {
            return Resultado<FileStream>.Falha(MapeadorDeErrosDeArquivo.Mapear(e, daOrigem: true));
        }
    }

    /// <summary>
    /// A origem vem de um seletor de arquivos ou de arrastar e soltar. Aceita so caminho local completo; recusa
    /// UNC e espaco de nomes de dispositivo (\\?\, \\.\), fluxo alternativo (':'), curinga e nome de dispositivo.
    /// Nao segue nem recusa links: arquivos de nuvem (OneDrive) sao pontos de reanalise legitimos e a origem so e lida.
    /// </summary>
    private static Resultado<string> ValidarOrigem(string? origem)
    {
        if (string.IsNullOrWhiteSpace(origem)
            || origem.StartsWith(@"\\", StringComparison.Ordinal) || origem.StartsWith("//", StringComparison.Ordinal)
            || origem.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || origem.IndexOfAny(['*', '?']) >= 0
            || origem.LastIndexOf(':') > 1
            || !Path.IsPathFullyQualified(origem))
        {
            return OrigemInvalida();
        }

        // GetFullPath troca nome de dispositivo (C:\CON) por \\.\CON; por isso o nome tambem e conferido antes e o prefixo depois.
        var completo = Path.GetFullPath(origem);
        return NomeDeArquivoSeguro.EhNomeReservado(Path.GetFileName(origem))
            || completo.StartsWith(@"\\", StringComparison.Ordinal)
            || Directory.Exists(completo)
            ? OrigemInvalida()
            : Resultado<string>.Ok(completo);
    }

    private static Resultado<string> OrigemInvalida() => Resultado<string>.Falha(
        CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.OrigemInvalida));

    /// <summary>Um staging so vale se foi criado por esta instancia, o tamanho confere e o arquivo ainda existe (valor forjado e recusado).</summary>
    private bool StagingEhValido(ArquivoEmStaging staging, string caminho) =>
        _emAndamento.TryGetValue(staging.Identificador, out var tamanho)
        && tamanho == staging.TamanhoBytes
        && File.Exists(caminho)
        && new FileInfo(caminho).Length == tamanho;

    private const int BytesDaAssinatura = 1024;
    private static readonly byte[] AssinaturaPdf = "%PDF-"u8.ToArray();

    /// <summary>ARCHITECTURE 4.1 passo 1: origem valida, extensao .pdf, mais de 0 byte e "%PDF-" nos primeiros 1.024 bytes.</summary>
    private static Resultado ValidarOrigemPdf(string origem, CancellationToken ct)
    {
        var validacao = ValidarOrigem(origem);
        if (validacao.Falhou)
        {
            return Resultado.Falha(validacao.Erro);
        }

        if (!string.Equals(Path.GetExtension(validacao.Valor), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Importacao.ExtensaoInvalida));
        }

        var aberta = AbrirOrigem(validacao.Valor);
        if (aberta.Falhou)
        {
            return Resultado.Falha(aberta.Erro);
        }

        try
        {
            using var entrada = aberta.Valor;
            if (entrada.Length == 0)
            {
                return Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Importacao.ArquivoVazio));
            }

            ct.ThrowIfCancellationRequested();
            var inicio = new byte[BytesDaAssinatura];
            var lidos = entrada.Read(inicio, 0, inicio.Length);
            return inicio.AsSpan(0, lidos).IndexOf(AssinaturaPdf) >= 0
                ? Resultado.Ok()
                : Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Importacao.NaoEPdf));
        }
        catch (Exception e) when (MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(e))
        {
            return Resultado.Falha(MapeadorDeErrosDeArquivo.Mapear(e, daOrigem: true));
        }
    }

    private Resultado<string> Confirmar(ArquivoEmStaging staging, LivroId id, string nomeOriginal, CancellationToken ct)
    {
        var origem = CaminhoDoStaging(staging.Identificador);
        if (!StagingEhValido(staging, origem))
        {
            return FalhaDeCaminho(CodigosDeErro.Armazenamento.StagingInexistente, "A copia temporaria do arquivo nao existe mais.");
        }

        var relativo = CaminhoRelativoDeLivro.Montar(id, NomeDeArquivoSeguro.Sanitizar(nomeOriginal));
        try
        {
            ct.ThrowIfCancellationRequested();
            var destino = ResolverCaminho(relativo);
            if (destino.Falhou)
            {
                return Resultado<string>.Falha(destino.Erro);
            }

            var pasta = Path.GetDirectoryName(destino.Valor)!;
            var pastaJaExistia = Directory.Exists(pasta);
            Directory.CreateDirectory(pasta);
            var conferido = ResolverCaminho(relativo); // de novo: a pasta pode ter sido trocada por um atalho
            if (conferido.Falhou)
            {
                return Resultado<string>.Falha(conferido.Erro);
            }

            return MoverSemSobrescrever(origem, destino.Valor, pasta, pastaJaExistia, staging.Identificador, relativo);
        }
        catch (OperationCanceledException)
        {
            Abandonar(staging.Identificador, origem);
            throw;
        }
        catch (Exception e) when (MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(e))
        {
            return Resultado<string>.Falha(MapeadorDeErrosDeArquivo.Mapear(e, daOrigem: false));
        }
    }

    private Resultado<string> MoverSemSobrescrever(
        string origem, string destino, string pasta, bool pastaJaExistia, Guid id, string relativo)
    {
        try
        {
            File.Move(origem, destino, overwrite: false);
        }
        catch (IOException) when (File.Exists(destino))
        {
            RemoverPastaSeVazia(pasta, pastaJaExistia);
            return FalhaDeCaminho(CodigosDeErro.Armazenamento.DestinoJaExiste, "Ja existe um arquivo com esse caminho na biblioteca.");
        }
        catch
        {
            RemoverPastaSeVazia(pasta, pastaJaExistia);
            throw;
        }

        _emAndamento.TryRemove(id, out _);
        return Resultado<string>.Ok(relativo);
    }

    private int LimparOrfaos(CancellationToken ct)
    {
        if (!Directory.Exists(_pastas.Temporaria))
        {
            return 0;
        }

        var removidos = 0;
        foreach (var arquivo in Directory.EnumerateFiles(_pastas.Temporaria, $"{PrefixoDoStaging}*{ExtensaoDoStaging}"))
        {
            ct.ThrowIfCancellationRequested();
            if (!TentarLerIdentificador(arquivo, out var id) || _emAndamento.ContainsKey(id))
            {
                continue;
            }

            if (TentarApagar(arquivo))
            {
                removidos++;
            }
        }

        return removidos;
    }

    private static bool TentarLerIdentificador(string arquivo, out Guid id)
    {
        var nome = Path.GetFileNameWithoutExtension(arquivo);
        id = Guid.Empty;
        return nome.StartsWith(PrefixoDoStaging, StringComparison.Ordinal)
            && Guid.TryParseExact(nome[PrefixoDoStaging.Length..], "N", out id);
    }

    private Resultado EnviarParaLixeira(string caminhoRelativo)
    {
        var resolvido = ResolverCaminho(caminhoRelativo);
        if (resolvido.Falhou)
        {
            return Resultado.Falha(resolvido.Erro);
        }

        if (!File.Exists(resolvido.Valor))
        {
            return Resultado.Falha(new Erro(CodigosDeErro.Armazenamento.ArquivoAusente, "O PDF nao esta mais na pasta da biblioteca."));
        }

        var enviado = _lixeira.EnviarParaLixeira(resolvido.Valor);
        if (enviado.Falhou)
        {
            return enviado;
        }

        if (File.Exists(resolvido.Valor))
        {
            return Resultado.Falha(new Erro(CodigosDeErro.Armazenamento.LixeiraIndisponivel, "O Windows nao enviou o arquivo para a Lixeira."));
        }

        RemoverPastaSeVazia(Path.GetDirectoryName(resolvido.Valor)!, preservar: false);
        return Resultado.Ok();
    }

    private Resultado ApagarDefinitivamente(string caminhoRelativo)
    {
        var resolvido = ResolverCaminho(caminhoRelativo);
        if (resolvido.Falhou)
        {
            return Resultado.Falha(resolvido.Erro);
        }

        try
        {
            File.Delete(resolvido.Valor);
            RemoverPastaSeVazia(Path.GetDirectoryName(resolvido.Valor)!, preservar: false);
            return Resultado.Ok();
        }
        catch (DirectoryNotFoundException)
        {
            return Resultado.Ok(); // ja nao existe: o apagamento e idempotente
        }
        catch (Exception e) when (MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(e))
        {
            return Resultado.Falha(MapeadorDeErrosDeArquivo.Mapear(e, daOrigem: false));
        }
    }

    /// <summary>Confere livros e cada segmento seguinte: atalho (junction/symlink) nunca e seguido.</summary>
    private static bool ContemPontoDeReanalise(string dados, string[] segmentos)
    {
        var atual = dados;
        foreach (var segmento in segmentos)
        {
            atual = Path.Combine(atual, segmento);
            FileSystemInfo info = Directory.Exists(atual) ? new DirectoryInfo(atual) : new FileInfo(atual);
            if (!info.Exists)
            {
                return false;
            }

            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.LinkTarget is not null)
            {
                return true;
            }
        }

        return false;
    }

    private void Abandonar(Guid id, string caminhoDoStaging)
    {
        TentarApagar(caminhoDoStaging);
        _emAndamento.TryRemove(id, out _);
    }

    private static void RemoverPastaSeVazia(string pasta, bool preservar)
    {
        if (preservar)
        {
            return;
        }

        try
        {
            if (Directory.Exists(pasta) && !Directory.EnumerateFileSystemEntries(pasta).Any())
            {
                Directory.Delete(pasta, recursive: false);
            }
        }
        catch (Exception e) when (MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(e))
        {
            // Pasta vazia que sobra e inofensiva; nao derruba a operacao ja concluida.
        }
    }

    private static bool TentarApagar(string arquivo)
    {
        try
        {
            File.Delete(arquivo);
            return !File.Exists(arquivo);
        }
        catch (Exception e) when (MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(e))
        {
            return false; // sera removido pela limpeza de orfaos na proxima partida
        }
    }

    private static Resultado<string> FalhaDeCaminho(CodigoErro codigo, string mensagem) =>
        Resultado<string>.Falha(new Erro(codigo, mensagem));
}
