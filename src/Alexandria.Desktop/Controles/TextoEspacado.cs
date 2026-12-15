using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// Texto de uma linha com espacamento entre letras (rotulos em CAIXA-ALTA do design: +14 a 16% do corpo). O TextBlock do WPF
/// nao tem espacamento de letras; este desenha letra por letra. So para rotulos curtos (nao quebra linha).
/// </summary>
public sealed class TextoEspacado : FrameworkElement
{
    public static readonly DependencyProperty TextoProperty = DependencyProperty.Register(
        nameof(Texto), typeof(string), typeof(TextoEspacado),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EspacamentoProperty = DependencyProperty.Register(
        nameof(Espacamento), typeof(double), typeof(TextoEspacado),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EmMaiusculasProperty = DependencyProperty.Register(
        nameof(EmMaiusculas), typeof(bool), typeof(TextoEspacado),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontFamilyProperty = System.Windows.Documents.TextElement.FontFamilyProperty.AddOwner(
        typeof(TextoEspacado), new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty FontSizeProperty = System.Windows.Documents.TextElement.FontSizeProperty.AddOwner(
        typeof(TextoEspacado), new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty FontWeightProperty = System.Windows.Documents.TextElement.FontWeightProperty.AddOwner(
        typeof(TextoEspacado), new FrameworkPropertyMetadata(FontWeights.Normal, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty ForegroundProperty = System.Windows.Documents.TextElement.ForegroundProperty.AddOwner(
        typeof(TextoEspacado), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    public string Texto
    {
        get => (string)GetValue(TextoProperty);
        set => SetValue(TextoProperty, value);
    }

    /// <summary>Espacamento em fracao do corpo (0,16 = +16%).</summary>
    public double Espacamento
    {
        get => (double)GetValue(EspacamentoProperty);
        set => SetValue(EspacamentoProperty, value);
    }

    public bool EmMaiusculas
    {
        get => (bool)GetValue(EmMaiusculasProperty);
        set => SetValue(EmMaiusculasProperty, value);
    }

    public FontFamily FontFamily
    {
        get => (FontFamily)GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public FontWeight FontWeight
    {
        get => (FontWeight)GetValue(FontWeightProperty);
        set => SetValue(FontWeightProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    private string Exibido => EmMaiusculas ? Texto.ToUpper(CultureInfo.CurrentCulture) : Texto;

    private Typeface Fonte => new(FontFamily, FontStyles.Normal, FontWeight, FontStretches.Normal);

    private FormattedText Formatar(string trecho) => new(
        trecho, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Fonte, FontSize, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override AutomationPeer OnCreateAutomationPeer() => new TextoEspacadoPeer(this);

    private sealed class TextoEspacadoPeer(TextoEspacado dono) : FrameworkElementAutomationPeer(dono)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(TextoEspacado);

        protected override string GetNameCore() => dono.Texto;

        protected override bool IsControlElementCore() => !string.IsNullOrEmpty(dono.Texto);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var largura = 0.0;
        var altura = Formatar("Ag").Height;
        foreach (var letra in Exibido)
        {
            largura += Formatar(letra.ToString()).WidthIncludingTrailingWhitespace + Espacamento * FontSize;
        }

        return new Size(largura, altura);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var x = 0.0;
        foreach (var letra in Exibido)
        {
            var texto = Formatar(letra.ToString());
            drawingContext.DrawText(texto, new Point(x, 0));
            x += texto.WidthIncludingTrailingWhitespace + Espacamento * FontSize;
        }
    }
}
