namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Passos do zoom por teclado e roda (Ctrl++, Ctrl+-, Ctrl+roda; FLUXO 6): 50% a 400%. Dentro da faixa de <c>ModoZoom</c> (0,5 a 4,0),
/// por isso todo passo e aceito pelo protocolo. Funcoes puras: o ViewModel decide o resto.
/// </summary>
public static class PassosDeZoom
{
    /// <summary>
    /// Diferenca abaixo da qual duas escalas contam como a mesma (o viewer arredonda a escala efetiva em 4 casas; 0,5 ponto percentual
    /// evita um passo "morto" entre, por exemplo, 1,2499 e 1,25).
    /// </summary>
    public const double Tolerancia = 0.005;

    public static IReadOnlyList<double> Valores { get; } = [0.5, 0.67, 0.75, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0, 4.0];

    public static double Minimo => Valores[0];

    public static double Maximo => Valores[^1];

    /// <summary>O menor passo acima de <paramref name="atual"/>; <c>null</c> se ja esta no maximo (ou o valor nao e um numero).</summary>
    public static double? Proximo(double atual)
    {
        if (!double.IsFinite(atual))
        {
            return null;
        }

        foreach (var passo in Valores)
        {
            if (passo > atual + Tolerancia)
            {
                return passo;
            }
        }

        return null;
    }

    /// <summary>O maior passo abaixo de <paramref name="atual"/>; <c>null</c> se ja esta no minimo (ou o valor nao e um numero).</summary>
    public static double? Anterior(double atual)
    {
        if (!double.IsFinite(atual))
        {
            return null;
        }

        for (var i = Valores.Count - 1; i >= 0; i--)
        {
            if (Valores[i] < atual - Tolerancia)
            {
                return Valores[i];
            }
        }

        return null;
    }
}
