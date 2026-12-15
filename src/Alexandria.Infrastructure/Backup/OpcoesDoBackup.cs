using System.IO.Compression;

namespace Alexandria.Infrastructure.Backup;

/// <summary>Volume do destino: espaco livre e sistema de arquivos; null = nao foi possivel saber (caminho de rede, por exemplo).</summary>
internal sealed record VolumeDoDestino(long? EspacoLivreEmBytes, string? SistemaDeArquivos);

/// <summary>Pontos de variacao do backup. Producao usa os padroes; os testes trocam so o que precisam (disco cheio, tamanho, medicoes).</summary>
internal sealed class OpcoesDoBackup
{
    /// <summary>Banco e manifesto: texto e paginas de indice comprimem bem.</summary>
    public CompressionLevel NivelDoBanco { get; init; } = CompressionLevel.Optimal;

    /// <summary>
    /// PDFs: modo "armazenar" (ARCHITECTURE 5.4). Medido nos 16 livros da amostra (50,8 MB): Fastest poupa 0,4% (10x mais lento) e
    /// Optimal 6% (24x mais lento); o PDF ja vem comprimido, e o pacote tem que passar de 100 MB/s.
    /// </summary>
    public CompressionLevel NivelDosPdfs { get; init; } = CompressionLevel.NoCompression;

    public int TamanhoDoBuffer { get; init; } = 256 * 1024;

    /// <summary>De quantos em quantos bytes gravados o progresso e emitido (alem de cada arquivo concluido).</summary>
    public long PassoDoProgressoEmBytes { get; init; } = 1024 * 1024;

    /// <summary>Folga somada ao tamanho estimado na checagem de espaco livre.</summary>
    public long MargemDeEspacoEmBytes { get; init; } = 16L * 1024 * 1024;

    /// <summary>Maior arquivo que o FAT32 comporta: 4 GB menos 1 byte. So os testes mudam, para provar a recusa sem gerar 4 GB.</summary>
    public long LimiteDoArquivoNoFat32 { get; init; } = uint.MaxValue;

    public Func<string, VolumeDoDestino> ConsultarVolume { get; init; } = ConsultarVolumeReal;

    /// <summary>Cria o <c>.partial</c> do pacote (que nao pode existir ainda), com exclusao de compartilhamento enquanto se escreve.</summary>
    public Func<string, Stream> CriarSaida { get; init; } = caminho =>
        new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.None);

    /// <summary>Abre um PDF para leitura; outros leitores continuam podendo le-lo (o viewer pode estar com ele aberto).</summary>
    public Func<string, Stream> AbrirPdf { get; init; } = caminho =>
        new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan | FileOptions.Asynchronous);

    /// <summary>Abre o pacote para a verificacao: leitura sequencial; outros leitores podem ler, ninguem escreve.</summary>
    public Func<string, Stream> AbrirPacote { get; init; } = caminho =>
        new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan | FileOptions.Asynchronous);

    /// <summary>Cria o arquivo onde o banco do pacote e extraido para a verificacao (pasta temporaria do app; nao pode existir).</summary>
    public Func<string, Stream> CriarArquivoDaExtracao { get; init; } = caminho =>
        new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.SequentialScan);

    /// <summary>
    /// Renomeia o <c>.partial</c> para o nome final SEM sobrescrever (falha com IOException se o destino existe). Na mesma pasta e, portanto,
    /// no mesmo volume, e uma troca de nome atomica: o nome final ou nao existe ou ja e o pacote inteiro. Os testes trocam para injetar corrida e falha.
    /// </summary>
    public Action<string, string> Mover { get; init; } = (origem, destino) => File.Move(origem, destino, overwrite: false);

    /// <summary>Tentativas de renomeacao quando algo (antivirus, indexador) segura o arquivo por um instante (violacao de compartilhamento).</summary>
    public int TentativasDeRenomeacao { get; init; } = 4;

    public TimeSpan PausaEntreTentativasDeRenomeacao { get; init; } = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Idade minima (pela ultima gravacao) para um <c>.partial</c> do proprio app, sem dono, ser tratado como lixo de uma execucao morta.
    /// Alem de ser mais velho que isto, ele precisa abrir com exclusao total (ninguem o esta usando).
    /// </summary>
    public TimeSpan IdadeMinimaDoPartialOrfao { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Maior manifesto aceito (descomprimido). Um manifesto de 100 mil livros tem poucos MB.</summary>
    public long LimiteDoManifestoEmBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>Maior numero de entradas aceito num pacote (1 banco + 1 manifesto + 1 PDF por livro).</summary>
    public int LimiteDeEntradas { get; init; } = 500_000;

    /// <summary>Maior soma de tamanhos descomprimidos declarados no pacote: acima disso e tratado como ZIP-bomb sem ler nada.</summary>
    public long LimiteDoTotalDescomprimidoEmBytes { get; init; } = 1L << 40;

    /// <summary>Razao maxima descomprimido/comprimido aceita numa entrada deflate (o teto teorico do deflate e ~1032).</summary>
    public int RazaoMaximaDeCompressao { get; init; } = 1100;

    /// <summary>
    /// Identificador do VOLUME de um caminho (E6-3): dois caminhos so servem de origem e destino de uma renomeacao atomica se o texto for igual.
    /// null = nao foi possivel saber. Os testes trocam para simular <c>temp\</c> em outro volume.
    /// </summary>
    public Func<string, string?> IdentificarVolume { get; init; } = VolumeDoWindows.Identificar;

    /// <summary>
    /// Idade minima (ultima gravacao) para uma area <c>restauracao-*</c> sem diario e sem uso ser tratada como lixo de uma execucao morta.
    /// Maior que a do .partial porque preparar uma biblioteca grande leva muito mais tempo (E6-3).
    /// </summary>
    public TimeSpan IdadeMinimaDaAreaOrfa { get; init; } = TimeSpan.FromHours(1);

    private static VolumeDoDestino ConsultarVolumeReal(string pasta)
    {
        try
        {
            var raiz = Path.GetPathRoot(pasta);
            if (string.IsNullOrEmpty(raiz))
            {
                return new VolumeDoDestino(null, null);
            }

            var unidade = new DriveInfo(raiz);
            return new VolumeDoDestino(unidade.AvailableFreeSpace, unidade.DriveFormat);
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return new VolumeDoDestino(null, null);
        }
    }
}
