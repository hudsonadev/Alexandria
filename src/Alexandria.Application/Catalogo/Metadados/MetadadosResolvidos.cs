using Alexandria.Domain;

namespace Alexandria.Application.Catalogo.Metadados;

/// <summary>
/// Titulo e autor que o livro recebe na importacao (ARCHITECTURE 4.2). O titulo nunca e vazio e cabe no limite;
/// <c>Autor</c> e nulo quando o PDF nao trouxe um autor confiavel. <c>Fonte</c> segue o titulo: <see cref="FonteDosMetadados.Pdf"/>
/// so quando o titulo veio do PDF.
/// </summary>
public sealed record MetadadosResolvidos(string Titulo, string? Autor, FonteDosMetadados Fonte);
