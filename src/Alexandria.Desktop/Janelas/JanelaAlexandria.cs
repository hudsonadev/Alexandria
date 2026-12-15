using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Alexandria.Desktop.Janelas;

/// <summary>
/// Margens que a janela maximizada precisa quando a moldura e propria (WindowChrome): o Windows estende a janela maximizada para fora
/// do monitor por (SM_CXSIZEFRAME + SM_CXPADDEDBORDER) px de cada lado, e a margem do conteudo tem de ser exatamente isso para o
/// Fechar ficar inteiro dentro da tela. Medido no app real (Win10 22H2): 8 px a 100% e 9 px a 125% (4 + 5). A conta antiga do spike E3-S1,
/// 2 x WindowResizeBorderThickness, so usa SM_CXSIZEFRAME (4 px): dava 8 px a 125% (1 px fora) e daria 8 px a 150% (2 px fora).
/// </summary>
public static class MargensDaJanela
{
    private const int SmCxSizeFrame = 32;
    private const int SmCySizeFrame = 33;
    private const int SmCxPaddedBorder = 92;

    /// <summary>Margem para a escala do sistema (a janela ainda nao tem DPI proprio, por exemplo antes do primeiro Show).</summary>
    public static Thickness Maximizada => ParaEscala(GetDpiForSystem() / 96.0);

    /// <summary>Margem em DIP para uma escala (1,25 = 125%), lida das metricas do Windows para esse DPI.</summary>
    public static Thickness ParaEscala(double escala)
    {
        escala = escala <= 0 ? 1 : escala;
        var dpi = (uint)Math.Round(96 * escala);
        var x = DaMetrica(SmCxSizeFrame, SmCxPaddedBorder, dpi, escala);
        var y = DaMetrica(SmCySizeFrame, SmCxPaddedBorder, dpi, escala);
        return Calcular(x, y);
    }

    /// <summary>Margem em DIP a partir das metricas do sistema em pixels (borda de redimensionar + borda de enchimento) e da escala.</summary>
    public static Thickness Calcular(double bordaXEmPx, double bordaYEmPx, double enchimentoEmPx, double escala)
    {
        var x = (bordaXEmPx + enchimentoEmPx) / escala;
        var y = (bordaYEmPx + enchimentoEmPx) / escala;
        return new Thickness(x, y, x, y);
    }

    /// <summary>Conta antiga (2 x a borda de redimensionar): mantida so como referencia dos testes do spike.</summary>
    public static Thickness Calcular(Thickness bordaDeRedimensionar) =>
        new(2 * bordaDeRedimensionar.Left, 2 * bordaDeRedimensionar.Top, 2 * bordaDeRedimensionar.Right, 2 * bordaDeRedimensionar.Bottom);

    private static Thickness Calcular(double x, double y) => new(x, y, x, y);

    private static double DaMetrica(int moldura, int enchimento, uint dpi, double escala)
    {
        try
        {
            return (GetSystemMetricsForDpi(moldura, dpi) + GetSystemMetricsForDpi(enchimento, dpi)) / escala;
        }
        catch (EntryPointNotFoundException)
        {
            return 2 * (moldura == SmCxSizeFrame ? SystemParameters.WindowResizeBorderThickness.Left : SystemParameters.WindowResizeBorderThickness.Top);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int indice, uint dpi);
}

/// <summary>
/// Janela com barra de titulo propria (PARTIDA.md secao 4 e 10): faixa de 32 px, botoes de 46 x 32, estados, margem de maximizada.
/// O visual vem do estilo <c>EstiloDeJanela</c> (Tema/Janela.xaml); esta classe so liga os comandos do sistema e expoe
/// as variantes. Variante principal: fundo noite, tres botoes. Variante pequena (<see cref="Pequena"/>): so Fechar.
/// </summary>
public class JanelaAlexandria : Window
{
    public const double AlturaDaFaixa = 32;
    public const double LarguraDoBotao = 46;

    /// <summary>
    /// Afastamento do WebView2 em relacao as bordas da janela (spike E3-S1): o WebView2 e uma janela filha e, encostado na
    /// borda, rouba o redimensionamento. Quem hospedar um WebView2 usa isto em <see cref="AfastamentoDoConteudo"/>.
    /// </summary>
    public const double AfastamentoDoWebView2 = 6;

    public static readonly DependencyProperty PequenaProperty = DependencyProperty.Register(
        nameof(Pequena), typeof(bool), typeof(JanelaAlexandria), new PropertyMetadata(false));

    public static readonly DependencyProperty MostrarMarcaProperty = DependencyProperty.Register(
        nameof(MostrarMarca), typeof(bool), typeof(JanelaAlexandria), new PropertyMetadata(false));

    public static readonly DependencyProperty VeuAtivoProperty = DependencyProperty.Register(
        nameof(VeuAtivo), typeof(bool), typeof(JanelaAlexandria), new PropertyMetadata(false));

    public static readonly DependencyProperty AfastamentoDoConteudoProperty = DependencyProperty.Register(
        nameof(AfastamentoDoConteudo), typeof(Thickness), typeof(JanelaAlexandria), new PropertyMetadata(new Thickness(0)));

    public static readonly DependencyProperty MargemDeMaximizadaProperty = DependencyProperty.Register(
        nameof(MargemDeMaximizada), typeof(Thickness), typeof(JanelaAlexandria), new PropertyMetadata(MargensDaJanela.Maximizada));

    public JanelaAlexandria()
    {
        CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => SystemCommands.CloseWindow(this)));
        CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand, (_, _) => SystemCommands.MinimizeWindow(this)));
        CommandBindings.Add(new CommandBinding(SystemCommands.MaximizeWindowCommand, (_, _) => SystemCommands.MaximizeWindow(this)));
        CommandBindings.Add(new CommandBinding(SystemCommands.RestoreWindowCommand, (_, _) => SystemCommands.RestoreWindow(this)));
    }

    /// <summary>Margem do conteudo quando maximizada (para o DPI atual da janela; ver <see cref="MargensDaJanela"/>).</summary>
    public Thickness MargemDeMaximizada
    {
        get => (Thickness)GetValue(MargemDeMaximizadaProperty);
        private set => SetValue(MargemDeMaximizadaProperty, value);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        MargemDeMaximizada = MargensDaJanela.ParaEscala(VisualTreeHelper.GetDpi(this).DpiScaleX);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        MargemDeMaximizada = MargensDaJanela.ParaEscala(newDpi.DpiScaleX);
    }

    /// <summary>Variante pequena: fundo pedra e so o botao Fechar (janelas de partida e de falha).</summary>
    public bool Pequena
    {
        get => (bool)GetValue(PequenaProperty);
        set => SetValue(PequenaProperty, value);
    }

    /// <summary>Farol de 16 (marca do app, MARCA.md) e "ALEXANDRIA" na faixa (janelas de partida; a janela principal ja tem a marca na barra).</summary>
    public bool MostrarMarca
    {
        get => (bool)GetValue(MostrarMarcaProperty);
        set => SetValue(MostrarMarcaProperty, value);
    }

    /// <summary>Veu rgba(5,9,15,.6) sobre a area abaixo da faixa (atras de um dialogo modal de falha geral).</summary>
    public bool VeuAtivo
    {
        get => (bool)GetValue(VeuAtivoProperty);
        set => SetValue(VeuAtivoProperty, value);
    }

    /// <summary>Margem em volta do conteudo (0 por padrao; <see cref="AfastamentoDoWebView2"/> para quem hospeda um WebView2).</summary>
    public Thickness AfastamentoDoConteudo
    {
        get => (Thickness)GetValue(AfastamentoDoConteudoProperty);
        set => SetValue(AfastamentoDoConteudoProperty, value);
    }
}
