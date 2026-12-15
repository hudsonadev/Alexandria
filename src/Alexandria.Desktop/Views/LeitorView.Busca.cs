using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Alexandria.Application.Busca;
using Alexandria.Desktop.Leitor;

namespace Alexandria.Desktop.Views;

/// <summary>
/// Busca no livro, lado da tela (E5-4 parte 2): campo na barra, abas Resultados / Marcas e notas do painel, faixa de aviso acima da regua, dica do campo
/// desabilitado (Popup), regioes vivas e teclado do campo. So apresentacao: o estado, os textos e as regras vem do <see cref="LeitorViewModel"/>.
/// </summary>
public partial class LeitorView
{
    private const double LarguraDaBarraLarga = 1200;
    private const double LarguraDoCampoLargo = 280;
    private const double LarguraDoCampoEstreito = 240;
    private const double SobraDaReserva = 88; // marcador 32 + 12 + painel 32 + 12 de respiro do campo

    public static readonly DependencyProperty BuscaNoPainelProperty = DependencyProperty.Register(
        nameof(BuscaNoPainel), typeof(bool), typeof(LeitorView), new PropertyMetadata(false));

    public static readonly DependencyProperty MostrarResultadosProperty = DependencyProperty.Register(
        nameof(MostrarResultados), typeof(bool), typeof(LeitorView), new PropertyMetadata(false));

    public static readonly DependencyProperty MostrarAvisoDaBuscaProperty = DependencyProperty.Register(
        nameof(MostrarAvisoDaBusca), typeof(bool), typeof(LeitorView), new PropertyMetadata(false));

    public static readonly DependencyProperty BarraLargaProperty = DependencyProperty.Register(
        nameof(BarraLarga), typeof(bool), typeof(LeitorView), new PropertyMetadata(true));

    public static readonly DependencyProperty LarguraDaReservaProperty = DependencyProperty.Register(
        nameof(LarguraDaReserva), typeof(double), typeof(LeitorView), new PropertyMetadata(LarguraDoCampoLargo + SobraDaReserva));

    public static readonly DependencyProperty LarguraDoCampoDeBuscaProperty = DependencyProperty.Register(
        nameof(LarguraDoCampoDeBusca), typeof(double), typeof(LeitorView), new PropertyMetadata(LarguraDoCampoLargo));

    public static readonly DependencyProperty TextoDaContagemNoCampoProperty = DependencyProperty.Register(
        nameof(TextoDaContagemNoCampo), typeof(string), typeof(LeitorView), new PropertyMetadata(string.Empty));

    private Popup? _dicaDoCampo;
    private bool _resultadosNaFrente = true;

    public bool BuscaNoPainel { get => (bool)GetValue(BuscaNoPainelProperty); private set => SetValue(BuscaNoPainelProperty, value); }

    public bool MostrarResultados { get => (bool)GetValue(MostrarResultadosProperty); private set => SetValue(MostrarResultadosProperty, value); }

    public bool MostrarAvisoDaBusca { get => (bool)GetValue(MostrarAvisoDaBuscaProperty); private set => SetValue(MostrarAvisoDaBuscaProperty, value); }

    public bool BarraLarga { get => (bool)GetValue(BarraLargaProperty); private set => SetValue(BarraLargaProperty, value); }

    public double LarguraDaReserva { get => (double)GetValue(LarguraDaReservaProperty); private set => SetValue(LarguraDaReservaProperty, value); }

    public double LarguraDoCampoDeBusca { get => (double)GetValue(LarguraDoCampoDeBuscaProperty); private set => SetValue(LarguraDoCampoDeBuscaProperty, value); }

    public string TextoDaContagemNoCampo { get => (string)GetValue(TextoDaContagemNoCampoProperty); private set => SetValue(TextoDaContagemNoCampoProperty, value); }

    /// <summary>A dica do campo desabilitado esta aberta (testes).</summary>
    internal bool DicaDoCampoAberta => _dicaDoCampo is { IsOpen: true };

    internal Popup? DicaDoCampoDeBusca => _dicaDoCampo;

    internal TextBox CampoDeBuscaDoLeitor => CampoDeBusca;

    internal string TextoDoAnuncioDaBusca => AnuncioDaBuscaBloco.Text;

    internal string TextoDoAnuncioUrgenteDaBusca => AnuncioUrgenteDaBuscaBloco.Text;

    private void ConfigurarABusca()
    {
        // Colar ou digitar acima do limite do construtor de consulta nao adianta: ele corta o texto ali. O campo aceita ate esse limite e a colagem maior e cortada nele
        // (o minimo de surpresa: o que esta no campo e o que a busca usa).
        CampoDeBusca.MaxLength = IConstrutorDeConsultaFts.TamanhoMaximoDoTexto;
        CampoDeBusca.PreviewKeyDown += AoTeclarNoCampoDeBusca;
        CampoDeBusca.GotKeyboardFocus += AoFocarNoCampoDeBusca;
        CampoDeBusca.LostKeyboardFocus += (_, _) => FecharADicaDoCampo();
        CampoDeBusca.PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (_vm is { CampoDeBuscaSomenteLeitura: true })
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Input, AbrirADicaDoCampo);
            }
        };
        ListaDeResultados.PreviewKeyDown += AoTeclarNaListaDeResultados;
        InputBindings.Add(new KeyBinding(PedirBuscaPeloTecladoCommand, Key.F, ModifierKeys.Control));
        AtualizarALarguraDaBusca();
    }

    private ICommand PedirBuscaPeloTecladoCommand => _pedirBuscaPeloTecladoCommand ??= new CommunityToolkit.Mvvm.Input.RelayCommand(() => ComandoDoLeitorPeloTeclado(vm => vm.PedirBuscaCommand));

    private ICommand? _pedirBuscaPeloTecladoCommand;

    private void LigarABusca(LeitorViewModel vm)
    {
        vm.BuscaSolicitada += AoSolicitarABusca;
        vm.ResultadosChegaram += AoChegarResultados;
    }

    private void DesligarABusca(LeitorViewModel vm)
    {
        vm.BuscaSolicitada -= AoSolicitarABusca;
        vm.ResultadosChegaram -= AoChegarResultados;
        FecharADicaDoCampo();
    }

    /// <summary>A largura da barra decide o campo (280 ou 240) e a reserva do lado direito; a contagem escolhe o texto longo ou curto.</summary>
    private void AtualizarALarguraDaBusca()
    {
        var larga = ActualWidth <= 0 || ActualWidth >= LarguraDaBarraLarga;
        BarraLarga = larga;
        LarguraDoCampoDeBusca = larga ? LarguraDoCampoLargo : LarguraDoCampoEstreito;
        LarguraDaReserva = LarguraDoCampoDeBusca + SobraDaReserva;
        AtualizarOEstadoDaBusca();
    }

    /// <summary>Traduz o estado do ViewModel nas propriedades que os estilos leem (aba Resultados, faixa de aviso, contagem).</summary>
    private void AtualizarOEstadoDaBusca()
    {
        TextoDaContagemNoCampo = _vm is null ? string.Empty : BarraLarga ? _vm.TextoDaContagemLonga : _vm.TextoDaContagemCurta;
        var temAbas = _vm is { ResultadosDisponiveis: true };
        BuscaNoPainel = temAbas;
        if (!temAbas)
        {
            _resultadosNaFrente = true;
            if (AbaResultados.IsChecked != true)
            {
                AbaResultados.IsChecked = true;
            }
        }

        MostrarResultados = temAbas && _resultadosNaFrente;
        // A faixa so existe com o painel que traria o mesmo aviso FECHADO (ou sem a aba Resultados a frente).
        MostrarAvisoDaBusca = _vm is { AvisoDaBusca: not null } && Fase == FaseDaTela.Viewer && !(PainelVisivel && MostrarResultados);
    }

    private void AoEscolherAbaDeBusca(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string marca })
        {
            _resultadosNaFrente = marca == "Resultados";
            AtualizarOEstadoDaBusca();
        }
    }

    /// <summary>Chegou resultado: a aba Resultados vai a frente. NUNCA abre a gaveta sozinha (so o botao ou o F9 abrem, direto em Resultados).</summary>
    private void AoChegarResultados(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AoChegarResultados(sender, e));
            return;
        }

        _resultadosNaFrente = true;
        if (AbaResultados.IsChecked != true)
        {
            AbaResultados.IsChecked = true;
        }

        AtualizarOEstadoDaBusca();
    }

    /// <summary>Abrir o painel (botao ou F9) com uma busca ativa leva direto aos Resultados.</summary>
    private void AoAbrirOPainelComBusca()
    {
        if (_vm is { ResultadosDisponiveis: true })
        {
            _resultadosNaFrente = true;
            AbaResultados.IsChecked = true;
            AtualizarOEstadoDaBusca();
        }
    }

    // ---------- campo ----------

    /// <summary>Ctrl+F: foco no campo, com o texto selecionado; sem busca disponivel o campo recebe o foco e a dica abre.</summary>
    private void AoSolicitarABusca(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AoSolicitarABusca(sender, e));
            return;
        }

        if (!IsVisible || Fase != FaseDaTela.Viewer || !CampoDeBusca.IsVisible)
        {
            return;
        }

        if (!CampoDeBusca.IsKeyboardFocused)
        {
            CampoDeBusca.Focus();
            Keyboard.Focus(CampoDeBusca);
        }
        else if (_vm is { CampoDeBuscaSomenteLeitura: true })
        {
            AbrirADicaDoCampo();
        }

        CampoDeBusca.SelectAll();
    }

    private void AoFocarNoCampoDeBusca(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_vm is { CampoDeBuscaSomenteLeitura: true })
        {
            AbrirADicaDoCampo();
        }
    }

    private void AoTeclarNoCampoDeBusca(object sender, KeyEventArgs e)
    {
        if (TratarATeclaDoCampoDeBusca(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

    /// <summary>As teclas do campo (Enter, Shift+Enter, setas, Esc, Tab). Separado do evento para os testes passarem o modificador (o estado real do teclado nao se simula).</summary>
    internal bool TratarATeclaDoCampoDeBusca(Key tecla, ModifierKeys modificadores)
    {
        if (_vm is null)
        {
            return false;
        }

        var shift = (modificadores & ModifierKeys.Shift) != 0;
        switch (tecla)
        {
            case Key.Escape:
                if (DicaDoCampoAberta)
                {
                    FecharADicaDoCampo();
                    return true;
                }

                // Primeiro Esc: limpa a busca. Sem busca: o foco volta a pagina (o Esc seguinte volta a Estante).
                _vm.LimparBusca();
                DevolverOFocoAoViewer();
                return true;
            case Key.Enter or Key.Return:
                if (_vm.CampoDeBuscaSomenteLeitura)
                {
                    AbrirADicaDoCampo();
                }
                else if (shift && _vm.SetasVisiveis)
                {
                    _ = ExecutarAsync(() => _vm.OcorrenciaAnteriorAsync());
                }
                else
                {
                    _ = ExecutarAsync(() => _vm.ConfirmarBuscaAsync());
                }

                return true;
            case Key.Down when _vm.SetasVisiveis:
                _ = ExecutarAsync(() => _vm.ProximaOcorrenciaAsync());
                return true;
            case Key.Up when _vm.SetasVisiveis:
                _ = ExecutarAsync(() => _vm.OcorrenciaAnteriorAsync());
                return true;
            case Key.Tab:
                FecharADicaDoCampo();
                return false;
            default:
                return false;
        }
    }

    // ---------- lista de resultados ----------

    private void AoTeclarNaListaDeResultados(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Home or Key.End:
                e.Handled = true;
                FocarNoResultado(e.Key == Key.Home ? 0 : int.MaxValue);
                break;
            case Key.Escape when _vm is not null:
                e.Handled = true;
                CampoDeBusca.Focus();
                break;
        }
    }

    private void FocarNoResultado(int indice)
    {
        var quantos = ListaDeResultados.Items.Count;
        if (quantos == 0)
        {
            return;
        }

        indice = Math.Clamp(indice, 0, quantos - 1);
        ListaDeResultados.UpdateLayout();
        if (ListaDeResultados.ItemContainerGenerator.ContainerFromIndex(indice) is FrameworkElement contenedor)
        {
            contenedor.BringIntoView();
            if (EncontrarBotao(contenedor) is { } botao)
            {
                botao.Focus();
            }
        }
    }

    private static Button? EncontrarBotao(DependencyObject raiz)
    {
        if (raiz is Button b)
        {
            return b;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            if (EncontrarBotao(VisualTreeHelper.GetChild(raiz, i)) is { } achado)
            {
                return achado;
            }
        }

        return null;
    }

    // ---------- dica do campo desabilitado (Popup) ----------

    private void AbrirADicaDoCampo()
    {
        if (_vm is not { CampoDeBuscaSomenteLeitura: true } vm || !CampoDeBuscaBorda.IsVisible)
        {
            return;
        }

        _dicaDoCampo ??= CriarADicaDoCampo();
        _dicaDoCampo.Child = MontarADica(vm);
        _dicaDoCampo.HorizontalOffset = CampoDeBuscaBorda.ActualWidth - 320;
        _dicaDoCampo.IsOpen = true;
    }

    private void FecharADicaDoCampo()
    {
        if (_dicaDoCampo is { IsOpen: true })
        {
            _dicaDoCampo.IsOpen = false;
        }
    }

    private Popup CriarADicaDoCampo() => new()
    {
        PlacementTarget = CampoDeBuscaBorda,
        Placement = PlacementMode.Bottom,
        VerticalOffset = 4,
        StaysOpen = false, // clicar fora fecha (Esc e Tab fecham pelo campo)
        AllowsTransparency = true,
        PopupAnimation = PopupAnimation.None,
        Focusable = false,
    };

    /// <summary>Design .dica: pedra, linha, sombra-1, 12 px, 320 de largura, alinhada a borda direita do campo.</summary>
    private UIElement MontarADica(LeitorViewModel vm)
    {
        var pilha = new StackPanel { Width = 320 };
        foreach (var p in vm.DicaDoCampoDesabilitado)
        {
            pilha.Children.Add(new TextBlock
            {
                Text = p.Destaque,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("Marmore"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, pilha.Children.Count == 0 ? 0 : 8, 0, 0),
            });
            if (p.Apoio.Length > 0)
            {
                pilha.Children.Add(new TextBlock
                {
                    Text = p.Apoio,
                    FontSize = 12,
                    Foreground = (Brush)FindResource("Tinta2"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0),
                });
            }
        }

        var borda = new Border
        {
            Background = (Brush)FindResource("Pedra"),
            BorderBrush = (Brush)FindResource("Linha"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 12, 12),
            Child = pilha,
            Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Direction = 270, Opacity = 0.4, Color = Colors.Black },
        };
        AutomationProperties.SetName(borda, vm.AjudaDoCampoDeBusca);
        return borda;
    }

    // ---------- regioes vivas ----------

    private void AnunciarABusca(bool urgente)
    {
        var bloco = urgente ? AnuncioUrgenteDaBuscaBloco : AnuncioDaBuscaBloco;
        bloco.Text = (urgente ? _vm?.AnuncioUrgenteDaBusca : _vm?.AnuncioDaBusca) ?? string.Empty;
        AutomationProperties.SetName(bloco, bloco.Text);
        if (UIElementAutomationPeer.CreatePeerForElement(bloco) is { } par)
        {
            par.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
