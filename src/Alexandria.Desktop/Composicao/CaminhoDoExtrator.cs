using System.IO;

namespace Alexandria.Desktop.Composicao;

/// <summary>
/// Onde fica o Alexandria.Extractor.exe: na pasta <c>extractor\</c> ao lado do exe do app (E2-3). O build e o publish
/// do Desktop copiam o Extractor e o binario nativo do PDFium para la; o app em si nao referencia o PDFium.
/// </summary>
internal static class CaminhoDoExtrator
{
    public const string Pasta = "extractor";
    public const string NomeDoExecutavel = "Alexandria.Extractor.exe";

    public static string Padrao() => Padrao(AppContext.BaseDirectory);

    public static string Padrao(string pastaDoAplicativo) => Path.Combine(pastaDoAplicativo, Pasta, NomeDoExecutavel);
}
