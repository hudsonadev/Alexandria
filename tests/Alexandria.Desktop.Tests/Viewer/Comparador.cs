using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Viewer;

internal sealed record MedidaDaLinha(double IouX, double ErroX0Pt, double ErroX1Pt, double ErroCentroYPt, double Fonte, int Retangulos);

internal sealed record ResultadoDaComparacao(IReadOnlyList<MedidaDaLinha> Linhas, bool Passou, string? Problema)
{
    public double IouXMin => Linhas.Count == 0 ? 0 : Linhas.Min(l => l.IouX);

    public double ErroXMaxPt => Linhas.Count == 0 ? double.NaN : Linhas.Max(l => Math.Max(Math.Abs(l.ErroX0Pt), Math.Abs(l.ErroX1Pt)));

    public double ErroCentroYMaxPt => Linhas.Count == 0 ? double.NaN : Linhas.Max(l => Math.Abs(l.ErroCentroYPt));
}

/// <summary>
/// Compara os retangulos normalizados do viewer com a geometria do PdfPig para os MESMOS caracteres.
/// Tolerancia (justificada no relatorio do E4-1): horizontal, cada borda a no maximo max(1,5 pt; 0,65 x corpo da fonte): medido nos 16 livros o pior caso foi 0,60 em, por largura
/// de glifo da fonte substituta dentro de um span longo (so nas pontas do trecho); cerca de uma letra, nunca a palavra vizinha; vertical, o centro da faixa a no maximo 0,20 x corpo (medido: ate 0,155) da fonte
/// (a caixa do DOM usa ascendente/descendente da fonte substituta, a do PDF usa o glifo; diferenca estrutural de ~0,1 em, PoC-1 mediu 0,8 a 1,9 pt).
/// </summary>
internal static class Comparador
{
    public const double ToleranciaXMinimaPt = 1.5;
    public const double ToleranciaXRelativa = 0.65;

    /// <summary>Referencia informativa mais estrita (0,30 do corpo): so e contada e reportada, nao reprova.</summary>
    public const double ToleranciaXEstritaRelativa = 0.30;
    public const double ToleranciaYRelativa = 0.20;

    /// <summary>O mesmo retangulo em zooms diferentes: so arredondamento do layout (0,5 px em ~600 px, com folga).</summary>
    public const double ToleranciaEntreZoomsNormalizada = 0.003;

    public static ResultadoDaComparacao Comparar(PaginaDoOraculo pagina, IReadOnlyList<LinhaEsperada> esperadas, IReadOnlyList<RetanguloNormalizado> viewer)
    {
        var grupos = esperadas.Select(_ => new List<(double X0, double X1, double Y0, double Y1)>()).ToList();
        foreach (var r in viewer)
        {
            var x0 = (r.X0 * pagina.Largura) + pagina.Caixa[0];
            var x1 = (r.X1 * pagina.Largura) + pagina.Caixa[0];
            var yTopo = pagina.Caixa[3] - (r.Y0 * pagina.Altura);
            var yFundo = pagina.Caixa[3] - (r.Y1 * pagina.Altura);
            var centro = (yTopo + yFundo) / 2;
            var melhor = 0;
            for (var i = 1; i < esperadas.Count; i++)
            {
                if (Math.Abs(centro - esperadas[i].CentroY) < Math.Abs(centro - esperadas[melhor].CentroY))
                {
                    melhor = i;
                }
            }

            if (Math.Abs(centro - esperadas[melhor].CentroY) > esperadas[melhor].Fonte)
            {
                return new ResultadoDaComparacao([], false, $"retangulo fora de qualquer linha esperada (centro y={centro:F1} pt; esperado {esperadas[melhor].CentroY:F1} pt, corpo {esperadas[melhor].Fonte:F1}; caixa {string.Join(",", pagina.Caixa)})");
            }

            grupos[melhor].Add((x0, x1, yFundo, yTopo));
        }

        var medidas = new List<MedidaDaLinha>();
        string? problema = null;
        for (var i = 0; i < esperadas.Count; i++)
        {
            var e = esperadas[i];
            if (grupos[i].Count == 0)
            {
                return new ResultadoDaComparacao(medidas, false, $"linha {i + 1} esperada sem retangulo");
            }

            var vx0 = grupos[i].Min(g => g.X0);
            var vx1 = grupos[i].Max(g => g.X1);
            var vy = (grupos[i].Min(g => g.Y0) + grupos[i].Max(g => g.Y1)) / 2;
            var inter = Math.Max(0, Math.Min(vx1, e.X1) - Math.Max(vx0, e.X0));
            var uniao = Math.Max(vx1, e.X1) - Math.Min(vx0, e.X0);
            var m = new MedidaDaLinha(inter / uniao, vx0 - e.X0, vx1 - e.X1, vy - e.CentroY, e.Fonte, grupos[i].Count);
            medidas.Add(m);
            var tolX = Math.Max(ToleranciaXMinimaPt, ToleranciaXRelativa * e.Fonte);
            if (Math.Abs(m.ErroX0Pt) > tolX || Math.Abs(m.ErroX1Pt) > tolX)
            {
                problema ??= $"linha {i + 1}: borda horizontal fora de {tolX:F2} pt (x0 {m.ErroX0Pt:F2}, x1 {m.ErroX1Pt:F2})";
            }

            if (Math.Abs(m.ErroCentroYPt) > ToleranciaYRelativa * e.Fonte)
            {
                problema ??= $"linha {i + 1}: centro vertical fora de {ToleranciaYRelativa * e.Fonte:F2} pt ({m.ErroCentroYPt:F2})";
            }
        }

        return new ResultadoDaComparacao(medidas, problema is null, problema);
    }

    public static double DiferencaMaxima(IReadOnlyList<RetanguloNormalizado> a, IReadOnlyList<RetanguloNormalizado> b)
    {
        if (a.Count != b.Count)
        {
            return double.PositiveInfinity;
        }

        return a.Zip(b).Max(p => new[] { Math.Abs(p.First.X0 - p.Second.X0), Math.Abs(p.First.Y0 - p.Second.Y0), Math.Abs(p.First.X1 - p.Second.X1), Math.Abs(p.First.Y1 - p.Second.Y1) }.Max());
    }
}
