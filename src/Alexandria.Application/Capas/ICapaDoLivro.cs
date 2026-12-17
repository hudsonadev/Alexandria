using Alexandria.Domain;

namespace Alexandria.Application.Capas;

/// <summary>Le a escolha da capa de um livro (Editar informacoes e menu do Leitor). Livro inexistente: <c>CodigosDeErro.Catalogo.LivroNaoEncontrado</c>.</summary>
public interface IObterCapaDoLivro
{
    Task<Resultado<CapaDoLivro>> ExecutarAsync(LivroId id, CancellationToken ct);
}

/// <summary>
/// Grava a escolha da capa (DEC-055): <see cref="EscolhaDaCapa.Primeira"/> e <see cref="EscolhaDaCapa.Desenhada"/> zeram a pagina; <see cref="ModoDaCapa.Pagina"/> exige
/// 1 a total de paginas do PDF atual (senao <c>CodigosDeErro.Capa.PaginaForaDoLivro</c> e nada muda) e a pagina 1 e guardada como <see cref="ModoDaCapa.Primeira"/> (um estado so
/// para "pagina 1"). Devolve a escolha como foi guardada. Livro inexistente: <c>LivroNaoEncontrado</c>; banco que recusa: <c>FalhaAoGravar</c>.
/// </summary>
public interface IDefinirCapaDoLivro
{
    Task<Resultado<CapaDoLivro>> ExecutarAsync(LivroId id, EscolhaDaCapa escolha, CancellationToken ct);

    /// <summary>
    /// "Usar esta pagina como capa" (Leitor): o numero vem da tela, entao pagina menor que 1 ou maior que o total volta como <c>PaginaForaDoLivro</c> (nunca excecao).
    /// Mesmas regras de <see cref="ExecutarAsync"/>; pagina 1 vira <see cref="ModoDaCapa.Primeira"/>.
    /// </summary>
    Task<Resultado<CapaDoLivro>> EscolherPaginaAsync(LivroId id, int pagina, CancellationToken ct);
}
