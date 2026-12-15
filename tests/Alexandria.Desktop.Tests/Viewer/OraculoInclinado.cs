using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// O envolvente de um trecho (E4-5), calculado pelo PdfPig, leitor INDEPENDENTE do PDF.js, no espaco normalizado da pagina SEM rotacao
/// (u para a direita, v para baixo, em [0,1]). <c>Vidro</c> = caixa dos retangulos dos glifos (PdfPig); <c>Tipografico</c> = caixa da linha
/// (avanco x [descendente, ascendente] do Helvetica da AFM: -0,207 e +0,718 do corpo). <c>AreaDoTextoPt2</c> = area do texto de verdade
/// (soma dos retangulos tipograficos orientados das letras do trecho, espacos entre elas incluidos), em pontos quadrados.
/// <c>AreaIdealPt2</c> = soma das caixas envolventes de cada TRECHO de texto (letras contiguas na mesma direcao) do trecho selecionado:
/// o que uma caixa envolvente por trecho, sem juntar trechos diferentes, cobriria. Dividir a area desenhada por ela mede a inflacao por mescla.
/// </summary>
internal sealed record EnvolventeDoTrecho(Caixa01 Vidro, Caixa01 Tipografico, double AreaDoTextoPt2, double AreaDaPaginaPt2, int Letras, double AreaIdealPt2, int Trechos)
{
    public double RazaoDaAreaDe(double areaDosRetangulosNormalizada) => areaDosRetangulosNormalizada * AreaDaPaginaPt2 / AreaDoTextoPt2;
}

/// <summary>Caixa alinhada aos eixos em [0,1] (u para a direita, v para baixo).</summary>
internal sealed record Caixa01(double U0, double V0, double U1, double V1)
{
    public double Largura => U1 - U0;

    public double Altura => V1 - V0;

    public double Area => Largura * Altura;

    public static Caixa01 Cobrindo(IEnumerable<(double U, double V)> pontos)
    {
        var l = pontos.ToList();
        return new Caixa01(l.Min(p => p.U), l.Min(p => p.V), l.Max(p => p.U), l.Max(p => p.V));
    }

    /// <summary>IoU 2D de duas caixas.</summary>
    public static double Iou(Caixa01 a, Caixa01 b)
    {
        var inter = Math.Max(0, Math.Min(a.U1, b.U1) - Math.Max(a.U0, b.U0)) * Math.Max(0, Math.Min(a.V1, b.V1) - Math.Max(a.V0, b.V0));
        var uniao = a.Area + b.Area - inter;
        return uniao <= 0 ? 0 : inter / uniao;
    }

    /// <summary>IoU 1D no eixo horizontal (projecao em u).</summary>
    public static double IouHorizontal(Caixa01 a, Caixa01 b) => Iou1D(a.U0, a.U1, b.U0, b.U1);

    /// <summary>IoU 1D no eixo vertical (projecao em v).</summary>
    public static double IouVertical(Caixa01 a, Caixa01 b) => Iou1D(a.V0, a.V1, b.V0, b.V1);

    private static double Iou1D(double a0, double a1, double b0, double b1)
    {
        var inter = Math.Max(0, Math.Min(a1, b1) - Math.Max(a0, b0));
        var uniao = Math.Max(a1, b1) - Math.Min(a0, b0);
        return uniao <= 0 ? 0 : inter / uniao;
    }

    /// <summary>Quanto a caixa <paramref name="a"/> deixa de cobrir <paramref name="b"/> em cada lado (positivo = falta cobrir), em unidades normalizadas.</summary>
    public (double Esq, double Topo, double Dir, double Base) FaltaParaCobrir(Caixa01 b) => (U0 - b.U0, V0 - b.V0, b.U1 - U1, b.V1 - V1);
}

internal static class OraculoInclinado
{
    private const double Ascendente = 0.718;
    private const double Descendente = 0.207;

    /// <summary>
    /// O envolvente do trecho <paramref name="alvo"/> (texto sem espacos, UNICO na pagina, na ordem do fluxo de conteudo do PDF) numa pagina
    /// com /Rotate 0 e sem CropBox deslocada. Nulo se o trecho nao existe ou nao e unico.
    /// </summary>
    public static EnvolventeDoTrecho? Calcular(byte[] pdfSemRotate, int pagina, string alvo)
    {
        using var documento = PdfDocument.Open(pdfSemRotate, new ParsingOptions { UseLenientParsing = true });
        var p = documento.GetPage(pagina);
        var m = p.MediaBox.Bounds;
        var c = p.CropBox.Bounds;
        double[] caixa = [Math.Max(m.Left, c.Left), Math.Max(m.Bottom, c.Bottom), Math.Min(m.Right, c.Right), Math.Min(m.Top, c.Top)];
        var (largura, altura) = (caixa[2] - caixa[0], caixa[3] - caixa[1]);

        var todas = p.Letters.ToList();
        var texto = string.Concat(todas.Where(l => !string.IsNullOrWhiteSpace(l.Value)).Select(l => l.Value));
        var primeiro = texto.IndexOf(alvo, StringComparison.Ordinal);
        if (primeiro < 0 || texto.IndexOf(alvo, primeiro + 1, StringComparison.Ordinal) >= 0)
        {
            return null;
        }

        // Indices (em "todas") da primeira e da ultima letra sem espaco do trecho.
        var visiveis = todas.Select((l, i) => (L: l, I: i)).Where(x => !string.IsNullOrWhiteSpace(x.L.Value)).ToList();
        var de = visiveis[primeiro].I;
        var ate = visiveis[primeiro + alvo.Length - 1].I;
        var letras = todas.Skip(de).Take(ate - de + 1).ToList();

        (double U, double V) Norm(PdfPoint pt) => ((pt.X - caixa[0]) / largura, (caixa[3] - pt.Y) / altura);
        var vidro = new List<(double, double)>();
        var grupos = new List<List<(double U, double V)>> { new() };
        Letter? anterior = null;
        var tipografico = new List<(double, double)>();
        var area = 0.0;
        foreach (var l in letras)
        {
            // O PdfPig entrega as letras relativas ao canto inferior esquerdo da CropBox (medido no E4-1): devolve ao espaco do PDF.
            PdfPoint Fora(PdfPoint pt) => new(pt.X + c.Left, pt.Y + c.Bottom);
            if (!string.IsNullOrWhiteSpace(l.Value))
            {
                var g = l.BoundingBox;
                vidro.AddRange([Norm(Fora(g.BottomLeft)), Norm(Fora(g.BottomRight)), Norm(Fora(g.TopLeft)), Norm(Fora(g.TopRight))]);
            }

            var a = Fora(l.StartBaseLine);
            var b = Fora(l.EndBaseLine);
            if (anterior is { } ant)
            {
                var fim = Fora(ant.EndBaseLine);
                var salto = Math.Sqrt(Math.Pow(a.X - fim.X, 2) + Math.Pow(a.Y - fim.Y, 2));
                var giro = Math.Abs((Math.Atan2(b.Y - a.Y, b.X - a.X) - Math.Atan2(ant.EndBaseLine.Y - ant.StartBaseLine.Y, ant.EndBaseLine.X - ant.StartBaseLine.X)) * 180 / Math.PI);
                if (salto > 0.8 * Math.Max(l.PointSize, ant.PointSize) || (giro > 2 && giro < 358))
                {
                    grupos.Add([]);
                }
            }

            anterior = l;
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var avanco = Math.Sqrt((dx * dx) + (dy * dy));
            if (avanco <= 0)
            {
                continue;
            }

            // Normal unitaria (para a esquerda do sentido de escrita = "para cima" do texto).
            var (nx, ny) = (-dy / avanco, dx / avanco);
            var fonte = l.PointSize;
            PdfPoint Ponto(PdfPoint origem, double alt) => new(origem.X + (nx * alt * fonte), origem.Y + (ny * alt * fonte));
            if (!string.IsNullOrWhiteSpace(l.Value))
            {
                (double, double)[] quatro = [Norm(Ponto(a, Ascendente)), Norm(Ponto(a, -Descendente)), Norm(Ponto(b, Ascendente)), Norm(Ponto(b, -Descendente))];
                tipografico.AddRange(quatro);
                grupos[^1].AddRange(quatro);
            }

            area += avanco * (Ascendente + Descendente) * fonte;
        }

        var grupos2 = grupos.Where(g => g.Count > 0).ToList();
        var ideal = grupos2.Sum(g => Caixa01.Cobrindo(g).Area) * largura * altura;
        return new EnvolventeDoTrecho(Caixa01.Cobrindo(vidro), Caixa01.Cobrindo(tipografico), area, largura * altura, letras.Count, ideal, grupos2.Count);
    }
}
