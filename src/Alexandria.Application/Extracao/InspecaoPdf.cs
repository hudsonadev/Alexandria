namespace Alexandria.Application.Extracao;

/// <summary>
/// O que a inspecao descobre sem extrair texto de pagina. <c>TemTexto</c> e um indicio barato (alguma das primeiras
/// paginas tem caracteres), nao a classificacao de situacao do texto, que e do E5. <c>DetalheTecnico</c> e um codigo
/// curto (ex.: "pdfium_formato"), nunca caminho nem conteudo do livro.
/// </summary>
public sealed record InspecaoPdf(
    ClasseDoPdf Classe,
    int TotalPaginas,
    MetadadosPdf? Metadados,
    bool TemTexto,
    string? DetalheTecnico);
