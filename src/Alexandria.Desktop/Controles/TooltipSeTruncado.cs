using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// Propriedade anexada para <see cref="TextBlock"/>: o texto completo vira dica (tooltip) SÓ quando a tela o cortou (reticências em linha única
/// ou no fim do limite de linhas). Texto que cabe não ganha dica. A conta mede uma cópia do texto sem limite e compara com o tamanho real:
/// a mesma máquina de layout do WPF, em qualquer DPI.
/// </summary>
public static class TooltipSeTruncado
{
    public static readonly DependencyProperty AtivoProperty = DependencyProperty.RegisterAttached(
        "Ativo", typeof(bool), typeof(TooltipSeTruncado), new PropertyMetadata(false, AoMudarAtivo));

    public static bool GetAtivo(DependencyObject objeto) => (bool)objeto.GetValue(AtivoProperty);

    public static void SetAtivo(DependencyObject objeto, bool valor) => objeto.SetValue(AtivoProperty, valor);

    /// <summary>Verdadeiro se, neste momento, o texto do bloco aparece cortado.</summary>
    public static bool EstaTruncado(TextBlock bloco)
    {
        ArgumentNullException.ThrowIfNull(bloco);
        if (string.IsNullOrEmpty(bloco.Text) || bloco.ActualWidth <= 0 || bloco.ActualHeight <= 0)
        {
            return false;
        }

        var copia = new TextBlock
        {
            Text = bloco.Text,
            FontFamily = bloco.FontFamily,
            FontSize = bloco.FontSize,
            FontStyle = bloco.FontStyle,
            FontWeight = bloco.FontWeight,
            FontStretch = bloco.FontStretch,
            LineHeight = bloco.LineHeight,
            LineStackingStrategy = bloco.LineStackingStrategy,
            TextWrapping = bloco.TextWrapping,
        };
        System.Windows.Media.TextOptions.SetTextFormattingMode(copia, System.Windows.Media.TextOptions.GetTextFormattingMode(bloco));
        if (bloco.TextWrapping == TextWrapping.NoWrap)
        {
            copia.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return copia.DesiredSize.Width > bloco.ActualWidth + 0.5;
        }

        copia.Measure(new Size(bloco.ActualWidth, double.PositiveInfinity));
        return copia.DesiredSize.Height > bloco.ActualHeight + 0.5;
    }

    private static void AoMudarAtivo(DependencyObject objeto, DependencyPropertyChangedEventArgs e)
    {
        if (objeto is not TextBlock bloco)
        {
            return;
        }

        bloco.SizeChanged -= AoMudarOTamanho;
        bloco.Loaded -= AoCarregar;
        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock))?.RemoveValueChanged(bloco, AoMudarOTexto);
        if (e.NewValue is not true)
        {
            return;
        }

        bloco.SizeChanged += AoMudarOTamanho;
        bloco.Loaded += AoCarregar;
        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock))?.AddValueChanged(bloco, AoMudarOTexto);
    }

    private static void AoMudarOTamanho(object sender, SizeChangedEventArgs e) => Atualizar((TextBlock)sender);

    private static void AoCarregar(object? sender, RoutedEventArgs e) => Atualizar((TextBlock)sender!);

    private static void AoMudarOTexto(object? sender, EventArgs e)
    {
        var bloco = (TextBlock)sender!;
        // O tamanho novo so existe depois do layout; o SizeChanged cobre a maioria. Aqui cobre o texto que muda sem mudar o tamanho.
        bloco.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => Atualizar(bloco));
    }

    private static void Atualizar(TextBlock bloco)
    {
        bloco.ToolTip = EstaTruncado(bloco) ? bloco.Text : null;
    }
}
