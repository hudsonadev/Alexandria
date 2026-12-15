namespace Alexandria.Domain;

/// <summary>Validacoes de invariantes compartilhadas pelas entidades. Violacao e defeito: lanca excecao.</summary>
internal static class Guarda
{
    public static string TextoNaoVazio(string? valor, string nome)
    {
        ArgumentNullException.ThrowIfNull(valor, nome);
        if (string.IsNullOrWhiteSpace(valor))
            throw new ArgumentException("Nao pode ser vazio.", nome);
        return valor;
    }

    public static Guid IdNaoVazio(Guid valor, string nome)
    {
        if (valor == Guid.Empty)
            throw new ArgumentException("O identificador nao pode ser vazio.", nome);
        return valor;
    }

    public static NumeroPagina PaginaValida(NumeroPagina pagina, string nome)
    {
        if (pagina.Valor < 1)
            throw new ArgumentException("Pagina invalida (use new NumeroPagina(n), n >= 1).", nome);
        return pagina;
    }

    public static LivroId LivroValido(LivroId livro, string nome)
    {
        if (livro.Valor == Guid.Empty)
            throw new ArgumentException("Livro invalido (default).", nome);
        return livro;
    }
}
