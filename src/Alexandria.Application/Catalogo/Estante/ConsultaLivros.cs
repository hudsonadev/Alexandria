namespace Alexandria.Application.Catalogo;

/// <summary>Campo pelo qual a Estante ordena (RF-004).</summary>
public enum CampoDeOrdenacao
{
    Titulo,
    Autor,
    ImportadoEm,

    /// <summary>Data da ultima leitura. Livros nunca abertos ficam sempre no fim, em qualquer direcao.</summary>
    LidoEm,
}

public enum DirecaoDaOrdenacao
{
    /// <summary>A a Z, do mais antigo para o mais novo.</summary>
    Crescente,

    /// <summary>Z a A, do mais novo para o mais antigo ("Lidos recentemente" = LidoEm decrescente).</summary>
    Decrescente,
}

/// <summary>
/// Consulta da Estante. <see cref="Texto"/> busca por titulo, autor e editora sem acento nem caixa (nulo, vazio ou so espacos = todos).
/// A ordenacao e total e estavel: empates sao desfeitos por chaves fixas, entao a mesma consulta devolve sempre a mesma ordem.
/// <see cref="Limite"/> nulo devolve tudo; <see cref="Deslocamento"/> pula esse tanto de livros (paginacao).
/// O padrao e "Lidos recentemente".
/// </summary>
public sealed record ConsultaLivros
{
    /// <summary>Maximo de caracteres do texto considerados na busca (o resto e ignorado).</summary>
    public const int TamanhoMaximoDoTexto = 200;

    public string? Texto { get; init; }

    public CampoDeOrdenacao Campo { get; init; } = CampoDeOrdenacao.LidoEm;

    public DirecaoDaOrdenacao Direcao { get; init; } = DirecaoDaOrdenacao.Decrescente;

    public int? Limite
    {
        get => _limite;
        init => _limite = value is < 1 ? throw new ArgumentOutOfRangeException(nameof(value), value, "O limite deve ser positivo.") : value;
    }

    public int Deslocamento
    {
        get => _deslocamento;
        init => _deslocamento = value < 0 ? throw new ArgumentOutOfRangeException(nameof(value), value, "O deslocamento nao pode ser negativo.") : value;
    }

    private readonly int? _limite;
    private readonly int _deslocamento;

    /// <summary>Todos os livros, lidos mais recentemente primeiro.</summary>
    public static ConsultaLivros Padrao { get; } = new();
}
