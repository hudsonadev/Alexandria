using System.Buffers;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Alexandria.Infrastructure.Backup;

/// <summary>Entrada gravada no ZIP: tamanho e SHA-256 do que foi LIDO e gravado (nao do que o banco dizia).</summary>
internal sealed record EntradaGravada(string Nome, long Tamanho, string Sha256);

/// <summary>A leitura do ARQUIVO DE ORIGEM falhou (em uso, E/S, permissao), diferente de falha ao gravar o pacote.</summary>
internal sealed class FalhaDeLeituraDaOrigemException : Exception
{
    public FalhaDeLeituraDaOrigemException(Exception causa)
        : base("Falha ao ler o arquivo de origem do backup.", causa)
    {
    }
}

/// <summary>
/// Escritor do ZIP do backup. Cada entrada e copiada em fluxo (buffer fixo, SHA-256 na mesma passada): nenhum arquivo e carregado inteiro
/// na memoria, qualquer que seja o tamanho. O ZIP64 e escolhido pelo System.IO.Compression sozinho quando uma entrada ou o pacote passa
/// de 4 GB. Nomes de entrada sao validados por <see cref="NomeDeEntradaDoPacote"/> e nunca se repetem (sem diferenciar maiusculas).
/// </summary>
internal sealed class PacoteZip : IDisposable
{
    private readonly ZipArchive _zip;
    private readonly DateTimeOffset _dataDasEntradas;
    private readonly int _tamanhoDoBuffer;
    private readonly HashSet<string> _nomes = new(StringComparer.OrdinalIgnoreCase);
    private bool _comFalha;

    public PacoteZip(Stream saida, DateTimeOffset dataDasEntradas, int tamanhoDoBuffer)
    {
        ArgumentNullException.ThrowIfNull(saida);
        ArgumentOutOfRangeException.ThrowIfLessThan(tamanhoDoBuffer, 4096);
        _zip = new ZipArchive(saida, ZipArchiveMode.Create, leaveOpen: true);
        _dataDasEntradas = dataDasEntradas;
        _tamanhoDoBuffer = tamanhoDoBuffer;
    }

    /// <param name="aoGravar">Chamado a cada bloco, com a quantidade de bytes do bloco (para o progresso).</param>
    public async Task<EntradaGravada> AdicionarAsync(
        string nome, Stream origem, CompressionLevel nivel, Action<int>? aoGravar, CancellationToken ct)
    {
        if (!NomeDeEntradaDoPacote.EhSeguro(nome))
        {
            throw new ArgumentException("Nome de entrada inseguro para o pacote.", nameof(nome));
        }

        if (!_nomes.Add(nome))
        {
            throw new ArgumentException("Ja existe uma entrada com este nome no pacote.", nameof(nome));
        }

        try
        {
            return await CopiarAsync(nome, origem, nivel, aoGravar, ct).ConfigureAwait(false);
        }
        catch
        {
            _comFalha = true; // o pacote nao tem conserto: o dono o descarta
            throw;
        }
    }

    private async Task<EntradaGravada> CopiarAsync(string nome, Stream origem, CompressionLevel nivel, Action<int>? aoGravar, CancellationToken ct)
    {
        var entrada = _zip.CreateEntry(nome, nivel);
        entrada.LastWriteTime = _dataDasEntradas;

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(_tamanhoDoBuffer);
        try
        {
            long total = 0;
            var destino = entrada.Open();
            await using (destino.ConfigureAwait(false))
            {
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    int lidos;
                    try
                    {
                        lidos = await origem.ReadAsync(buffer.AsMemory(0, _tamanhoDoBuffer), ct).ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        throw new FalhaDeLeituraDaOrigemException(e);
                    }

                    if (lidos == 0)
                    {
                        break;
                    }

                    hash.AppendData(buffer, 0, lidos);
                    await destino.WriteAsync(buffer.AsMemory(0, lidos), ct).ConfigureAwait(false);
                    total += lidos;
                    aoGravar?.Invoke(lidos);
                }
            }

            return new EntradaGravada(nome, total, Convert.ToHexStringLower(hash.GetHashAndReset()));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public async Task<EntradaGravada> AdicionarBytesAsync(string nome, byte[] conteudo, CompressionLevel nivel, CancellationToken ct)
    {
        using var origem = new MemoryStream(conteudo, writable: false);
        return await AdicionarAsync(nome, origem, nivel, null, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Escreve o diretorio central. Depois disto o pacote esta completo; a saida segue aberta (quem a abriu a fecha). Se uma entrada
    /// falhou, o pacote e lixo: tenta fechar, mas um erro de E/S aqui nao pode esconder a falha original.
    /// </summary>
    public void Dispose()
    {
        try
        {
            _zip.Dispose();
        }
        catch (Exception e) when (_comFalha && e is IOException or InvalidOperationException or NotSupportedException)
        {
            // Descartado.
        }
    }
}
