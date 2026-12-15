using System.Buffers;
using System.Security.Cryptography;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Armazenamento;

/// <summary>
/// <see cref="IInspetorDeArquivoDoLivro"/> sobre <see cref="IArmazenamentoArquivos"/>: o caminho relativo e validado (e recusado se passar por ponto de
/// reanalise) por <see cref="IArmazenamentoArquivos.ResolverCaminho"/>, e o arquivo so e aberto para LEITURA, compartilhando com quem escreve (o
/// viewer, o antivirus e o usuario nao ficam bloqueados por causa da conferencia). Nada aqui grava, move ou apaga.
/// </summary>
public sealed class InspetorDeArquivoDoLivro : IInspetorDeArquivoDoLivro
{
    /// <summary>Bloco de leitura do hash: 1 MiB, o mesmo equilibrio da copia da importacao entre chamadas ao disco e memoria.</summary>
    internal const int TamanhoDoBloco = 1024 * 1024;

    private readonly IArmazenamentoArquivos _armazenamento;

    public InspetorDeArquivoDoLivro(IArmazenamentoArquivos armazenamento)
    {
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
    }

    public ObservacaoDoArquivo? Observar(string caminhoRelativo)
    {
        try
        {
            var caminho = _armazenamento.ResolverCaminho(caminhoRelativo);
            if (caminho.Falhou)
            {
                return null;
            }

            var info = new FileInfo(caminho.Valor);
            if (!info.Exists)
            {
                return null;
            }

            var ticks = info.LastWriteTimeUtc.Ticks;
            return new ObservacaoDoArquivo(info.Length, new DateTimeOffset(ticks - (ticks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero)); // milissegundo, como o banco
        }
        catch (Exception e) when (MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(e))
        {
            return null;
        }
    }

    public async Task<Resultado<HashSha256>> CalcularHashAsync(string caminhoRelativo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var caminho = _armazenamento.ResolverCaminho(caminhoRelativo);
        if (caminho.Falhou)
        {
            return Resultado<HashSha256>.Falha(caminho.Erro);
        }

        try
        {
            await using var fluxo = new FileStream(
                caminho.Valor, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, TamanhoDoBloco,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            return Resultado<HashSha256>.Ok(await HashDoFluxoAsync(fluxo, ct).ConfigureAwait(false));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return Resultado<HashSha256>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.ArquivoAusente));
        }
        catch (Exception e) when (MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(e))
        {
            return Resultado<HashSha256>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.FalhaDeEscrita));
        }
    }

    /// <summary>SHA-256 em blocos de <see cref="TamanhoDoBloco"/>, com o cancelamento conferido entre um bloco e outro. Separado para ser testado com fluxos falsos.</summary>
    internal static async Task<HashSha256> HashDoFluxoAsync(Stream fluxo, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(TamanhoDoBloco);
        try
        {
            int lidos;
            while ((lidos = await fluxo.ReadAsync(buffer.AsMemory(0, TamanhoDoBloco), ct).ConfigureAwait(false)) > 0)
            {
                hash.AppendData(buffer, 0, lidos);
                ct.ThrowIfCancellationRequested();
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return new HashSha256(Convert.ToHexStringLower(hash.GetHashAndReset()));
    }
}
