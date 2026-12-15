using System.Globalization;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// Um caractere do PDF segundo o PdfPig (leitor INDEPENDENTE do PDF.js), no espaco da pagina SEM rotacao, em pontos, y para cima:
/// <c>X0</c>/<c>X1</c> = avanco horizontal (linha de base), <c>Base</c> = linha de base, <c>Topo</c>/<c>Fundo</c> = retangulo do glifo.
/// </summary>
internal sealed record LetraDoPdf(string Valor, double X0, double X1, double Base, double Fonte, double Topo, double Fundo);

internal sealed record PalavraDoPdf(IReadOnlyList<LetraDoPdf> Letras)
{
    public string Texto => string.Concat(Letras.Select(l => l.Valor));
}

/// <summary>Uma linha de texto horizontal (letras ordenadas por x, sem espacos) e suas palavras.</summary>
internal sealed record LinhaDoPdf(IReadOnlyList<PalavraDoPdf> Palavras)
{
    public double Base => Palavras[0].Letras[0].Base;

    public double Fonte => Palavras.SelectMany(p => p.Letras).Average(l => l.Fonte);
}

/// <summary>Pagina lida pelo PdfPig: caixa visivel (CropBox interseccao MediaBox), /Rotate e linhas horizontais.</summary>
internal sealed record PaginaDoOraculo(double[] Caixa, int Rotate, IReadOnlyList<LinhaDoPdf> Linhas, int LetrasNaoHorizontais)
{
    public double Largura => Caixa[2] - Caixa[0];

    public double Altura => Caixa[3] - Caixa[1];

    /// <summary>(x, y) em pontos do PDF para o espaco normalizado [0,1] sem rotacao, origem no canto superior esquerdo.</summary>
    public (double U, double V) Normalizar(double x, double y) => ((x - Caixa[0]) / Largura, (Caixa[3] - y) / Altura);
}

internal static class OraculoDePdf
{
    public static PaginaDoOraculo Ler(string caminho, int pagina)
    {
        using var documento = PdfDocument.Open(caminho, new ParsingOptions { UseLenientParsing = true });
        return Converter(documento.GetPage(pagina));
    }

    public static PaginaDoOraculo Ler(PdfDocument documento, int pagina) => Converter(documento.GetPage(pagina));

    public static PaginaDoOraculo Ler(byte[] pdf, int pagina)
    {
        using var documento = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true });
        return Converter(documento.GetPage(pagina));
    }

    private static PaginaDoOraculo Converter(Page p)
    {
        // O PdfPig aplica /Rotate as coordenadas das letras. O oraculo vale no espaco SEM rotacao: para paginas com /Rotate o teste
        // le o "gemeo sem rotacao" (mesmo conteudo e caixas, /Rotate 0), que o PDF.js nunca ve.
        if (p.Rotation.Value != 0)
        {
            throw new InvalidOperationException("O oraculo so le paginas com /Rotate 0; use o gemeo sem rotacao.");
        }

        var m = p.MediaBox.Bounds;
        var c = p.CropBox.Bounds;
        double[] caixa = [Math.Max(m.Left, c.Left), Math.Max(m.Bottom, c.Bottom), Math.Min(m.Right, c.Right), Math.Min(m.Top, c.Top)];
        var letras = new List<LetraDoPdf>();
        var naoHorizontais = 0;
        foreach (var l in p.Letters)
        {
            if (string.IsNullOrWhiteSpace(l.Value))
            {
                continue;
            }

            if (l.TextOrientation != TextOrientation.Horizontal)
            {
                naoHorizontais++;
                continue;
            }

            // O PdfPig entrega as letras relativas ao canto inferior esquerdo da CropBox (medido com a fixture de CropBox): devolve ao espaco do PDF.
            var g = l.BoundingBox;
            letras.Add(new LetraDoPdf(l.Value, l.StartBaseLine.X + c.Left, l.EndBaseLine.X + c.Left, l.StartBaseLine.Y + c.Bottom, l.PointSize, g.Top + c.Bottom, g.Bottom + c.Bottom));
        }

        return new PaginaDoOraculo(caixa, p.Rotation.Value, AgruparEmLinhas(letras), naoHorizontais);
    }

    private static List<LinhaDoPdf> AgruparEmLinhas(List<LetraDoPdf> letras)
    {
        var linhas = new List<LinhaDoPdf>();
        var porBase = new List<List<LetraDoPdf>>();
        foreach (var l in letras.OrderByDescending(x => x.Base).ThenBy(x => x.X0))
        {
            var atual = porBase.Count > 0 ? porBase[^1] : null;
            if (atual is not null && Math.Abs(atual[0].Base - l.Base) <= 0.2 * Math.Max(1, l.Fonte))
            {
                atual.Add(l);
            }
            else
            {
                porBase.Add([l]);
            }
        }

        foreach (var grupo in porBase)
        {
            var ordenadas = grupo.OrderBy(l => l.X0).ToList();
            var palavras = new List<PalavraDoPdf>();
            var corrente = new List<LetraDoPdf> { ordenadas[0] };
            for (var i = 1; i < ordenadas.Count; i++)
            {
                var anterior = ordenadas[i - 1];
                var lacuna = ordenadas[i].X0 - anterior.X1;
                if (lacuna > 0.15 * Math.Max(1, anterior.Fonte))
                {
                    palavras.Add(new PalavraDoPdf(corrente));
                    corrente = [];
                }

                corrente.Add(ordenadas[i]);
            }

            palavras.Add(new PalavraDoPdf(corrente));
            linhas.Add(new LinhaDoPdf(palavras));
        }

        return linhas;
    }

    /// <summary>
    /// As linhas esperadas para um trecho (texto sem espacos, unico na pagina): so as letras do trecho, linha a linha, em ordem de leitura
    /// (de cima para baixo). Devolve nulo se o trecho nao existe ou nao e unico para o oraculo.
    /// </summary>
    public static IReadOnlyList<LinhaEsperada>? LinhasDoTrecho(PaginaDoOraculo pagina, string alvo)
    {
        var letras = pagina.Linhas.OrderByDescending(l => l.Base).SelectMany(l => l.Palavras.SelectMany(p => p.Letras).Select(x => (Linha: l, Letra: x))).ToList();
        var texto = string.Concat(letras.Select(x => x.Letra.Valor));
        var primeiro = texto.IndexOf(alvo, StringComparison.Ordinal);
        if (primeiro < 0 || texto.IndexOf(alvo, primeiro + 1, StringComparison.Ordinal) >= 0)
        {
            return null;
        }

        var usadas = new List<(LinhaDoPdf Linha, LetraDoPdf Letra)>();
        var acumulado = 0;
        foreach (var x in letras)
        {
            if (acumulado >= primeiro && acumulado < primeiro + alvo.Length)
            {
                usadas.Add(x);
            }

            acumulado += x.Letra.Valor.Length;
        }

        return [.. usadas.GroupBy(x => x.Linha).Select(g => new LinhaEsperada(
            g.Min(x => x.Letra.X0), g.Max(x => x.Letra.X1), g.Key.Base, g.Average(x => x.Letra.Fonte), g.Max(x => x.Letra.Topo), g.Min(x => x.Letra.Fundo)))];
    }

    public static string SemEspacos(string texto)
    {
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            if (!char.IsWhiteSpace(c))
            {
                sb.Append(c);
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    public static string Formatar(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
}
