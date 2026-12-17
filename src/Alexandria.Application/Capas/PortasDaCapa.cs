using Alexandria.Domain;

namespace Alexandria.Application.Capas;

/// <summary>
/// Chave de um arquivo do cache de capas: <c>&lt;sha256&gt;-p&lt;pagina&gt;-h&lt;altura&gt;.jpg</c>. Pelo hash do PDF (e nao pelo livro) a miniatura sobrevive a restaurar backup, mover a
/// biblioteca e reimportar, e dois livros iguais dividem a imagem. Sem titulo nem caminho no nome.
/// </summary>
public readonly record struct ChaveDaCapa
{
    /// <summary>Altura da miniatura em cache (2x os 168 da grade da Estante); a largura vem da razao da pagina.</summary>
    public const int AlturaPadrao = 336;

    public HashSha256 Hash { get; }

    public int Pagina { get; }

    public int Altura { get; }

    public ChaveDaCapa(HashSha256 hash, int pagina, int altura = AlturaPadrao)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pagina, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(altura, 1);
        Hash = hash;
        Pagina = pagina;
        Altura = altura;
    }

    /// <summary>Nome do arquivo no cache.</summary>
    public string NomeDoArquivo => $"{Hash.Hex}-p{Pagina}-h{Altura}.jpg";
}

/// <summary>Uma miniatura valida no cache: o arquivo e as medidas lidas do proprio JPEG.</summary>
public sealed record CapaEmCache(string Caminho, int Largura, int Altura);

/// <summary>
/// Cache em disco das miniaturas (<c>&lt;Raiz&gt;\cache\covers\</c>, fora de <c>dados\</c> e do backup). Tudo e regeneravel: nenhuma operacao aqui lanca por arquivo
/// (leitura que falha = ausente; gravacao que falha = nao gravou e o chamador mostra a capa desenhada).
/// </summary>
public interface ICacheDeCapas
{
    /// <summary>A miniatura da chave, ou nulo se nao ha ou se o arquivo esta corrompido (truncado, zerado, nao-JPEG, altura diferente da chave): o corrompido e apagado.</summary>
    CapaEmCache? Ler(ChaveDaCapa chave);

    /// <summary>Grava o JPEG de forma atomica (arquivo temporario na mesma pasta e troca de nome) e respeita o teto de tamanho do cache. Devolve false se nao gravou (disco cheio, permissao).</summary>
    bool Gravar(ChaveDaCapa chave, ReadOnlySpan<byte> jpeg);

    /// <summary>
    /// Apaga as entradas cujo hash nao esta em <paramref name="hashesDosLivros"/>, os temporarios abandonados e as pastas de versoes antigas do gerador.
    /// Nao toca em arquivo que nao e do cache. Devolve quantas entradas (arquivos) apagou.
    /// </summary>
    int RemoverOrfaos(IReadOnlySet<HashSha256> hashesDosLivros);
}

/// <summary>Uma pagina de PDF renderizada em BGRA (4 bytes por pixel, linha sem preenchimento, fundo branco opaco, anotacoes incluidas).</summary>
public sealed record PaginaRenderizada(int Largura, int Altura, byte[] PixelsBgra, long PixelsNaoBrancos)
{
    /// <summary>Todos os pixels sao brancos. A Estante mostra a pagina assim mesmo (decisao do gestor, CAPA-DO-LIVRO 1, item 3).</summary>
    public bool EmBranco => PixelsNaoBrancos == 0;
}

/// <summary>
/// Renderiza uma pagina do PDF fora do processo do aplicativo (comando <c>capa</c> do extrator). Falhas esperadas voltam em <see cref="Resultado"/> com codigo de
/// <c>CodigosDeErro.Capa</c> ou <c>CodigosDeErro.Extracao</c> (extrator indisponivel, tempo esgotado, queda); cancelar lanca <see cref="OperationCanceledException"/>.
/// </summary>
public interface IRenderizadorDePagina
{
    Task<Resultado<PaginaRenderizada>> RenderizarAsync(string caminhoPdf, int pagina, int altura, CancellationToken ct);
}

/// <summary>Converte a pagina renderizada em JPEG (qualidade 85, sem transparencia). Implementado no Desktop com WPF (a Application nao referencia WPF).</summary>
public interface IConversorDeCapa
{
    /// <summary>Lanca excecao se nao consegue converter; o servico de capas trata como falha ao gerar (capa desenhada).</summary>
    byte[] ParaJpeg(PaginaRenderizada pagina);
}
