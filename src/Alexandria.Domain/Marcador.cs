namespace Alexandria.Domain;

/// <summary>Marcador de pagina. Unico por (livro, pagina): a unicidade e garantida pelo repositorio.</summary>
public sealed class Marcador
{
    public Guid Id { get; }
    public LivroId LivroId { get; }
    public NumeroPagina Pagina { get; }
    public DateTimeOffset CriadoEm { get; }

    public Marcador(Guid id, LivroId livroId, NumeroPagina pagina, DateTimeOffset criadoEm)
    {
        Id = Guarda.IdNaoVazio(id, nameof(id));
        LivroId = Guarda.LivroValido(livroId, nameof(livroId));
        Pagina = Guarda.PaginaValida(pagina, nameof(pagina));
        CriadoEm = criadoEm;
    }

    public static Marcador Novo(LivroId livroId, NumeroPagina pagina, DateTimeOffset agora) =>
        new(IdentificadoresV7.Novo(agora), livroId, pagina, agora);
}
