using Alexandria.Application.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Desktop.Estante;

/// <summary>
/// A faixa "Continuar": o ultimo livro lido, com a posicao e quando. Valor imutavel e comparavel: recarregar a lista sem
/// mudanca nao troca o objeto, entao o foco do teclado na faixa nao se perde.
/// </summary>
public sealed record FaixaContinuarViewModel(
    LivroId Id,
    string Titulo,
    string? Autor,
    int PercentualLido,
    string? Posicao,
    string Quando,
    PaletaDeCapa Paleta)
{
    public string TituloDaCapa => Titulo.ToUpperInvariant();

    public string AutorDaCapa => Paleta.Digitalizado ? string.Empty : Autor ?? string.Empty;

    public bool MostrarAutor => !string.IsNullOrWhiteSpace(Autor);

    /// <summary>"Continuar lendo: Meditações, Marco Aurélio, p. 112 de 340, lido ontem, 22:40".</summary>
    public string NomeAcessivel =>
        "Continuar lendo: " + string.Join(", ", new[] { Titulo, Autor, Posicao, Quando.ToLowerInvariant() }.Where(t => !string.IsNullOrWhiteSpace(t)));

    public static FaixaContinuarViewModel? De(LivroResumo? livro, DateTimeOffset agora, TimeZoneInfo fuso)
    {
        if (livro is null)
        {
            return null;
        }

        var posicao = livro.PaginaAtual is { } pagina ? $"p. {pagina} de {livro.TotalPaginas}" : null;
        var quando = livro.UltimaLeituraEm is { } lido ? FormatadorDeTextos.QuandoLido(lido, agora, fuso) : string.Empty;
        var paleta = livro.SituacaoTexto == SituacaoTexto.SemCamadaDeTexto ? PaletaDeCapa.DeDigitalizado : PaletaDeCapa.Para(livro.Id);
        return new FaixaContinuarViewModel(livro.Id, livro.Titulo, livro.Autor, livro.PercentualLido, posicao, quando, paleta);
    }
}
