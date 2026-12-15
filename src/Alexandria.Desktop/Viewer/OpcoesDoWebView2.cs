namespace Alexandria.Desktop.Viewer;

/// <summary>
/// Onde ficam os arquivos do viewer e o perfil do WebView2 (cache, cookies: ARCHITECTURE 3.3). O perfil fica na raiz de
/// dados configuravel (<c>&lt;raiz&gt;\webview2</c>), nunca ao lado do executavel.
/// </summary>
/// <param name="PastaDoViewer">Pasta <c>Viewer</c> copiada para ao lado do executavel (index.html, viewer.js, pdfjs\).</param>
/// <param name="PastaDoPerfil">Pasta de dados do usuario do WebView2.</param>
/// <param name="Diagnostico">Liga o <c>diagnostico</c> do viewer (so build de teste).</param>
/// <param name="FerramentasDeDesenvolvimento">Liga o DevTools (so build de desenvolvimento; padrao desligado).</param>
public sealed record OpcoesDoWebView2(
    string PastaDoViewer,
    string PastaDoPerfil,
    bool Diagnostico = false,
    bool FerramentasDeDesenvolvimento = false)
{
    public const string NomeDaPastaDoPerfil = "webview2";

    public const string NomeDaPastaDoViewer = "Viewer";

    /// <summary>Pasta do viewer ao lado do executavel do app.</summary>
    public static string PastaPadraoDoViewer() => Path.Combine(AppContext.BaseDirectory, NomeDaPastaDoViewer);

    /// <summary>Perfil dentro da raiz de dados (ex.: o valor de <c>PastasDoAplicativo.Raiz</c>).</summary>
    public static string PastaDoPerfilNaRaiz(string raizDeDados) => Path.Combine(raizDeDados, NomeDaPastaDoPerfil);
}
