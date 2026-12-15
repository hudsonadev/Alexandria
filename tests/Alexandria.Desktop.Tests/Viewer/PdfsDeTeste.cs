using System.Globalization;
using System.Text;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// PDFs sinteticos minimos para os testes do viewer: paginas com texto Helvetica (nao embutida: o PDF.js usa a fonte do
/// sistema), tamanho e /Rotate configuraveis, e variantes danificadas. Tudo gerado aqui; nada vem de livros/.
/// </summary>
internal static class PdfsDeTeste
{
    public sealed record Pagina(string Texto, int Rotacao = 0, double Largura = 595, double Altura = 842);

    public static byte[] Gerar(IReadOnlyList<Pagina> paginas)
    {
        var objetos = new List<string>();
        // 1 = catalogo, 2 = arvore de paginas, 3 = fonte; depois, por pagina: pagina e conteudo.
        objetos.Add("<< /Type /Catalog /Pages 2 0 R >>");
        var filhos = string.Join(" ", paginas.Select((_, i) => $"{4 + (2 * i)} 0 R"));
        objetos.Add($"<< /Type /Pages /Kids [{filhos}] /Count {paginas.Count} >>");
        objetos.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        for (var i = 0; i < paginas.Count; i++)
        {
            var p = paginas[i];
            var rotate = p.Rotacao == 0 ? string.Empty : $" /Rotate {p.Rotacao}";
            objetos.Add(string.Create(CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {p.Largura} {p.Altura}]{rotate} /Resources << /Font << /F1 3 0 R >> >> /Contents {5 + (2 * i)} 0 R >>"));
            var conteudo = string.Create(CultureInfo.InvariantCulture, $"BT /F1 24 Tf 72 {p.Altura - 100} Td ({p.Texto}) Tj ET");
            objetos.Add($"<< /Length {conteudo.Length} >>\nstream\n{conteudo}\nendstream");
        }

        var saida = new StringBuilder("%PDF-1.4\n");
        var posicoes = new List<int>();
        for (var i = 0; i < objetos.Count; i++)
        {
            posicoes.Add(saida.Length);
            saida.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objetos[i]}\nendobj\n");
        }

        var xref = saida.Length;
        saida.Append(CultureInfo.InvariantCulture, $"xref\n0 {objetos.Count + 1}\n0000000000 65535 f \n");
        foreach (var pos in posicoes)
        {
            saida.Append(pos.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        saida.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objetos.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(saida.ToString());
    }

    public static byte[] Simples(int paginas = 3) =>
        Gerar([.. Enumerable.Range(1, paginas).Select(i => new Pagina($"Pagina {i} de teste ALEXANDRIA"))]);

    public static byte[] Truncado()
    {
        var inteiro = Simples(20);
        return inteiro[..(inteiro.Length * 6 / 10)];
    }

    public static string PastaDeFixtures()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidato = Path.Combine(dir.FullName, "tests", "Alexandria.Desktop.Tests", "Viewer", "Fixtures");
            if (Directory.Exists(candidato))
            {
                return candidato;
            }
        }

        throw new DirectoryNotFoundException("Fixtures do viewer nao encontradas acima de " + AppContext.BaseDirectory);
    }
}
