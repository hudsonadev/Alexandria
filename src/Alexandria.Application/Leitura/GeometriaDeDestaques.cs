using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Area de retangulos normalizados (espaco da pagina sem rotacao, [0,1] x [0,1]). Serve a UMA regra do E4-2: um trecho ja destacado
/// nao e destacado outra vez. Pura e sem estado; o custo e quadratico no numero de retangulos da PAGINA (no maximo 500 por destaque).
/// </summary>
public static class GeometriaDeDestaques
{
    /// <summary>
    /// Fracao (0 a 1) da area dos <paramref name="novos"/> que ja esta coberta pela uniao dos <paramref name="existentes"/>. Sem area
    /// nova (lista vazia) devolve 0. Retangulos que se sobrepoem entre si contam uma vez so (area da uniao).
    /// </summary>
    public static double FracaoCoberta(IReadOnlyList<RetanguloNormalizado> novos, IReadOnlyList<RetanguloNormalizado> existentes)
    {
        ArgumentNullException.ThrowIfNull(novos);
        ArgumentNullException.ThrowIfNull(existentes);
        var areaNova = AreaDaUniao(novos.Select(r => (r.X0, r.Y0, r.X1, r.Y1)).ToList());
        if (areaNova <= 0 || existentes.Count == 0)
        {
            return 0;
        }

        var cortes = new List<(double X0, double Y0, double X1, double Y1)>();
        foreach (var n in novos)
        {
            foreach (var e in existentes)
            {
                var x0 = Math.Max(n.X0, e.X0);
                var y0 = Math.Max(n.Y0, e.Y0);
                var x1 = Math.Min(n.X1, e.X1);
                var y1 = Math.Min(n.Y1, e.Y1);
                if (x0 < x1 && y0 < y1)
                {
                    cortes.Add((x0, y0, x1, y1));
                }
            }
        }

        return Math.Clamp(AreaDaUniao(cortes) / areaNova, 0, 1);
    }

    /// <summary>Area da uniao: varre as faixas verticais entre as bordas x e, em cada uma, junta os intervalos em y.</summary>
    internal static double AreaDaUniao(List<(double X0, double Y0, double X1, double Y1)> retangulos)
    {
        if (retangulos.Count == 0)
        {
            return 0;
        }

        var xs = retangulos.SelectMany(r => new[] { r.X0, r.X1 }).Distinct().Order().ToArray();
        double total = 0;
        var intervalos = new List<(double Y0, double Y1)>();
        for (var i = 0; i + 1 < xs.Length; i++)
        {
            var esquerda = xs[i];
            var direita = xs[i + 1];
            intervalos.Clear();
            foreach (var r in retangulos)
            {
                if (r.X0 <= esquerda && r.X1 >= direita)
                {
                    intervalos.Add((r.Y0, r.Y1));
                }
            }

            if (intervalos.Count == 0)
            {
                continue;
            }

            intervalos.Sort((a, b) => a.Y0.CompareTo(b.Y0));
            double comprimento = 0;
            var (inicio, fim) = intervalos[0];
            for (var k = 1; k < intervalos.Count; k++)
            {
                if (intervalos[k].Y0 > fim)
                {
                    comprimento += fim - inicio;
                    (inicio, fim) = intervalos[k];
                }
                else if (intervalos[k].Y1 > fim)
                {
                    fim = intervalos[k].Y1;
                }
            }

            comprimento += fim - inicio;
            total += comprimento * (direita - esquerda);
        }

        return total;
    }
}
