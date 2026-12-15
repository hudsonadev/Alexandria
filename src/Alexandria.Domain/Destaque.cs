namespace Alexandria.Domain;

/// <summary>Trecho destacado em UMA pagina. Os retangulos sao a ancora; a citacao e informativa (POC-1 R5).</summary>
public sealed class Destaque
{
    /// <summary>Convencao de coordenadas vigente (normalizadas, sem rotacao, origem no canto superior esquerdo).</summary>
    public const int VersaoGeometriaAtual = 1;

    public Guid Id { get; }
    public LivroId LivroId { get; }
    public NumeroPagina Pagina { get; }
    public IReadOnlyList<RetanguloNormalizado> Retangulos { get; }
    public string Citacao { get; }
    public int VersaoGeometria { get; }
    public DateTimeOffset CriadoEm { get; }

    public Destaque(
        Guid id, LivroId livroId, NumeroPagina pagina, IReadOnlyList<RetanguloNormalizado> retangulos,
        string citacao, int versaoGeometria, DateTimeOffset criadoEm)
    {
        ArgumentNullException.ThrowIfNull(retangulos);
        if (retangulos.Count == 0)
            throw new ArgumentException("O destaque precisa de ao menos um retangulo.", nameof(retangulos));
        ArgumentOutOfRangeException.ThrowIfLessThan(versaoGeometria, 1, nameof(versaoGeometria));

        Id = Guarda.IdNaoVazio(id, nameof(id));
        LivroId = Guarda.LivroValido(livroId, nameof(livroId));
        Pagina = Guarda.PaginaValida(pagina, nameof(pagina));
        Retangulos = retangulos.ToArray();
        Citacao = Guarda.TextoNaoVazio(citacao, nameof(citacao));
        VersaoGeometria = versaoGeometria;
        CriadoEm = criadoEm;
    }

    public static Destaque Novo(
        LivroId livroId, NumeroPagina pagina, IReadOnlyList<RetanguloNormalizado> retangulos, string citacao, DateTimeOffset agora) =>
        new(IdentificadoresV7.Novo(agora), livroId, pagina, retangulos, citacao, VersaoGeometriaAtual, agora);
}
