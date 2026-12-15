namespace Alexandria.Domain;

/// <summary>Nota de pagina (DestaqueId nulo) ou nota de destaque. No maximo uma nota por destaque (repositorio).</summary>
public sealed class Anotacao
{
    public Guid Id { get; }
    public LivroId LivroId { get; }
    public NumeroPagina Pagina { get; }
    public Guid? DestaqueId { get; }
    public string Texto { get; }
    public DateTimeOffset CriadoEm { get; }
    public DateTimeOffset AtualizadaEm { get; }

    public bool EhNotaDeDestaque => DestaqueId is not null;

    public Anotacao(
        Guid id, LivroId livroId, NumeroPagina pagina, Guid? destaqueId, string texto,
        DateTimeOffset criadoEm, DateTimeOffset atualizadaEm)
    {
        ArgumentNullException.ThrowIfNull(texto);
        if (atualizadaEm < criadoEm)
            throw new ArgumentException("A atualizacao nao pode ser anterior a criacao.", nameof(atualizadaEm));

        Id = Guarda.IdNaoVazio(id, nameof(id));
        LivroId = Guarda.LivroValido(livroId, nameof(livroId));
        Pagina = Guarda.PaginaValida(pagina, nameof(pagina));
        DestaqueId = destaqueId is { } d ? Guarda.IdNaoVazio(d, nameof(destaqueId)) : null;
        Texto = texto;
        CriadoEm = criadoEm;
        AtualizadaEm = atualizadaEm;
    }

    public static Anotacao NovaDePagina(LivroId livroId, NumeroPagina pagina, string texto, DateTimeOffset agora) =>
        new(IdentificadoresV7.Novo(agora), livroId, pagina, null, texto, agora, agora);

    public static Anotacao NovaDeDestaque(LivroId livroId, NumeroPagina pagina, Guid destaqueId, string texto, DateTimeOffset agora) =>
        new(IdentificadoresV7.Novo(agora), livroId, pagina, Guarda.IdNaoVazio(destaqueId, nameof(destaqueId)), texto, agora, agora);

    public Anotacao ComTexto(string novoTexto, DateTimeOffset agora) =>
        new(Id, LivroId, Pagina, DestaqueId, novoTexto, CriadoEm, agora);
}
