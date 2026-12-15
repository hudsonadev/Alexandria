using System.Diagnostics.CodeAnalysis;

namespace Alexandria.Domain;

/// <summary>
/// Retangulo em [0,1], origem no canto superior esquerdo da caixa visivel da pagina (CropBox interseccao MediaBox),
/// sem rotacao (ARCHITECTURE 3.4). Aceita tolerancia de arredondamento de 0,01 alem das bordas (ARCHITECTURE 2.3).
/// </summary>
public readonly record struct RetanguloNormalizado
{
    public const double Tolerancia = 0.01;

    public double X0 { get; }
    public double Y0 { get; }
    public double X1 { get; }
    public double Y1 { get; }

    public RetanguloNormalizado(double x0, double y0, double x1, double y1)
    {
        ValidarFaixa(x0, nameof(x0));
        ValidarFaixa(y0, nameof(y0));
        ValidarFaixa(x1, nameof(x1));
        ValidarFaixa(y1, nameof(y1));
        if (x0 >= x1)
            throw new ArgumentException("Esperado x0 < x1.", nameof(x0));
        if (y0 >= y1)
            throw new ArgumentException("Esperado y0 < y1.", nameof(y0));

        X0 = x0;
        Y0 = y0;
        X1 = x1;
        Y1 = y1;
    }

    /// <summary>Para validar dados nao confiaveis (vindos do viewer) sem excecao.</summary>
    public static bool TentarCriar(double x0, double y0, double x1, double y1, out RetanguloNormalizado retangulo)
    {
        if (EstaNaFaixa(x0) && EstaNaFaixa(y0) && EstaNaFaixa(x1) && EstaNaFaixa(y1) && x0 < x1 && y0 < y1)
        {
            retangulo = new RetanguloNormalizado(x0, y0, x1, y1);
            return true;
        }
        retangulo = default;
        return false;
    }

    private static bool EstaNaFaixa(double v) =>
        double.IsFinite(v) && v >= -Tolerancia && v <= 1 + Tolerancia;

    private static void ValidarFaixa(double v, string nome)
    {
        if (!EstaNaFaixa(v))
            throw new ArgumentOutOfRangeException(nome, v, "Esperado valor finito em [-0,01; 1,01].");
    }
}
