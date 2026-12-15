using System.Globalization;
using System.Text;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// Um trecho de texto Helvetica no espaco da pagina SEM rotacao: (x, y) e a linha de base, em pontos, y para cima (PDF).
/// <c>Graus</c> (E4-5) gira o texto em torno de (x, y), anti-horario como no PDF (90 = vertical subindo, 270 = vertical descendo).
/// </summary>
internal sealed record TrechoNoPdf(double X, double Y, double Fonte, string Texto, double Graus = 0);

/// <summary>
/// Uma pagina sintetica da selecao (E4-1): caixa de midia, CropBox opcional, /Rotate e trechos em posicoes conhecidas.
/// <c>CropBox</c> = [x0, y0, x1, y1] em pontos. Sem CropBox a caixa visivel e a MediaBox.
/// </summary>
internal sealed record PaginaDeSelecao(double Largura, double Altura, int Rotacao, IReadOnlyList<TrechoNoPdf> Trechos, double[]? MediaBox = null, double[]? CropBox = null)
{
    /// <summary>Caixa visivel (CropBox interseccao MediaBox) em pontos: [x0, y0, x1, y1].</summary>
    public double[] CaixaVisivel
    {
        get
        {
            var m = MediaBox ?? [0, 0, Largura, Altura];
            if (CropBox is not { } c)
            {
                return m;
            }

            return [Math.Max(m[0], c[0]), Math.Max(m[1], c[1]), Math.Min(m[2], c[2]), Math.Min(m[3], c[3])];
        }
    }
}

/// <summary>Gerador de PDFs sinteticos para os testes de selecao: texto Helvetica (nao embutida), posicao exata, sem dependencia nova.</summary>
internal static class PdfsDeSelecao
{
    public static byte[] Gerar(IReadOnlyList<PaginaDeSelecao> paginas)
    {
        var objetos = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [" + string.Join(" ", paginas.Select((_, i) => $"{4 + (2 * i)} 0 R")) + $"] /Count {paginas.Count} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        };

        for (var i = 0; i < paginas.Count; i++)
        {
            var p = paginas[i];
            var media = p.MediaBox ?? [0, 0, p.Largura, p.Altura];
            var rotate = p.Rotacao == 0 ? string.Empty : $" /Rotate {p.Rotacao}";
            var crop = p.CropBox is { } c ? string.Create(CultureInfo.InvariantCulture, $" /CropBox [{c[0]} {c[1]} {c[2]} {c[3]}]") : string.Empty;
            objetos.Add(string.Create(CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [{media[0]} {media[1]} {media[2]} {media[3]}]{crop}{rotate} /Resources << /Font << /F1 3 0 R >> >> /Contents {5 + (2 * i)} 0 R >>"));
            var conteudo = new StringBuilder();
            foreach (var t in p.Trechos)
            {
                if (t.Graus == 0)
                {
                    conteudo.Append(string.Create(CultureInfo.InvariantCulture, $"BT /F1 {t.Fonte} Tf {t.X} {t.Y} Td ({Escapar(t.Texto)}) Tj ET\n"));
                    continue;
                }

                var rad = t.Graus * Math.PI / 180;
                var (cs, sn) = (Math.Round(Math.Cos(rad), 6), Math.Round(Math.Sin(rad), 6));
                conteudo.Append(string.Create(CultureInfo.InvariantCulture, $"BT /F1 {t.Fonte} Tf {cs} {sn} {-sn} {cs} {t.X} {t.Y} Tm ({Escapar(t.Texto)}) Tj ET\n"));
            }

            objetos.Add($"<< /Length {conteudo.Length} >>\nstream\n{conteudo}endstream");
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

    private static string Escapar(string texto) => texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);

    /// <summary>Pagina com <paramref name="linhas"/> linhas de texto minusculo (para passar de 500 retangulos): "linha0001" ... uma por linha.</summary>
    public static PaginaDeSelecao ComMuitasLinhas(int linhas, double passo = 2.4, double fonte = 2)
    {
        var altura = (linhas * passo) + 40;
        var trechos = Enumerable.Range(0, linhas).Select(i => new TrechoNoPdf(20, altura - 20 - (i * passo), fonte, $"linha{i + 1:D4}")).ToList();
        return new PaginaDeSelecao(300, altura, 0, trechos);
    }
}
