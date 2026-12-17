namespace Alexandria.Domain;

/// <summary>Livro da biblioteca. Persistido em duas tabelas (book e book_file); o mapeamento e da Infrastructure.</summary>
public sealed class Livro
{
    public LivroId Id { get; }
    public string Titulo { get; }
    public string? Autor { get; }
    public string? Editora { get; }
    public int? Ano { get; }
    public string? Descricao { get; }
    public FonteDosMetadados Fonte { get; }
    /// <summary>Relativo a pasta de dados; nunca absoluto.</summary>
    public string ArquivoRelativo { get; }
    public string NomeOriginal { get; }
    public long TamanhoBytes { get; }
    public HashSha256 Hash { get; }
    public int TotalPaginas { get; }
    public SituacaoTexto SituacaoTexto { get; }
    public int VersaoIndice { get; }
    public DateTimeOffset ImportadoEm { get; }
    public DateTimeOffset? UltimaLeituraEm { get; }

    /// <summary>Escolha da capa (DEC-055). Livro novo: pagina 1.</summary>
    public EscolhaDaCapa Capa { get; }

    public Livro(
        LivroId id, string titulo, string? autor, string? editora, int? ano, string? descricao,
        FonteDosMetadados fonte, string arquivoRelativo, string nomeOriginal, long tamanhoBytes, HashSha256 hash, int totalPaginas,
        SituacaoTexto situacaoTexto, int versaoIndice, DateTimeOffset importadoEm, DateTimeOffset? ultimaLeituraEm, EscolhaDaCapa capa = default)
    {
        if (ano is < 1 or > 9999)
            throw new ArgumentOutOfRangeException(nameof(ano), ano, "Esperado ano entre 1 e 9999.");
        ArgumentOutOfRangeException.ThrowIfLessThan(tamanhoBytes, 1L, nameof(tamanhoBytes));
        ArgumentOutOfRangeException.ThrowIfLessThan(totalPaginas, 1, nameof(totalPaginas));
        ArgumentOutOfRangeException.ThrowIfNegative(versaoIndice, nameof(versaoIndice));
        if (ultimaLeituraEm is { } leitura && leitura < importadoEm)
            throw new ArgumentException("A ultima leitura nao pode ser anterior a importacao.", nameof(ultimaLeituraEm));

        Id = Guarda.LivroValido(id, nameof(id));
        Titulo = Guarda.TextoNaoVazio(titulo, nameof(titulo));
        Autor = autor;
        Editora = editora;
        Ano = ano;
        Descricao = descricao;
        Fonte = Enum.IsDefined(fonte) ? fonte : throw new ArgumentOutOfRangeException(nameof(fonte), fonte, null);
        ArquivoRelativo = ValidarCaminhoRelativo(arquivoRelativo);
        NomeOriginal = Guarda.TextoNaoVazio(nomeOriginal, nameof(nomeOriginal));
        TamanhoBytes = tamanhoBytes;
        Hash = hash;
        TotalPaginas = totalPaginas;
        SituacaoTexto = situacaoTexto;
        VersaoIndice = versaoIndice;
        ImportadoEm = importadoEm;
        UltimaLeituraEm = ultimaLeituraEm;
        Capa = capa;
    }

    /// <summary>Mesma regra do CHECK de book_file.rel_path (DATA-MODEL 2.6): relativo, com "/", sem ".." como segmento.</summary>
    private static string ValidarCaminhoRelativo(string caminho)
    {
        Guarda.TextoNaoVazio(caminho, nameof(caminho));
        var invalido = caminho.StartsWith('/')
            || caminho.Contains(':')
            || caminho.Contains('\\')
            || caminho.Split('/').Contains("..");
        if (invalido)
            throw new ArgumentException("O caminho deve ser relativo, usar '/' e nao conter '..'.", nameof(caminho));
        return caminho;
    }
}
