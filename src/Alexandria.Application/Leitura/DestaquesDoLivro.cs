using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>Limites dos destaques (ARCHITECTURE 2.3, DEC-019). Os do protocolo do viewer repetem estes numeros.</summary>
public static class LimitesDeDestaque
{
    /// <summary>Retangulos por destaque (um destaque e uma pagina): o mesmo CHECK de <c>highlight.rects</c> (DEC-019).</summary>
    public const int RetangulosPorDestaque = 500;

    /// <summary>
    /// Paginas por selecao (opcao A da selecao longa, ARCHITECTURE 3.6, DEC-021): um destaque POR PAGINA, no maximo 2, adjacentes.
    /// </summary>
    public const int PaginasPorSelecao = 2;

    /// <summary>
    /// Caracteres da citacao de UMA pagina. Igual ao limite do protocolo do viewer (20.000); a ARCHITECTURE 2.3 dizia 10.000 antes de a
    /// selecao do E4-1 fixar 20.000 por pagina. A citacao e informativa (POC-1 R5): cortar seria perder texto, recusar seria perder o destaque.
    /// </summary>
    public const int CaracteresDaCitacao = 20_000;

    /// <summary>
    /// Destaques por livro (uma linha por pagina destacada). Passando disto o destaque e recusado com <c>destaque_limite_do_livro</c>:
    /// protege o tamanho do <c>definirDestaques</c> e o desenho no viewer. Um livro de 400 paginas com 5 destaques por pagina fica em 2.000.
    /// </summary>
    public const int PorLivro = 2_000;
}

/// <summary>Os destaques do livro em ordem estavel (pagina, criacao, id) e a contagem do painel (so leitura).</summary>
public sealed record DestaquesDoLivro(IReadOnlyList<Destaque> Itens)
{
    public static DestaquesDoLivro Vazios { get; } = new([]);

    public int Contagem => Itens.Count;
}
