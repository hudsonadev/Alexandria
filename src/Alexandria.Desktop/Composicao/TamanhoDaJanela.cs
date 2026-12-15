namespace Alexandria.Desktop.Composicao;

/// <summary>Tamanho inicial da janela principal, em unidades independentes de dispositivo do WPF.</summary>
public sealed record TamanhoDaJanela(double Largura, double Altura)
{
    public const double LarguraPadrao = 1280;
    public const double AlturaPadrao = 800;

    /// <summary>
    /// Usa o tamanho da configuracao quando houver, senao o padrao, e nunca passa da area de trabalho do monitor
    /// (uma config copiada de um monitor maior nao pode abrir a janela fora da tela).
    /// </summary>
    public static TamanhoDaJanela Calcular(int? largura, int? altura, double areaLargura, double areaAltura) =>
        new(
            Math.Min(largura ?? LarguraPadrao, areaLargura),
            Math.Min(altura ?? AlturaPadrao, areaAltura));
}
