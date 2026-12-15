using System.Text.RegularExpressions;

namespace Alexandria.Desktop.Viewer;

/// <summary>
/// Origens virtuais do leitor (ARCHITECTURE 3.3). Nenhuma e um endereco real: so existem dentro do WebView2.
/// O viewer vem de <c>viewer.alexandria.local</c> (pasta mapeada, somente leitura); cada PDF vem de
/// <c>livros.alexandria.local</c>, atendido pelo host com um token de uso restrito (nunca um caminho).
/// </summary>
public static partial class HostsDoViewer
{
    public const string NomeDoViewer = "viewer.alexandria.local";
    public const string NomeDosLivros = "livros.alexandria.local";
    public const string OrigemDoViewer = "https://" + NomeDoViewer;
    public const string OrigemDosLivros = "https://" + NomeDosLivros;
    public const string PaginaInicial = OrigemDoViewer + "/index.html";

    /// <summary>Forma unica aceita de URL de livro: token de 32 hexadecimais minusculos e extensao .pdf.</summary>
    [GeneratedRegex("^https://livros\\.alexandria\\.local/[0-9a-f]{32}\\.pdf$", RegexOptions.CultureInvariant)]
    public static partial Regex UrlDeLivro();

    public static string MontarUrlDeLivro(string token) => $"{OrigemDosLivros}/{token}.pdf";
}
