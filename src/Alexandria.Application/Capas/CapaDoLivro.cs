using Alexandria.Domain;

namespace Alexandria.Application.Capas;

/// <summary>A escolha da capa de um livro junto do total de paginas do PDF atual (para decidir a pagina efetiva).</summary>
public sealed record CapaDoLivro(LivroId Id, EscolhaDaCapa Escolha, int TotalPaginas)
{
    /// <summary>A pagina a mostrar (nulo na capa desenhada). Pagina escolhida maior que o total vale 1, sem apagar a escolha.</summary>
    public int? PaginaDaCapa => Escolha.PaginaDaCapa(TotalPaginas);

    /// <summary>Escolheu uma pagina que o PDF atual nao tem (o PDF foi trocado por um mais curto): a tela mostra a pagina 1 e a escolha segue guardada.</summary>
    public bool PaginaEscolhidaAusente => Escolha is { Modo: ModoDaCapa.Pagina, Pagina: { } pagina } && pagina > TotalPaginas;
}
