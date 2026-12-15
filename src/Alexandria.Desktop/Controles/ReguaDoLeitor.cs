using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Alexandria.Desktop.Leitor.Regua;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// A régua horizontal do Leitor (E3-3; design <c>.regua</c>): faixa de 28 px com o trilho de 2 px (24 px de folga de cada lado), a parte
/// lida, as marcas dos marcadores e o indicador de posição. É WPF puro (fora do WebView2): por isso a dica aparece num <see cref="Popup"/>
/// (ARCHITECTURE 3.5), a única forma de ficar sobre o hwnd. Só desenha o <see cref="ModeloDaRegua"/>; não conhece o ViewModel: a tela liga
/// <see cref="PosicaoEscolhida"/> (clique no trilho) e <see cref="MarcaEscolhida"/> (clique, Enter ou Espaço numa marca).
/// <para>
/// Teclado: Tab entra uma vez só na régua (cai na marca que estava ativa ou na primeira), setas andam entre as marcas, Home/End vão à
/// primeira/última, Enter e Espaço vão à página. Sem marcas, nada nela recebe o Tab (a posição se muda por Ctrl+G e pela rolagem).
/// Nomes de automação: a régua "Posição: página 112 de 340"; cada marca "p. 103, Marcador".
/// </para>
/// </summary>
public sealed class ReguaDoLeitor : Panel
{
    /// <summary>Pinceis da paleta (Tema/Cores.xaml); a regua nao depende de dicionario de recursos para existir (testes, popup).</summary>
    private static class Pincel
    {
        public static readonly Brush Linha = Congelar("#26324D");
        public static readonly Brush Tinta3 = Congelar("#9A9484");
        public static readonly Brush Tinta2 = Congelar("#B7AE9C");
        public static readonly Brush Marmore = Congelar("#EDE6D6");
        public static readonly Brush Noite = Congelar("#0E1726");
        public static readonly Brush Pedra = Congelar("#16213A");
        public static readonly Brush Ouro = Congelar("#D9A441");

        private static Brush Congelar(string cor)
        {
            var pincel = new SolidColorBrush((Color)ColorConverter.ConvertFromString(cor));
            pincel.Freeze();
            return pincel;
        }
    }

    internal static Brush Ouro => Pincel.Ouro;

    /// <summary>Altura da faixa (design: 28).</summary>
    public const double AlturaDaFaixa = 28;

    /// <summary>Folga do trilho nas duas pontas (design: 24).</summary>
    public const double FolgaDoTrilho = 24;

    private const double LarguraDaAreaDaMarca = 15;
    /// <summary>Vão entre a base da dica e a borda de cima da faixa (design: <c>.dica{bottom:22px}</c> sobre a faixa de 28 = 6).</summary>
    internal const double AfastamentoDaDica = 6;
    private const double MargemDaSombra = 24;

    public static readonly DependencyProperty ModeloProperty = DependencyProperty.Register(
        nameof(Modelo), typeof(ModeloDaRegua), typeof(ReguaDoLeitor),
        new FrameworkPropertyMetadata(ModeloDaRegua.Vazia, (d, _) => ((ReguaDoLeitor)d).AoMudarOModelo()));

    private readonly Rectangle _trilho = new() { Height = 2, Fill = Pincel.Linha, IsHitTestVisible = false };
    private readonly Rectangle _lido = new() { Height = 2, Fill = Pincel.Tinta3, IsHitTestVisible = false };
    private readonly Rectangle _filete = new() { Height = 1, Fill = Pincel.Linha, IsHitTestVisible = false };
    private readonly Border _posicao = new()
    {
        Width = 14,
        Height = 14,
        BorderThickness = new Thickness(2),
        BorderBrush = Pincel.Marmore,
        Background = Pincel.Noite,
        IsHitTestVisible = false,
    };

    private readonly List<MarcaDaReguaBotao> _marcas = [];
    private readonly Popup _dica;
    private readonly Border _caixaDaDica;
    private readonly TextBlock _textoDaDica;
    private readonly Run _partePrincipal = new();
    private readonly Run _parteDeApoio = new();

    public ReguaDoLeitor()
    {
        Background = Pincel.Noite;
        Focusable = false;
        Cursor = Cursors.Hand;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.None);

        _partePrincipal.Foreground = Pincel.Marmore;
        _parteDeApoio.Foreground = Pincel.Tinta3;
        _textoDaDica = new TextBlock { FontSize = 12, FontFamily = new FontFamily("Segoe UI"), TextWrapping = TextWrapping.NoWrap };
        _textoDaDica.Inlines.Add(_partePrincipal);
        _textoDaDica.Inlines.Add(_parteDeApoio);
        _caixaDaDica = new Border
        {
            Background = Pincel.Pedra,
            BorderBrush = Pincel.Linha,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 6, 10, 6),
            Child = _textoDaDica,
        };
        var sombra = new Border
        {
            Background = Pincel.Pedra,
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 8, Direction = 270, Opacity = 0.6, Color = Color.FromRgb(3, 6, 12) },
            IsHitTestVisible = false,
        };
        sombra.SetBinding(WidthProperty, new System.Windows.Data.Binding(nameof(ActualWidth)) { Source = _caixaDaDica });
        sombra.SetBinding(HeightProperty, new System.Windows.Data.Binding(nameof(ActualHeight)) { Source = _caixaDaDica });
        sombra.HorizontalAlignment = HorizontalAlignment.Left;
        sombra.VerticalAlignment = VerticalAlignment.Top;
        var miolo = new Grid();
        miolo.Children.Add(sombra);
        miolo.Children.Add(_caixaDaDica);
        // Padding, nao Margin: o Margin da raiz de um Popup e ignorado, e a sombra precisa de folga transparente em volta.
        // Embaixo so AfastamentoDaDica (6): a janela do popup termina NA borda de cima da faixa e nunca cobre as marcas (se cobrisse, o mouse
        // iria para o popup, a marca perderia o MouseOver e a dica piscaria).
        var conteudo = new Border { Padding = new Thickness(MargemDaSombra, MargemDaSombra, MargemDaSombra, AfastamentoDaDica), IsHitTestVisible = false, Child = miolo };
        _dica = new Popup
        {
            AllowsTransparency = true,
            StaysOpen = true,
            Focusable = false,
            Placement = PlacementMode.Top,
            Child = conteudo,
        };

        Children.Add(_filete);
        Children.Add(_trilho);
        Children.Add(_lido);
        Children.Add(_posicao);
        Children.Add(_dica);
        AutomationProperties.SetName(this, ModeloDaRegua.Vazia.NomeParaLeitorDeTela);
        Unloaded += (_, _) => _dica.IsOpen = false;
    }

    /// <summary>O que desenhar (posição, total e marcas).</summary>
    public ModeloDaRegua Modelo
    {
        get => (ModeloDaRegua)GetValue(ModeloProperty);
        set => SetValue(ModeloProperty, value);
    }

    /// <summary>Clique no trilho: a coordenada normalizada [0,1] da régua (0 = primeira página, 1 = última).</summary>
    public event EventHandler<double>? PosicaoEscolhida;

    /// <summary>Clique, Enter ou Espaço numa marca.</summary>
    public event EventHandler<MarcaDaRegua>? MarcaEscolhida;

    /// <summary>As marcas desenhadas, da primeira página à última (para os testes de interface).</summary>
    internal IReadOnlyList<MarcaDaReguaBotao> Marcas => _marcas;

    /// <summary>A dica está aberta agora.</summary>
    internal bool DicaAberta => _dica.IsOpen;

    /// <summary>O popup da dica (para os testes de interface medirem o vão até a faixa).</summary>
    internal Popup PopupDaDica => _dica;

    internal string TextoDaDica => _partePrincipal.Text + _parteDeApoio.Text;

    /// <summary>Trilho útil (largura entre as folgas) para a largura dada.</summary>
    internal static double LarguraDoTrilho(double largura) => Math.Max(0, largura - 2 * FolgaDoTrilho);

    /// <summary>Centro X da posição normalizada [0,1] dentro da régua.</summary>
    internal double CentroEm(double posicao) => FolgaDoTrilho + LarguraDoTrilho(ActualWidth) * posicao;

    protected override AutomationPeer OnCreateAutomationPeer() => new ReguaPeer(this);

    protected override Size MeasureOverride(Size disponivel)
    {
        foreach (UIElement filho in InternalChildren)
        {
            filho.Measure(new Size(double.PositiveInfinity, AlturaDaFaixa));
        }

        return new Size(double.IsInfinity(disponivel.Width) ? 0 : disponivel.Width, AlturaDaFaixa);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var largura = final.Width;
        var trilho = LarguraDoTrilho(largura);
        var modelo = Modelo;
        var vazia = modelo.TotalPaginas == 0;

        _filete.Arrange(new Rect(0, 0, largura, 1));
        _trilho.Arrange(new Rect(FolgaDoTrilho, 14, trilho, 2));
        _trilho.Visibility = vazia ? Visibility.Hidden : Visibility.Visible;
        _lido.Visibility = vazia ? Visibility.Hidden : Visibility.Visible;
        _posicao.Visibility = vazia ? Visibility.Hidden : Visibility.Visible;
        _lido.Arrange(new Rect(FolgaDoTrilho, 14, Math.Round(trilho * modelo.PosicaoAtual), 2));
        _posicao.Arrange(new Rect(FolgaDoTrilho + trilho * modelo.PosicaoAtual - 7, 8, 14, 14));
        foreach (var botao in _marcas)
        {
            botao.Arrange(new Rect(FolgaDoTrilho + trilho * botao.Marca.Posicao - LarguraDaAreaDaMarca / 2, 0, LarguraDaAreaDaMarca, AlturaDaFaixa));
        }

        _dica.Arrange(new Rect(0, 0, 0, 0));
        return final;
    }

    /// <summary>Tiques da busca (E5-4): 1x5 tinta2 pendurados sob o trilho, um por pagina com ocorrencia. Sem foco, clique nem dica.</summary>
    protected override void OnRender(DrawingContext desenho)
    {
        base.OnRender(desenho);
        var modelo = Modelo;
        if (modelo.TotalPaginas == 0 || modelo.TiquesDaBusca.Count == 0)
        {
            return;
        }

        var trilho = LarguraDoTrilho(ActualWidth);
        foreach (var posicao in modelo.TiquesDaBusca)
        {
            var x = Math.Round(FolgaDoTrilho + trilho * posicao);
            desenho.DrawRectangle(Pincel.Tinta2, null, new Rect(x, 16, 1, 5));
        }
    }

    private void AoMudarOModelo()
    {
        InvalidateVisual();
        var modelo = Modelo;
        AutomationProperties.SetName(this, modelo.NomeParaLeitorDeTela);
        _posicao.Background = modelo.PaginaAtualMarcada ? Pincel.Ouro : Pincel.Noite; // marcada: quadrado cheio de ouro (borda marmore 2)

        // As marcas so mudam quando a lista muda; so a posicao atual muda a cada pagina lida (caso comum: nao recria nada).
        var mesmas = _marcas.Count == modelo.Marcas.Count;
        for (var i = 0; mesmas && i < _marcas.Count; i++)
        {
            mesmas = _marcas[i].Marca == modelo.Marcas[i];
        }

        if (!mesmas)
        {
            var focada = _marcas.FirstOrDefault(m => m.IsKeyboardFocused)?.Marca;
            foreach (var antiga in _marcas)
            {
                Children.Remove(antiga);
            }

            _marcas.Clear();
            foreach (var marca in modelo.Marcas)
            {
                var botao = new MarcaDaReguaBotao(marca);
                botao.Click += (_, _) => MarcaEscolhida?.Invoke(this, botao.Marca);
                botao.MouseEnter += (_, _) => AtualizarADica();
                botao.MouseLeave += (_, _) => AtualizarADica();
                botao.GotKeyboardFocus += (_, _) => AtualizarADica();
                botao.LostKeyboardFocus += (_, _) => AtualizarADica();
                _marcas.Add(botao);
                Children.Insert(Children.IndexOf(_posicao), botao); // o indicador fica por cima das marcas
            }

            if (focada is not null && _marcas.FirstOrDefault(m => m.Marca == focada) is { } mesma)
            {
                mesma.Focus();
            }

            AtualizarADica();
        }

        InvalidateArrange();
    }

    private void AtualizarADica()
    {
        var alvo = _marcas.FirstOrDefault(m => m.IsMouseOver) ?? _marcas.FirstOrDefault(m => m.IsKeyboardFocused);
        if (alvo is null || !IsVisible)
        {
            _dica.IsOpen = false;
            return;
        }

        var dica = alvo.Marca.Dica;
        const string apoio = " · clique para ir";
        _partePrincipal.Text = dica.EndsWith(apoio, StringComparison.Ordinal) ? dica[..^apoio.Length] : dica;
        _parteDeApoio.Text = dica.EndsWith(apoio, StringComparison.Ordinal) ? apoio : string.Empty;
        _dica.PlacementTarget = alvo;
        _caixaDaDica.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var largura = _caixaDaDica.DesiredSize.Width;
        // O popup tem a folga da sombra em volta: o corpo da dica fica centrado na marca e a AfastamentoDaDica acima da faixa.
        _dica.HorizontalOffset = (LarguraDaAreaDaMarca - largura) / 2 - MargemDaSombra;
        _dica.VerticalOffset = 0;
        _dica.IsOpen = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.Handled || Modelo.TotalPaginas == 0)
        {
            return;
        }

        EscolherPelaCoordenada(e.GetPosition(this).X);
        e.Handled = true;
    }

    /// <summary>Clique no trilho na coordenada X (em DIPs, a partir da borda esquerda da regua).</summary>
    internal void EscolherPelaCoordenada(double x)
    {
        var trilho = LarguraDoTrilho(ActualWidth);
        PosicaoEscolhida?.Invoke(this, trilho <= 0 ? 0 : (x - FolgaDoTrilho) / trilho);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || _marcas.Count == 0 || Keyboard.FocusedElement is not MarcaDaReguaBotao atual)
        {
            return;
        }

        var indice = _marcas.IndexOf(atual);
        var destino = e.Key switch
        {
            Key.Left or Key.Up => Math.Max(0, indice - 1),
            Key.Right or Key.Down => Math.Min(_marcas.Count - 1, indice + 1),
            Key.Home => 0,
            Key.End => _marcas.Count - 1,
            _ => -1,
        };
        if (destino >= 0)
        {
            _marcas[destino].Focus();
            e.Handled = true;
        }
    }

    private sealed class ReguaPeer(ReguaDoLeitor regua) : FrameworkElementAutomationPeer(regua)
    {
        protected override string GetClassNameCore() => nameof(ReguaDoLeitor);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override bool IsControlElementCore() => true;
    }
}

/// <summary>Uma marca focável da régua: área de clique de 15 x 28 com o traço de 3 x 12 no centro (design <c>.mk</c>).</summary>
internal sealed class MarcaDaReguaBotao : Button
{
    private static readonly ControlTemplate Modelo = CriarModelo();
    private static readonly Style EstiloDoFoco = CriarEstiloDoFoco();

    public MarcaDaReguaBotao(MarcaDaRegua marca)
    {
        Marca = marca;
        Focusable = true;
        Cursor = Cursors.Hand;
        FocusVisualStyle = EstiloDoFoco;
        Template = Modelo;
        AutomationProperties.SetName(this, marca.NomeParaLeitorDeTela);
        AutomationProperties.SetHelpText(this, "Enter vai para a página");
    }

    public MarcaDaRegua Marca { get; }

    // Area de clique transparente de 15 x 28; o traco de 3 x 12 (ouro) fica a 9 px do topo, como o .mk do design (top:-5 sobre o trilho em 14).
    private static ControlTemplate CriarModelo()
    {
        var area = new FrameworkElementFactory(typeof(Grid));
        area.SetValue(BackgroundProperty, Brushes.Transparent);
        var traco = new FrameworkElementFactory(typeof(Rectangle));
        traco.SetValue(WidthProperty, 3.0);
        traco.SetValue(HeightProperty, 12.0);
        traco.SetValue(Shape.FillProperty, ReguaDoLeitor.Ouro);
        traco.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        traco.SetValue(VerticalAlignmentProperty, VerticalAlignment.Top);
        traco.SetValue(MarginProperty, new Thickness(0, 9, 0, 0));
        traco.SetValue(IsHitTestVisibleProperty, false);
        area.AppendChild(traco);
        var modelo = new ControlTemplate(typeof(Button)) { VisualTree = area };
        modelo.Seal();
        return modelo;
    }

    // Foco de teclado = contorno ouro de 2 px com afastamento (receitas.md); ao redor do traco, dentro da faixa.
    private static Style CriarEstiloDoFoco()
    {
        var anel = new FrameworkElementFactory(typeof(Rectangle));
        anel.SetValue(MarginProperty, new Thickness(2, 3, 2, 3));
        anel.SetValue(Shape.StrokeProperty, ReguaDoLeitor.Ouro);
        anel.SetValue(Shape.StrokeThicknessProperty, 2.0);
        anel.SetValue(SnapsToDevicePixelsProperty, true);
        anel.SetValue(IsHitTestVisibleProperty, false);
        var estilo = new Style();
        estilo.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate { VisualTree = anel }));
        estilo.Seal();
        return estilo;
    }
}
