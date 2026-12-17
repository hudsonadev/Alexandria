namespace Alexandria.Domain;

/// <summary>Como a capa do livro e escolhida (DEC-055): pagina 1 (padrao), uma pagina do PDF, ou a capa desenhada pelo aplicativo.</summary>
public enum ModoDaCapa
{
    /// <summary>Pagina 1 do PDF. E o valor de todo livro que nunca teve a capa escolhida (e o <c>default</c>).</summary>
    Primeira = 0,

    /// <summary>Uma pagina escolhida (<see cref="EscolhaDaCapa.Pagina"/>).</summary>
    Pagina = 1,

    /// <summary>A capa desenhada (sem imagem do PDF).</summary>
    Desenhada = 2,
}

/// <summary>
/// Escolha da capa de um livro (<c>book.cover_mode</c> e <c>book.cover_page</c>). <see cref="Pagina"/> so existe no modo <see cref="ModoDaCapa.Pagina"/>
/// (&gt;= 1); nos outros e sempre nulo. O <c>default</c> e "pagina 1". A escolha nao conhece o total de paginas do PDF: quem a le usa
/// <see cref="PaginaDaCapa"/>, que trata pagina fora do documento como pagina 1 SEM alterar o valor guardado (voltar o PDF antigo restaura a escolha).
/// </summary>
public readonly record struct EscolhaDaCapa
{
    public ModoDaCapa Modo { get; }

    public int? Pagina { get; }

    public EscolhaDaCapa(ModoDaCapa modo, int? pagina = null)
    {
        if (!Enum.IsDefined(modo))
        {
            throw new ArgumentOutOfRangeException(nameof(modo), modo, null);
        }

        if (modo == ModoDaCapa.Pagina)
        {
            if (pagina is null or < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(pagina), pagina, "No modo pagina, a pagina deve ser 1 ou mais.");
            }
        }
        else if (pagina is not null)
        {
            throw new ArgumentException("So o modo pagina tem numero de pagina.", nameof(pagina));
        }

        Modo = modo;
        Pagina = pagina;
    }

    public static EscolhaDaCapa Primeira => default;

    public static EscolhaDaCapa Desenhada => new(ModoDaCapa.Desenhada);

    public static EscolhaDaCapa DaPagina(int pagina) => new(ModoDaCapa.Pagina, pagina);

    /// <summary>
    /// A pagina a renderizar para um PDF de <paramref name="totalPaginas"/> paginas, ou nulo na capa desenhada. <see cref="ModoDaCapa.Primeira"/> vale 1;
    /// <see cref="ModoDaCapa.Pagina"/> vale a pagina escolhida, ou 1 se ela passa do total (o valor guardado nao muda).
    /// </summary>
    public int? PaginaDaCapa(int totalPaginas) => Modo switch
    {
        ModoDaCapa.Desenhada => null,
        ModoDaCapa.Pagina when Pagina!.Value <= totalPaginas => Pagina.Value,
        _ => 1,
    };
}
