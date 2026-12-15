using System.IO.Compression;
using System.Security.Cryptography;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Backup;

/// <summary>O que impediu a extracao de uma entrada (texto sem caminho absoluto) e a classe do problema.</summary>
internal readonly record struct ProblemaDaExtracao(MotivoDaRecusa Motivo, string Descricao);

/// <summary>A gravacao no DISCO da area de restauracao falhou (disco cheio, permissao, E/S): erro da area, nao do pacote.</summary>
internal sealed class FalhaNaGravacaoDaAreaException : Exception
{
    public FalhaNaGravacaoDaAreaException(Exception causa)
        : base("Falha ao gravar na area de restauracao.", causa)
    {
    }
}

/// <summary>A LEITURA do pacote falhou por E/S (arquivo removido, disco USB desconectado): erro do arquivo de backup, nao do conteudo.</summary>
internal sealed class FalhaNaLeituraDoPacoteException : Exception
{
    public FalhaNaLeituraDoPacoteException(Exception causa)
        : base("Falha ao ler o arquivo de backup durante a extracao.", causa)
    {
    }
}

/// <summary>
/// Extracao de UMA entrada do pacote para a area de restauracao (E6-3, ARCHITECTURE 5.5 passo 2 e 6.5 item 6).
///
/// Seguranca: o nome da entrada NUNCA compoe um caminho. <see cref="ResolverDestino"/> reconhece so dois formatos
/// (<c>alexandria.db</c> e <c>livros/&lt;guid&gt;/&lt;nome&gt;.pdf</c>), valida cada parte (guid canonico, nome pelas regras de
/// <see cref="NomeDeArquivoSeguro"/> e de <see cref="NomeDeEntradaDoPacote"/>) e RECONSTROI o caminho a partir das partes validadas, dentro de
/// <c>dados\</c> da area; confere ainda que o resultado esta debaixo dela. Qualquer outra coisa devolve null e nada e gravado. Arquivo novo
/// (CreateNew: nunca sobrescreve), em fluxo (blocos de 256 KiB), com a leitura LIMITADA ao tamanho do manifesto (declaracao mentirosa nunca vira
/// escrita alem do declarado), SHA-256 calculado na mesma passada e conferido contra o manifesto, e fsync de cada arquivo. Sem links
/// simbolicos nem junctions: a pasta de cada livro e o arquivo gravado sao conferidos depois de criados.
/// </summary>
internal sealed class ExtratorDoPacote
{
    private const string NomeDaPastaDosLivros = "livros";
    private const string ExtensaoDoPdf = ".pdf";

    private readonly OpcoesDoBackup _opcoes;

    public ExtratorDoPacote(OpcoesDoBackup opcoes) => _opcoes = opcoes;

    /// <summary>Nome de entrada que o restaurador sabe instalar: o banco ou <c>livros/&lt;guid canonico&gt;/&lt;nome seguro&gt;.pdf</c>.</summary>
    public static bool EhLayoutDeRestauracao(string? nome) => SepararNome(nome, out _, out _) != TipoDeEntrada.Nenhum;

    /// <summary>
    /// Caminho de destino de uma entrada dentro de <paramref name="pastaDeDados"/>, reconstruido do layout validado. null = a entrada nao e
    /// do layout (ou o resultado escaparia da pasta): quem chama a recusa.
    /// </summary>
    public static string? ResolverDestino(string pastaDeDados, string? nomeDaEntrada)
    {
        var tipo = SepararNome(nomeDaEntrada, out var id, out var nomeDoPdf);
        if (tipo == TipoDeEntrada.Nenhum)
        {
            return null;
        }

        var baseCompleta = Path.GetFullPath(pastaDeDados);
        var destino = tipo == TipoDeEntrada.Banco
            ? Path.Combine(baseCompleta, ManifestoDoBackup.NomeDoBanco)
            : Path.Combine(baseCompleta, NomeDaPastaDosLivros, id!, nomeDoPdf!);
        var cheio = Path.GetFullPath(destino);
        var prefixo = Path.TrimEndingDirectorySeparator(baseCompleta) + Path.DirectorySeparatorChar;
        return cheio.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase) ? cheio : null;
    }

    private enum TipoDeEntrada
    {
        Nenhum,
        Banco,
        Pdf,
    }

    private static TipoDeEntrada SepararNome(string? nome, out string? id, out string? nomeDoPdf)
    {
        id = null;
        nomeDoPdf = null;
        if (!NomeDeEntradaDoPacote.EhSeguro(nome))
        {
            return TipoDeEntrada.Nenhum;
        }

        if (nome == ManifestoDoBackup.NomeDoBanco)
        {
            return TipoDeEntrada.Banco;
        }

        var partes = nome!.Split('/');
        if (partes.Length != 3 || partes[0] != NomeDaPastaDosLivros
            || !Guid.TryParseExact(partes[1], "D", out var guid) || guid == Guid.Empty || partes[1] != guid.ToString("D"))
        {
            return TipoDeEntrada.Nenhum;
        }

        if (!NomeDeArquivoSeguro.EhSeguro(partes[2]) || !partes[2].EndsWith(ExtensaoDoPdf, StringComparison.OrdinalIgnoreCase))
        {
            return TipoDeEntrada.Nenhum;
        }

        id = guid.ToString("D");
        nomeDoPdf = partes[2];
        return TipoDeEntrada.Pdf;
    }

    /// <summary>
    /// Extrai a entrada para o destino reconstruido e confere tamanho e SHA-256. Devolve null se tudo confere, ou o problema (texto sem
    /// caminho). Falha de gravacao lanca <see cref="FalhaNaGravacaoDaAreaException"/>; falha de leitura do pacote, <see cref="FalhaNaLeituraDoPacoteException"/>.
    /// O arquivo parcial fica no lugar: quem chama apaga a area inteira.
    /// </summary>
    public async Task<ProblemaDaExtracao?> ExtrairAsync(
        ZipArchiveEntry entrada, EntradaDoManifesto esperado, string pastaDeDados, byte[] buffer, Action<int> aoGravar, CancellationToken ct)
    {
        var destino = ResolverDestino(pastaDeDados, esperado.Caminho);
        if (destino is null)
        {
            return new ProblemaDaExtracao(MotivoDaRecusa.Hostil, "o caminho da entrada nao segue o layout do backup");
        }

        // O nome que o ZIP guarda tem de ser o do manifesto (a entrada foi achada pelo nome; isto protege contra troca de entrada).
        if (!string.Equals(entrada.FullName, esperado.Caminho, StringComparison.Ordinal))
        {
            return new ProblemaDaExtracao(MotivoDaRecusa.Hostil, "a entrada do pacote nao e a que o manifesto descreve");
        }

        Stream origem;
        try
        {
            origem = entrada.Open();
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException)
        {
            return new ProblemaDaExtracao(MotivoDaRecusa.Inconsistente, "os dados da entrada estao corrompidos ou em formato nao suportado");
        }
        catch (IOException e)
        {
            throw new FalhaNaLeituraDoPacoteException(e);
        }

        await using (origem.ConfigureAwait(false))
        {
            Stream saida;
            try
            {
                var pasta = Path.GetDirectoryName(destino)!;
                Directory.CreateDirectory(pasta);
                if ((new DirectoryInfo(pasta).Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException("A pasta de destino e um ponto de reanalise.");
                }

                saida = _opcoes.CriarArquivoDaExtracao(destino);
            }
            catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
            {
                throw new FalhaNaGravacaoDaAreaException(e);
            }

            try
            {
                var problema = await CopiarAsync(origem, saida, esperado, buffer, aoGravar, ct).ConfigureAwait(false);
                if (problema is not null)
                {
                    return problema;
                }

                await FecharComFsyncAsync(saida).ConfigureAwait(false);
                saida = null!;
                return ConferirArquivoGravado(destino, esperado.Tamanho);
            }
            finally
            {
                if (saida is not null)
                {
                    try
                    {
                        await saida.DisposeAsync().ConfigureAwait(false);
                    }
                    catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
                    {
                        // A area inteira e apagada por quem chama.
                    }
                }
            }
        }
    }

    private static async Task<ProblemaDaExtracao?> CopiarAsync(
        Stream origem, Stream saida, EntradaDoManifesto esperado, byte[] buffer, Action<int> aoGravar, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long lidos = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            // Um byte alem do declarado basta para provar "maior que o manifesto"; nunca se le nem grava mais que isso.
            var pedido = (int)Math.Min(buffer.Length, esperado.Tamanho + 1 - lidos);
            if (pedido <= 0)
            {
                return Incoerente("o conteudo e maior que o tamanho do manifesto");
            }

            int n;
            try
            {
                n = await origem.ReadAsync(buffer.AsMemory(0, pedido), ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException or NotSupportedException)
            {
                return Incoerente("os dados da entrada estao corrompidos ou truncados");
            }
            catch (IOException e)
            {
                throw new FalhaNaLeituraDoPacoteException(e);
            }

            if (n == 0)
            {
                break;
            }

            if (lidos + n > esperado.Tamanho)
            {
                return Incoerente("o conteudo e maior que o tamanho do manifesto");
            }

            hash.AppendData(buffer, 0, n);
            try
            {
                await saida.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            }
            catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
            {
                throw new FalhaNaGravacaoDaAreaException(e);
            }

            lidos += n;
            aoGravar(n);
        }

        if (lidos != esperado.Tamanho)
        {
            return Incoerente($"o conteudo tem {lidos} bytes e o manifesto declara {esperado.Tamanho}");
        }

        return string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), esperado.Sha256, StringComparison.OrdinalIgnoreCase)
            ? null
            : Incoerente("o SHA-256 do conteudo nao confere com o manifesto");
    }

    private static ProblemaDaExtracao Incoerente(string descricao) => new(MotivoDaRecusa.Inconsistente, descricao);

    private const int ErroDeDiscoCheio = 0x70;
    private const int ErroDeDiscoCheioNoHandle = 0x27;

    /// <summary>A causa de uma falha de gravacao e "disco cheio" (ERROR_DISK_FULL ou ERROR_HANDLE_DISK_FULL).</summary>
    public static bool EhDiscoCheio(Exception e) =>
        e is IOException && (e.HResult & 0xFFFF) is ErroDeDiscoCheio or ErroDeDiscoCheioNoHandle;

    private static async Task FecharComFsyncAsync(Stream saida)
    {
        try
        {
            await saida.FlushAsync().ConfigureAwait(false);
            if (saida is FileStream arquivo)
            {
                arquivo.Flush(flushToDisk: true);
            }

            await saida.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
        {
            throw new FalhaNaGravacaoDaAreaException(e);
        }
    }

    private static ProblemaDaExtracao? ConferirArquivoGravado(string destino, long tamanho)
    {
        try
        {
            var info = new FileInfo(destino);
            if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            {
                return Incoerente("o arquivo gravado nao e um arquivo comum");
            }

            return info.Length == tamanho ? null : Incoerente("o arquivo gravado nao tem o tamanho esperado");
        }
        catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
        {
            throw new FalhaNaGravacaoDaAreaException(e);
        }
    }
}
