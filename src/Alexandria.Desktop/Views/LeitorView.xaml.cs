using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Alexandria.Desktop.Leitor;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Web.WebView2.Wpf;

namespace Alexandria.Desktop.Views;

/// <summary>
/// A tela do Leitor (E3-2 e E3-3): barra (voltar, titulo, pagina e zoom, marcador, painel), area do viewer (WebView2), pagina-esqueleto de
/// "abrindo", erro minimo, regua e painel "Nesta leitura" (coluna fixa ou gaveta que empurra a pagina). Code-behind so de
/// apresentacao: traduz o estado do <see cref="LeitorViewModel"/> em fase, textos e foco (<see cref="ApresentacaoDoLeitor"/> tem as regras).
/// Nenhuma regra de negocio aqui; Voltar e Tentar de novo sao comandos do ViewModel.
/// </summary>
public partial class LeitorView : UserControl
{
    /// <summary>Largura da barra a partir da qual o zoom aparece (o prototipo o esconde abaixo de 1100).</summary>
    public const double LarguraDoZoom = 1100;

    /// <summary>A partir desta largura o painel e coluna fixa de 340; abaixo vira gaveta que empurra a pagina (FLUXO 4, DEC-026).</summary>
    public const double LarguraDaColunaFixa = 1180;

    private const double FolgaMinimaDaBarra = 24;

    public static readonly DependencyProperty FaseProperty = DependencyProperty.Register(
        nameof(Fase), typeof(FaseDaTela), typeof(LeitorView), new PropertyMetadata(FaseDaTela.Esqueleto));

    public static readonly DependencyProperty TextoDoEsqueletoProperty = DependencyProperty.Register(
        nameof(TextoDoEsqueleto), typeof(string), typeof(LeitorView), new PropertyMetadata("Abrindo"));

    public static readonly DependencyProperty TextoDoZoomProperty = DependencyProperty.Register(
        nameof(TextoDoZoom), typeof(string), typeof(LeitorView), new PropertyMetadata(null));

    public static readonly DependencyProperty MostrarZoomProperty = DependencyProperty.Register(
        nameof(MostrarZoom), typeof(bool), typeof(LeitorView), new PropertyMetadata(false));

    public static readonly DependencyProperty TemPaginaProperty = DependencyProperty.Register(
        nameof(TemPagina), typeof(bool), typeof(LeitorView), new PropertyMetadata(false));

    public static readonly DependencyProperty TextoDoTotalProperty = DependencyProperty.Register(
        nameof(TextoDoTotal), typeof(string), typeof(LeitorView), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty NomeDoTotalProperty = DependencyProperty.Register(
        nameof(NomeDoTotal), typeof(string), typeof(LeitorView), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty TextoDoErroDaPaginaProperty = DependencyProperty.Register(
        nameof(TextoDoErroDaPagina), typeof(string), typeof(LeitorView), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty TemErroDaPaginaProperty = DependencyProperty.Register(
        nameof(TemErroDaPagina), typeof(bool), typeof(LeitorView), new PropertyMetadata(false));

    public static readonly DependencyProperty NomeDoZoomProperty = DependencyProperty.Register(
        nameof(NomeDoZoom), typeof(string), typeof(LeitorView), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty PainelAbertoProperty = DependencyProperty.Register(
        nameof(PainelAberto), typeof(bool), typeof(LeitorView), new PropertyMetadata(true));

    public static readonly DependencyProperty PainelEmGavetaProperty = DependencyProperty.Register(
        nameof(PainelEmGaveta), typeof(bool), typeof(LeitorView), new PropertyMetadata(false));

    public static readonly DependencyProperty PainelVisivelProperty = DependencyProperty.Register(
        nameof(PainelVisivel), typeof(bool), typeof(LeitorView), new PropertyMetadata(false));

    public static readonly DependencyProperty DicaDoMarcadorProperty = DependencyProperty.Register(
        nameof(DicaDoMarcador), typeof(string), typeof(LeitorView), new PropertyMetadata("Marcar página (Ctrl+D)"));

    public static readonly DependencyProperty MostrarTextoDoEsqueletoProperty = DependencyProperty.Register(
        nameof(MostrarTextoDoEsqueleto), typeof(bool), typeof(LeitorView), new PropertyMetadata(false));

    public static readonly DependencyProperty TemTituloNaBarraProperty = DependencyProperty.Register(
        nameof(TemTituloNaBarra), typeof(bool), typeof(LeitorView), new PropertyMetadata(false));

    private readonly DispatcherTimer _tempoDeVoltando = new(DispatcherPriority.Normal);
    private readonly DispatcherTimer _tempoDoAbrindo = new(DispatcherPriority.Normal);
    private bool _abrindoDemorou;
    private UIElement? _ultimoDaBarra;
    private LeitorViewModel? _vm;
    private bool _voltarDemorou;
    private EstadoDoLeitor _estadoAnterior = EstadoDoLeitor.Ocioso;
    private bool _colunaAberta = true;
    private bool _gavetaAberta;
    private IInputElement? _origemDoFocoDaGaveta;
    private Func<bool>? _fecharAGaveta;
    private bool _ampliandoOPedido;
    private const double FolgaDoFocoNaLista = 4;
    private const string TextoDeAjudaDoCampo = "Digite o número da página e tecle Enter. Esc cancela.";
    private bool _editandoAPagina;
    private bool _cliqueDoMouseNoZoom;

    public LeitorView()
    {
        InitializeComponent();
        _tempoDeVoltando.Interval = ApresentacaoDoLeitor.TempoParaDizerVoltando;
        _tempoDeVoltando.Tick += AoPassarOTempoDeVoltando;
        _tempoDoAbrindo.Interval = ApresentacaoDoLeitor.TempoParaDizerVoltando;
        _tempoDoAbrindo.Tick += AoPassarOTempoDoAbrindo;
        DataContextChanged += AoMudarODataContext;
        IsVisibleChanged += AoMudarAVisibilidade;
        SizeChanged += (_, _) => AoMudarOTamanho();
        AreaDaPagina.SizeChanged += (_, _) => AjustarEsqueleto();
        ConfigurarABusca();
        AlternarPainelCommand = new RelayCommand(() => AlternarOPainel());
        BotaoPainel.Command = AlternarPainelCommand;
        // Com o foco no WebView2 o WPF nao tem elemento focado (Keyboard.FocusedElement nulo): o F9 chega por este KeyBinding (o WebView2
        // repassa a tecla) e a gaveta deve devolver o foco ao viewer depois.
        AlternarPainelPeloTecladoCommand = new RelayCommand(() => { if (!NoViewer) { AlternarOPainel(vindoDoViewer: Keyboard.FocusedElement is null); } });
        AlternarMarcadorPeloTecladoCommand = new RelayCommand(AlternarOMarcadorPeloTeclado);
        EscPeloTecladoCommand = new RelayCommand(EscapePeloTeclado);
        InputBindings.Add(new KeyBinding(EscPeloTecladoCommand, Key.Escape, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(AlternarMarcadorPeloTecladoCommand, Key.D, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(AlternarPainelPeloTecladoCommand, Key.F9, ModifierKeys.None));
        // E3-4: Ctrl+G, zoom e F6. Cada um so age com o foco FORA do WebView2 (com o foco la o viewer manda o atalho: um dono por tecla).
        IrParaPaginaPeloTecladoCommand = new RelayCommand(() => ComandoDoLeitorPeloTeclado(vm => vm.PedirIrParaPaginaCommand));
        ZoomMaisPeloTecladoCommand = new RelayCommand(() => ComandoDoLeitorPeloTeclado(vm => vm.ZoomMaisCommand));
        ZoomMenosPeloTecladoCommand = new RelayCommand(() => ComandoDoLeitorPeloTeclado(vm => vm.ZoomMenosCommand));
        AjustarPeloTecladoCommand = new RelayCommand(() => ComandoDoLeitorPeloTeclado(vm => vm.AjustarALarguraCommand));
        // F6 e um aceitador do navegador: o WebView2 o consome ANTES da pagina e o repassa ao WPF (o viewer nunca o ve). Nesse caso o WPF nao
        // tem elemento focado (Keyboard.FocusedElement nulo), o mesmo sinal do F9: a regiao de partida e a pagina.
        ProximaRegiaoPeloTecladoCommand = new RelayCommand(() => { if (!NoViewer) { AlternarRegiao(+1, vindoDoViewer: Keyboard.FocusedElement is null); } });
        RegiaoAnteriorPeloTecladoCommand = new RelayCommand(() => { if (!NoViewer) { AlternarRegiao(-1, vindoDoViewer: Keyboard.FocusedElement is null); } });
        InputBindings.Add(new KeyBinding(IrParaPaginaPeloTecladoCommand, Key.G, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(ZoomMaisPeloTecladoCommand, Key.OemPlus, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(ZoomMaisPeloTecladoCommand, Key.OemPlus, ModifierKeys.Control | ModifierKeys.Shift));
        InputBindings.Add(new KeyBinding(ZoomMaisPeloTecladoCommand, Key.Add, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(ZoomMenosPeloTecladoCommand, Key.OemMinus, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(ZoomMenosPeloTecladoCommand, Key.Subtract, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(AjustarPeloTecladoCommand, Key.D0, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(AjustarPeloTecladoCommand, Key.NumPad0, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(ProximaRegiaoPeloTecladoCommand, Key.F6, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(RegiaoAnteriorPeloTecladoCommand, Key.F6, ModifierKeys.Shift));
        // Ctrl+O (LEITOR-ERROS 13.1): com o foco no WPF vale este KeyBinding; com o foco no viewer o Chromium nao o entrega e ele chega pelo
        // protocolo ao proprio LeitorViewModel. Cada caminho so age fora do outro (um dono por tecla). Vale em Lendo, Esqueleto e Erro.
        AbrirSeletorPeloTecladoCommand = new RelayCommand(() => ComandoDoLeitorPeloTeclado(vm => vm.AbrirSeletorDeImportacaoCommand));
        InputBindings.Add(new KeyBinding(AbrirSeletorPeloTecladoCommand, Key.O, ModifierKeys.Control));
        // Ctrl+H (E4-2, Destacar): com o foco no viewer a tecla chega pelo protocolo (atalho); fora dele vale este KeyBinding.
        DestacarPeloTecladoCommand = new RelayCommand(() => ComandoDoLeitorPeloTeclado(vm => vm.DestacarSelecaoCommand));
        InputBindings.Add(new KeyBinding(DestacarPeloTecladoCommand, Key.H, ModifierKeys.Control));
        Barra.GotKeyboardFocus += AoFocarNaBarra;
        ConfigurarAnotacoes();
        ConfigurarOErro();
        ConfigurarOCampoDaPagina();
        Regua.PosicaoEscolhida += (_, posicao) => _ = ExecutarAsync(() => _vm?.IrParaPosicaoDaReguaAsync(posicao));
        Regua.MarcaEscolhida += (_, marca) => _ = ExecutarAsync(() => _vm?.IrParaMarcaDaReguaAsync(marca));
        PaginaEZoom.SizeChanged += (_, _) => LimitarOTitulo();
        Unloaded += (_, _) =>
        {
            _tempoDeVoltando.Stop();
            _tempoDoAbrindo.Stop();
        };
    }

    /// <summary>O que a area abaixo da barra mostra agora.</summary>
    public FaseDaTela Fase
    {
        get => (FaseDaTela)GetValue(FaseProperty);
        private set => SetValue(FaseProperty, value);
    }

    public string TextoDoEsqueleto
    {
        get => (string)GetValue(TextoDoEsqueletoProperty);
        private set => SetValue(TextoDoEsqueletoProperty, value);
    }

    public string? TextoDoZoom
    {
        get => (string?)GetValue(TextoDoZoomProperty);
        private set => SetValue(TextoDoZoomProperty, value);
    }

    public bool MostrarZoom
    {
        get => (bool)GetValue(MostrarZoomProperty);
        private set => SetValue(MostrarZoomProperty, value);
    }

    public bool TemPagina
    {
        get => (bool)GetValue(TemPaginaProperty);
        private set => SetValue(TemPaginaProperty, value);
    }

    /// <summary>"de 340", ao lado do campo da pagina.</summary>
    public string TextoDoTotal
    {
        get => (string)GetValue(TextoDoTotalProperty);
        private set => SetValue(TextoDoTotalProperty, value);
    }

    public string NomeDoTotal
    {
        get => (string)GetValue(NomeDoTotalProperty);
        private set => SetValue(NomeDoTotalProperty, value);
    }

    /// <summary>Texto (provisorio, E3-5) do erro de "ir para a pagina" mostrado ao lado do campo.</summary>
    public string TextoDoErroDaPagina
    {
        get => (string)GetValue(TextoDoErroDaPaginaProperty);
        private set => SetValue(TextoDoErroDaPaginaProperty, value);
    }

    public bool TemErroDaPagina
    {
        get => (bool)GetValue(TemErroDaPaginaProperty);
        private set => SetValue(TemErroDaPaginaProperty, value);
    }

    public string NomeDoZoom
    {
        get => (string)GetValue(NomeDoZoomProperty);
        private set => SetValue(NomeDoZoomProperty, value);
    }

    /// <summary>O painel "Nesta leitura" esta aberto (coluna fixa ou gaveta, conforme a largura).</summary>
    public bool PainelAberto
    {
        get => (bool)GetValue(PainelAbertoProperty);
        private set => SetValue(PainelAbertoProperty, value);
    }

    /// <summary>A janela e mais estreita que <see cref="LarguraDaColunaFixa"/>: o painel e gaveta (empurra a pagina).</summary>
    public bool PainelEmGaveta
    {
        get => (bool)GetValue(PainelEmGavetaProperty);
        private set => SetValue(PainelEmGavetaProperty, value);
    }

    /// <summary>O painel aparece de fato: aberto e fora da tela de erro.</summary>
    public bool PainelVisivel
    {
        get => (bool)GetValue(PainelVisivelProperty);
        private set => SetValue(PainelVisivelProperty, value);
    }

    /// <summary>O texto do esqueleto aparece (so depois de 300 ms de "Abrindo"; a pagina-esqueleto aparece na hora).</summary>
    public bool MostrarTextoDoEsqueleto
    {
        get => (bool)GetValue(MostrarTextoDoEsqueletoProperty);
        private set => SetValue(MostrarTextoDoEsqueletoProperty, value);
    }

    /// <summary>A barra tem titulo para mostrar (sem ele some tambem o separador).</summary>
    public bool TemTituloNaBarra
    {
        get => (bool)GetValue(TemTituloNaBarraProperty);
        private set => SetValue(TemTituloNaBarraProperty, value);
    }

    /// <summary>Dica do botao de marcador ("Marcar página (Ctrl+D)" ou "Desmarcar página (Ctrl+D)").</summary>
    public string DicaDoMarcador
    {
        get => (string)GetValue(DicaDoMarcadorProperty);
        private set => SetValue(DicaDoMarcadorProperty, value);
    }

    /// <summary>Botao e F9: abre/fecha o painel. O unico caminho que muda o painel (um dono por atalho).</summary>
    public ICommand AlternarPainelCommand { get; }

    internal ICommand AlternarPainelPeloTecladoCommand { get; }

    internal ICommand AlternarMarcadorPeloTecladoCommand { get; }

    internal ICommand EscPeloTecladoCommand { get; }

    internal ICommand IrParaPaginaPeloTecladoCommand { get; }

    internal ICommand ZoomMaisPeloTecladoCommand { get; }

    internal ICommand ZoomMenosPeloTecladoCommand { get; }

    internal ICommand AjustarPeloTecladoCommand { get; }

    internal ICommand ProximaRegiaoPeloTecladoCommand { get; }

    internal ICommand RegiaoAnteriorPeloTecladoCommand { get; }

    internal ICommand AbrirSeletorPeloTecladoCommand { get; }

    internal ICommand DestacarPeloTecladoCommand { get; }

    internal TextBox CampoDaPaginaDoLeitor => CampoDaPagina;

    internal Button BotaoDeZoomMenos => BotaoZoomMenos;

    internal Button BotaoDeZoomMais => BotaoZoomMais;

    internal Button BotaoDoTextoDoZoom => BotaoDoZoom;

    internal TextBlock TextoDoErroDoCampo => ErroDaPagina;

    internal bool TemErroDoCampo => TemErroDaPagina;

    /// <summary>O painel onde a <c>JanelaDoLeitor</c> poe o WebView2.</summary>
    public Panel PainelDoViewer => AreaDoViewer;

    /// <summary>Prazo para dizer "Voltando…" (padrao 300 ms; os testes encurtam).</summary>
    internal TimeSpan TempoParaDizerVoltando
    {
        get => _tempoDeVoltando.Interval;
        set
        {
            _tempoDeVoltando.Interval = value;
            _tempoDoAbrindo.Interval = value;
        }
    }

    internal Button BotaoVoltarDaBarra => BotaoVoltar;

    internal FrameworkElement BarraDoLeitor => Barra;

    internal Controles.BotaoAlternado BotaoDoMarcador => BotaoMarcador;

    internal Controles.BotaoAlternado BotaoDoPainel => BotaoPainel;

    internal Controles.ReguaDoLeitor ReguaDoLeitor => Regua;

    internal Border PainelDoLeitor => Painel;

    internal ItemsControl ListaDoPainel => ListaDeMarcadores;

    internal Button BotaoFecharDaGaveta => BotaoFecharPainel;

    internal Border AvisoDoMarcador => AvisoDeMarcador;

    internal FrameworkElement AreaDaPaginaDoLeitor => AreaDaPagina;


    private void AoMudarODataContext(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= AoMudarOViewModel;
            _vm.AtalhoPressionado -= AoPressionarAtalhoDoViewer;
            _vm.IrParaPaginaSolicitada -= AoSolicitarIrParaPagina;
            DesligarAnotacoes(_vm);
            DesligarABusca(_vm);
            DesligarACapa(_vm);
            ((INotifyCollectionChanged)_vm.Marcadores).CollectionChanged -= AoMudarOsMarcadores;
            ((INotifyCollectionChanged)_vm.MarcadoresForaDoLivro).CollectionChanged -= AoMudarOsMarcadores;
            if (ReferenceEquals(_vm.AntesDeVoltarPorEsc, _fecharAGaveta))
            {
                _vm.AntesDeVoltarPorEsc = null;
            }
        }

        _vm = e.NewValue as LeitorViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += AoMudarOViewModel;
            _vm.AtalhoPressionado += AoPressionarAtalhoDoViewer;
            _vm.IrParaPaginaSolicitada += AoSolicitarIrParaPagina;
            LigarAnotacoes(_vm);
            LigarABusca(_vm);
            LigarACapa(_vm);
            ((INotifyCollectionChanged)_vm.Marcadores).CollectionChanged += AoMudarOsMarcadores;
            ((INotifyCollectionChanged)_vm.MarcadoresForaDoLivro).CollectionChanged += AoMudarOsMarcadores;
            _fecharAGaveta = FecharAGavetaSeAberta;
            _vm.AntesDeVoltarPorEsc = _fecharAGaveta;
        }

        _estadoAnterior = _vm?.Estado ?? EstadoDoLeitor.Ocioso;
        Atualizar();
    }

    private void AoMudarOViewModel(object? sender, PropertyChangedEventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AoMudarOViewModel(sender, e));
            return;
        }

        if (e.PropertyName == nameof(LeitorViewModel.Estado))
        {
            ControlarOTempoDeVoltando();
        }
        else if (e.PropertyName == nameof(LeitorViewModel.AnuncioDoPainel))
        {
            AnunciarNoPainel();
        }
        else if (e.PropertyName == nameof(LeitorViewModel.Copiado))
        {
            AnunciarOCopiado();
        }
        else if (e.PropertyName == nameof(LeitorViewModel.AvisoDeArquivoAlterado))
        {
            AnunciarOArquivoAlterado();
        }
        else if (e.PropertyName == nameof(LeitorViewModel.AnuncioUrgenteDaNota))
        {
            AnunciarONaoSalvo();
        }
        else if (e.PropertyName == nameof(LeitorViewModel.AnuncioDaBusca))
        {
            AnunciarABusca(urgente: false);
        }
        else if (e.PropertyName == nameof(LeitorViewModel.AnuncioUrgenteDaBusca))
        {
            AnunciarABusca(urgente: true);
        }

        AoMudarOViewModelDeAnotacoes(e.PropertyName);
        Atualizar();
    }

    private void ControlarOTempoDeVoltando()
    {
        var estado = _vm?.Estado ?? EstadoDoLeitor.Ocioso;
        if (estado == EstadoDoLeitor.Abrindo)
        {
            _abrindoDemorou = false;
            _tempoDoAbrindo.Stop();
            _tempoDoAbrindo.Start();
            _ultimoDaBarra = null; // F6 volta ao campo da pagina na primeira vez de cada leitura
            SelecionarAba(AbaDoPainel.Marcadores); // cada livro comeca na secao Marcadores
        }
        else if (estado != EstadoDoLeitor.Fechando)
        {
            _tempoDoAbrindo.Stop();
        }

        if (estado == EstadoDoLeitor.Fechando)
        {
            _voltarDemorou = false;
            _tempoDeVoltando.Stop();
            _tempoDeVoltando.Start();
        }
        else
        {
            _tempoDeVoltando.Stop();
            _voltarDemorou = false;
        }
    }

    private void AoPassarOTempoDoAbrindo(object? sender, EventArgs e)
    {
        _tempoDoAbrindo.Stop();
        _abrindoDemorou = true;
        Atualizar();
    }

    private void AoPassarOTempoDeVoltando(object? sender, EventArgs e)
    {
        _tempoDeVoltando.Stop();
        _voltarDemorou = true;
        Atualizar();
    }

    private void Atualizar()
    {
        var estado = _vm?.Estado ?? EstadoDoLeitor.Ocioso;
        var fase = ApresentacaoDoLeitor.Fase(estado, _voltarDemorou);
        var faseAnterior = Fase;
        TextoDoEsqueleto = ApresentacaoDoLeitor.TextoDoEsqueleto(estado, _vm?.TextoDeAbertura, _voltarDemorou);

        var pagina = _vm?.PaginaAtual ?? 0;
        var total = _vm?.TotalPaginas ?? 0;
        var emErro = fase == FaseDaTela.Erro;
        TemPagina = !emErro && pagina >= 1 && total >= 1;
        TemTituloNaBarra = !string.IsNullOrEmpty(_vm?.Titulo);
        MostrarTextoDoEsqueleto = estado == EstadoDoLeitor.Fechando ? _voltarDemorou : _abrindoDemorou || estado == EstadoDoLeitor.Ocioso;
        TextoDoTotal = "de " + total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        NomeDoTotal = ApresentacaoDoLeitor.NomeAcessivelDoTotal(total);
        if (!_editandoAPagina)
        {
            CampoDaPagina.Text = TemPagina ? pagina.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
        }

        TextoDoZoom = _vm is null ? null : ApresentacaoDoLeitor.TextoDoZoom(_vm.ZoomAtual);
        NomeDoZoom = TextoDoZoom is null ? string.Empty : "Zoom " + TextoDoZoom;
        MostrarZoom = !emErro && TextoDoZoom is not null && ActualWidth >= LarguraDoZoom;
        Fase = fase;
        PainelVisivel = PainelAberto && fase != FaseDaTela.Erro;
        AtualizarOErro(fase);
        if (emErro != (faseAnterior == FaseDaTela.Erro))
        {
            LimitarOTitulo();
        }
        AtualizarAsAbas();
        AtualizarOEstadoDaBusca();
        DicaDoMarcador = _vm?.PaginaAtualMarcada == true ? "Desmarcar página (Ctrl+D)" : "Marcar página (Ctrl+D)";

        if (fase != faseAnterior || estado != _estadoAnterior)
        {
            AoMudarDeFase(faseAnterior, fase);
        }

        _estadoAnterior = estado;
    }

    private void AoMudarDeFase(FaseDaTela anterior, FaseDaTela nova)
    {
        if (!IsVisible || nova == anterior)
        {
            return;
        }

        switch (nova)
        {
            case FaseDaTela.Erro:
                // O leitor de tela anuncia o titulo e o foco vai ao primeiro botao do bloco (nao ha como "nao ter por onde seguir").
                AnunciarOErro();
                Dispatcher.BeginInvoke(DispatcherPriority.Input, FocarOBotaoInicialDoErro);
                break;
            case FaseDaTela.Viewer:
                Dispatcher.BeginInvoke(DispatcherPriority.Input, FocarOViewerSeOFocoEstiverLivre);
                break;
            default:
                Dispatcher.BeginInvoke(DispatcherPriority.Input, FocarATelaSeOFocoSeperdeu);
                break;
        }
    }

    /// <summary>
    /// Com o livro aberto o foco vai ao WebView2 (PageDown, setas e a roda funcionam sem um clique antes), a menos que a pessoa ja
    /// tenha ido para um botao da barra. Shift+Tab sai do viewer para o Voltar.
    /// </summary>
    private void FocarOViewerSeOFocoEstiverLivre()
    {
        if (!IsVisible || Fase != FaseDaTela.Viewer)
        {
            return;
        }

        if (IsKeyboardFocusWithin && !ReferenceEquals(Keyboard.FocusedElement, this))
        {
            return;
        }

        FocarOViewer();
    }

    /// <summary>Poe o foco no viewer (o WebView2; nos testes, o filho focavel da area).</summary>
    private bool FocarOViewer()
    {
        foreach (var filho in AreaDoViewer.Children)
        {
            if (filho is UIElement { IsVisible: true, Focusable: true } elemento)
            {
                elemento.Focus();
                return true;
            }
        }

        return false;
    }

    private void FocarATelaSeOFocoSeperdeu()
    {
        if (IsVisible && !IsKeyboardFocusWithin)
        {
            Focus();
        }
    }

    private void AoMudarAVisibilidade(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            // O Leitor acaba de aparecer (clique na capa): o foco passa para ca, entao Esc e Alt+Seta esquerda ja valem no "abrindo".
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (Fase == FaseDaTela.Viewer)
                {
                    FocarOViewerSeOFocoEstiverLivre();
                }
                else if (Fase == FaseDaTela.Erro)
                {
                    FocarOBotaoInicialDoErro();
                }
                else
                {
                    FocarATelaSeOFocoSeperdeu();
                }
            });
        }
    }

    private void AoMudarOTamanho()
    {
        AjustarOModoDoPainel();
        MostrarZoom = Fase != FaseDaTela.Erro && TextoDoZoom is not null && ActualWidth >= LarguraDoZoom;
        AtualizarALarguraDaBusca();
        LimitarOTitulo();
        AjustarEsqueleto();
    }

    // ---------- painel (coluna fixa ou gaveta) ----------

    private bool NoViewer => AreaDoViewer.IsKeyboardFocusWithin;

    /// <summary>
    /// Coluna fixa com 1180 ou mais; abaixo, gaveta. A coluna lembra se a pessoa a fechou (F9); a gaveta SEMPRE comeca fechada (ao estreitar
    /// a janela com o painel aberto, ele recolhe: a pagina nao e empurrada sem a pessoa pedir).
    /// </summary>
    private void AjustarOModoDoPainel()
    {
        var emGaveta = ActualWidth > 0 && ActualWidth < LarguraDaColunaFixa;
        if (emGaveta == PainelEmGaveta && PainelEmGavetaDefinido)
        {
            return;
        }

        PainelEmGavetaDefinido = true;
        if (emGaveta)
        {
            _gavetaAberta = false;
        }

        PainelEmGaveta = emGaveta;
        AplicarOPainel();
    }

    private bool PainelEmGavetaDefinido { get; set; }

    private void AplicarOPainel()
    {
        var aberto = PainelEmGaveta ? _gavetaAberta : _colunaAberta;
        PainelAberto = aberto;
        PainelVisivel = aberto && Fase != FaseDaTela.Erro;
        AtualizarOEstadoDaBusca();
    }

    /// <summary>Botao do painel e F9. Na gaveta, o foco vai para ela ao abrir e volta a quem a abriu ao fechar.</summary>
    private void AlternarOPainel(bool vindoDoViewer = false)
    {
        AjustarOModoDoPainel();
        if (PainelEmGaveta)
        {
            if (_gavetaAberta)
            {
                FecharAGaveta();
            }
            else
            {
                AbrirAGaveta(vindoDoViewer);
            }

            return;
        }

        var estavaNoPainel = Painel.IsKeyboardFocusWithin;
        _colunaAberta = !_colunaAberta;
        if (_colunaAberta)
        {
            AoAbrirOPainelComBusca();
        }

        AplicarOPainel();
        if (!_colunaAberta && estavaNoPainel)
        {
            RestaurarOFocoDoPainel();
        }
    }

    private void AbrirAGaveta(bool vindoDoViewer)
    {
        // Com o foco no WebView2 o Chromium e o dono do foco: o WPF nao o enxerga (Keyboard.FocusedElement e IsKeyboardFocusWithin ficam
        // nulos/falsos). Por isso o F9 que chega do viewer diz de onde veio; a area do viewer marca "devolver o foco ao viewer".
        _origemDoFocoDaGaveta = vindoDoViewer ? AreaDoViewer : Keyboard.FocusedElement;
        _gavetaAberta = true;
        AoAbrirOPainelComBusca();
        AplicarOPainel();
        // O foco entra na gaveta so quando a pessoa a abriu pelo teclado (F9 ou foco no botao); o clique do mouse deixa o foco onde esta.
        if (vindoDoViewer || NoViewer || BotaoPainel.IsKeyboardFocused)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (_gavetaAberta && BotaoFecharPainel.IsVisible)
                {
                    BotaoFecharPainel.Focus();
                }
            });
        }
    }

    private void FecharAGaveta()
    {
        var estavaNoPainel = Painel.IsKeyboardFocusWithin;
        _gavetaAberta = false;
        AplicarOPainel();
        if (estavaNoPainel || _origemDoFocoDaGaveta is not null)
        {
            RestaurarOFocoDoPainel();
        }
    }

    /// <summary>Esc: fecha a gaveta se ela esta aberta (e devolve true); senao nao faz nada (o chamador volta a Estante).</summary>
    private bool FecharAGavetaSeAberta()
    {
        if (!PainelEmGaveta || !PainelAberto || Fase == FaseDaTela.Erro)
        {
            return false;
        }

        FecharAGaveta();
        return true;
    }

    /// <summary>O foco volta ao botao do painel (quem abriu pelo botao) ou ao viewer (quem abriu pelo F9 com o foco na pagina).</summary>
    private void RestaurarOFocoDoPainel()
    {
        var origem = _origemDoFocoDaGaveta;
        _origemDoFocoDaGaveta = null;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (ReferenceEquals(origem, AreaDoViewer))
            {
                if (!FocarOViewer())
                {
                    BotaoPainel.Focus();
                }
            }
            else if (origem is UIElement { IsVisible: true } elemento && !ReferenceEquals(origem, Painel) && !Painel.IsAncestorOf(elemento))
            {
                elemento.Focus();
            }
            else if (BotaoPainel.IsVisible)
            {
                BotaoPainel.Focus();
            }
        });
    }

    private void AoFecharOPainel(object sender, RoutedEventArgs e) => FecharAGavetaSeAberta();

    // ---------- atalhos (um dono por atalho) ----------

    /// <summary>F9 chegou do viewer (o foco esta no WebView2, que nao deixa o KeyBinding do WPF ver a tecla).</summary>
    private void AoPressionarAtalhoDoViewer(object? sender, string combinacao)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AoPressionarAtalhoDoViewer(sender, combinacao));
            return;
        }

        switch (combinacao)
        {
            case "F9":
                AlternarOPainel(vindoDoViewer: true);
                break;
            case "F6":
                AlternarRegiao(+1, vindoDoViewer: true);
                break;
        }
    }

    private void AlternarOMarcadorPeloTeclado()
    {
        if (!NoViewer && _vm is { } vm && vm.AlternarMarcadorCommand.CanExecute(null))
        {
            vm.AlternarMarcadorCommand.Execute(null);
        }
    }

    private void EscapePeloTeclado()
    {
        if (NoViewer || _vm is null)
        {
            return;
        }

        if (_vm.Notas.Any(n => n.PedindoExclusao))
        {
            _vm.ManterNotaCommand.Execute(null); // Esc na pergunta "Excluir esta nota?" mantem a nota (como o Esc que vem do viewer)
            return;
        }

        if (FecharAGavetaSeAberta())
        {
            return;
        }

        if (_vm.TemSelecao)
        {
            _vm.LimparSelecaoCommand.Execute(null); // E4-2: Esc tira a selecao (e a barra) antes de voltar
            return;
        }

        if (_vm.LimparBusca())
        {
            return; // E5-4: o primeiro Esc limpa a busca; o seguinte volta a Estante
        }

        if (_vm.VoltarCommand.CanExecute(null))
        {
            _vm.VoltarCommand.Execute(null);
        }
    }

    /// <summary>Um comando do leitor ligado a um <c>KeyBinding</c>: so age com o foco fora do WebView2 (la o viewer manda o atalho).</summary>
    private void ComandoDoLeitorPeloTeclado(Func<LeitorViewModel, ICommand> comando)
    {
        if (!NoViewer && _vm is { } vm && comando(vm) is { } c && c.CanExecute(null))
        {
            c.Execute(null);
        }
    }

    // ---------- campo "Ir para a pagina" (Ctrl+G) ----------

    private void ConfigurarOCampoDaPagina()
    {
        CampoDaPagina.GotKeyboardFocus += (_, _) =>
        {
            _editandoAPagina = true;
            CampoDaPagina.SelectAll();
        };
        CampoDaPagina.LostKeyboardFocus += (_, e) =>
        {
            // Foco indo para outro elemento DENTRO do campo (nao existe) ou saindo: cancela a edicao sem mover a pagina.
            _editandoAPagina = false;
            LimparOErroDaPagina();
            CampoDaPagina.Text = TemPagina && _vm is not null ? _vm.PaginaAtual.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
        };
        CampoDaPagina.TextChanged += (_, _) =>
        {
            if (_editandoAPagina)
            {
                LimparOErroDaPagina();
            }
        };
        CampoDaPagina.PreviewMouseLeftButtonDown += (_, e) =>
        {
            // O primeiro clique foca e seleciona tudo (digitar substitui o numero); os seguintes posicionam o cursor.
            if (!CampoDaPagina.IsKeyboardFocusWithin)
            {
                e.Handled = true;
                CampoDaPagina.Focus();
            }
        };
        CampoDaPagina.PreviewKeyDown += AoTeclarNoCampoDaPagina;
    }

    private void AoTeclarNoCampoDaPagina(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter or Key.Return:
                e.Handled = true;
                _ = ExecutarAsync(ConfirmarAPaginaDigitadaAsync);
                break;
            case Key.Escape:
                // Esc cancela o campo e devolve o foco ao viewer; NAO sobe ao Esc da tela (que voltaria a Estante).
                e.Handled = true;
                LimparOErroDaPagina();
                CampoDaPagina.Text = _vm is null ? string.Empty : _vm.PaginaAtual.ToString(System.Globalization.CultureInfo.InvariantCulture);
                DevolverOFocoAoViewer();
                break;
        }
    }

    private async Task ConfirmarAPaginaDigitadaAsync()
    {
        if (_vm is not { } vm)
        {
            return;
        }

        var resultado = await vm.IrParaPaginaDigitadaAsync(CampoDaPagina.Text).ConfigureAwait(true);
        if (resultado.Sucesso)
        {
            LimparOErroDaPagina();
            DevolverOFocoAoViewer();
            return;
        }

        // Falhou: o foco fica no campo, com o texto selecionado para digitar de novo; o erro aparece ao lado.
        MostrarOErroDaPagina(vm.ErroDaPaginaDigitada);
        CampoDaPagina.SelectAll();
    }

    private void MostrarOErroDaPagina(Alexandria.Domain.Erro? erro)
    {
        int? tentada = int.TryParse(CampoDaPagina.Text?.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
        var texto = ApresentacaoDoLeitor.TextoDoErroDaPagina(erro, _vm?.TotalPaginas ?? 0, tentada);
        TextoDoErroDaPagina = texto ?? string.Empty;
        TemErroDaPagina = texto is not null;
        AutomationProperties.SetHelpText(CampoDaPagina, texto ?? TextoDeAjudaDoCampo); // enquanto o erro existe, o campo o anuncia
    }

    private void LimparOErroDaPagina()
    {
        if (TemErroDaPagina)
        {
            TemErroDaPagina = false;
            TextoDoErroDaPagina = string.Empty;
            AutomationProperties.SetHelpText(CampoDaPagina, TextoDeAjudaDoCampo);
        }

        if (_vm is { ErroDaPaginaDigitada: not null })
        {
            _vm.ErroDaPaginaDigitada = null;
        }
    }

    /// <summary>Ctrl+G (do viewer ou do KeyBinding): foca o campo, com o numero da pagina atual selecionado.</summary>
    private void AoSolicitarIrParaPagina(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AoSolicitarIrParaPagina(sender, e));
            return;
        }

        if (!TemPagina || !IsVisible || Fase != FaseDaTela.Viewer)
        {
            return;
        }

        LimparOErroDaPagina();
        _editandoAPagina = false; // o texto volta a ser o da pagina atual antes de a edicao comecar
        CampoDaPagina.Text = _vm is null ? string.Empty : _vm.PaginaAtual.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (CampoDaPagina.IsKeyboardFocusWithin)
        {
            _editandoAPagina = true;
            CampoDaPagina.SelectAll();
            return;
        }

        CampoDaPagina.Focus();
        Keyboard.Focus(CampoDaPagina);
    }

    /// <summary>Devolve o foco ao viewer (campo fechado, gaveta fechada, zoom clicado); sem viewer a vista fica com o foco.</summary>
    private void DevolverOFocoAoViewer()
    {
        _editandoAPagina = false;
        if (!FocarOViewer())
        {
            Focus();
        }
    }

    // ---------- zoom na barra ----------

    private void AoApertarOMouseNoZoom(object sender, MouseButtonEventArgs e) => _cliqueDoMouseNoZoom = true;

    /// <summary>Clicar num controle de zoom com o mouse devolve o foco ao viewer (PageDown segue valendo); com o teclado o foco fica no botao.</summary>
    private void AoClicarNoZoom(object sender, RoutedEventArgs e)
    {
        var domouse = _cliqueDoMouseNoZoom;
        _cliqueDoMouseNoZoom = false;
        if (domouse)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, DevolverOFocoAoViewer);
        }
    }

    // ---------- F6: alternar regioes ----------

    private enum RegiaoDaTela
    {
        Barra,
        Pagina,
        Faixa,
        Regua,
        Painel,
    }

    private static readonly RegiaoDaTela[] OrdemDasRegioes = [RegiaoDaTela.Barra, RegiaoDaTela.Pagina, RegiaoDaTela.Faixa, RegiaoDaTela.Regua, RegiaoDaTela.Painel];

    private RegiaoDaTela? RegiaoDoFoco(bool vindoDoViewer)
    {
        if (vindoDoViewer || NoViewer)
        {
            return RegiaoDaTela.Pagina;
        }

        if (Barra.IsKeyboardFocusWithin)
        {
            return RegiaoDaTela.Barra;
        }

        if (FaixaDeArquivoAlterado.IsKeyboardFocusWithin)
        {
            return RegiaoDaTela.Faixa;
        }

        if (Regua.IsKeyboardFocusWithin)
        {
            return RegiaoDaTela.Regua;
        }

        return Painel.IsKeyboardFocusWithin ? RegiaoDaTela.Painel : null;
    }

    /// <summary>
    /// F6 (+1) e Shift+F6 (-1): barra, pagina, regua, painel, em volta. Pula a regiao que nao tem nada para focar (regua sem marcas, painel
    /// fechado). So com o livro a vista; fora disso (abrindo, erro) a tecla nao faz nada.
    /// </summary>
    private void AlternarRegiao(int sentido, bool vindoDoViewer)
    {
        if (IsVisible && Fase == FaseDaTela.Erro)
        {
            AlternarRegiaoDoErro();
            return;
        }

        if (!IsVisible || Fase != FaseDaTela.Viewer)
        {
            return;
        }

        var atual = RegiaoDoFoco(vindoDoViewer);
        var indice = atual is { } r ? Array.IndexOf(OrdemDasRegioes, r) : (sentido > 0 ? -1 : 0);
        for (var passo = 1; passo <= OrdemDasRegioes.Length; passo++)
        {
            var proxima = OrdemDasRegioes[(((indice + sentido * passo) % OrdemDasRegioes.Length) + OrdemDasRegioes.Length) % OrdemDasRegioes.Length];
            if (FocarRegiao(proxima))
            {
                return;
            }
        }
    }

    /// <summary>A barra lembra o ultimo controle focado nela nesta leitura; na primeira vez o foco vai ao campo da pagina (LEITOR-ERROS 5).</summary>
    private void AoFocarNaBarra(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is UIElement elemento)
        {
            _ultimoDaBarra = elemento;
        }
    }

    private bool FocarABarra()
    {
        if (_ultimoDaBarra is { IsVisible: true, IsEnabled: true, Focusable: true } ultimo && Barra.IsAncestorOf(ultimo))
        {
            return ultimo.Focus();
        }

        if (CampoDaPagina.IsVisible && CampoDaPagina.IsEnabled)
        {
            return CampoDaPagina.Focus();
        }

        return BotaoVoltar.Focus();
    }

    private bool FocarRegiao(RegiaoDaTela regiao)
    {
        switch (regiao)
        {
            case RegiaoDaTela.Barra:
                return FocarABarra();
            case RegiaoDaTela.Pagina:
                return FocarOViewer();
            case RegiaoDaTela.Faixa:
                // E7-5: a faixa de arquivo alterado entre a pagina e a regua; sem faixa a regiao e pulada.
                return FaixaDeArquivoAlterado.IsVisible && FaixaDeArquivoAlterado.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            case RegiaoDaTela.Regua:
                return Regua.IsVisible && Regua.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            default:
                return Painel.IsVisible && Painel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }

    private async Task ExecutarAsync(Func<Task?> operacao)
    {
        try
        {
            if (operacao() is { } tarefa)
            {
                await tarefa.ConfigureAwait(true);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.TraceError("Leitor: erro inesperado numa acao da tela: " + e.GetType().Name);
        }
    }

    // ---------- lista de marcadores e aviso ----------

    /// <summary>
    /// Excluir pelo teclado (LEITOR-ERROS 13.2): a linha vira "Marcador excluido · Desfazer" no mesmo lugar e o foco vai para Desfazer. Pelo mouse
    /// o foco nao se move. Roda ANTES do comando (o Click vem antes do Command), entao so deixa o pedido anotado: quando o item passar a
    /// <see cref="MarcadorDoPainel.ExclusaoRecente"/> o foco e levado ao botao.
    /// </summary>
    private void AoExcluirUmMarcador(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MarcadorDoPainel item, IsKeyboardFocused: true })
        {
            EsperarPor(item, nameof(MarcadorDoPainel.ExclusaoRecente), () => item.ExclusaoRecente, () => FocarEmUmItem(item, "BotaoDesfazer"));
        }
        else
        {
            DescartarOOuvinteDeFoco();
        }
    }

    /// <summary>Desfazer pelo teclado: o foco volta ao botao de ir do item (a linha de desfazer deixa de existir).</summary>
    private void AoDesfazerUmaExclusao(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MarcadorDoPainel item, IsKeyboardFocused: true })
        {
            EsperarPor(item, nameof(MarcadorDoPainel.ExclusaoRecente), () => !item.ExclusaoRecente, () => FocarEmUmItem(item, "IrParaOMarcador"));
        }
    }

    /// <summary>Quando a propriedade do item mudar para o esperado, roda a acao uma vez (e deixa de ouvir).</summary>
    private void EsperarPor(MarcadorDoPainel item, string propriedade, Func<bool> condicao, Action acao)
    {
        DescartarOOuvinteDeFoco();
        void Ouvir(object? _, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != propriedade || !condicao())
            {
                return;
            }

            DescartarOOuvinteDeFoco();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, acao);
        }

        item.PropertyChanged += Ouvir;
        _ouvinteDeFoco = (item, Ouvir);
    }

    private (MarcadorDoPainel Item, PropertyChangedEventHandler Ouvinte)? _ouvinteDeFoco;

    /// <summary>Um pedido de foco que nao chegou a acontecer (a operacao falhou) nao pode mover o foco numa exclusao feita depois, pelo mouse.</summary>
    private void DescartarOOuvinteDeFoco()
    {
        if (_ouvinteDeFoco is { } o)
        {
            o.Item.PropertyChanged -= o.Ouvinte;
            _ouvinteDeFoco = null;
        }
    }

    private void FocarEmUmItem(MarcadorDoPainel item, string botao)
    {
        if (_vm is null || Fase == FaseDaTela.Erro)
        {
            return;
        }

        foreach (var lista in new[] { ListaDeMarcadores, ListaForaDoLivro })
        {
            if (lista.ItemContainerGenerator.ContainerFromItem(item) is DependencyObject recipiente
                && Descendente<Button>(recipiente, botao) is { IsVisible: true } alvo)
            {
                alvo.Focus();
                return;
            }
        }
    }

    // Pausa do desfazer (WCAG 2.2.1): mouse sobre a linha ou foco em Desfazer.
    private void AoEntrarNaLinhaDeDesfazer(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MarcadorDoPainel item })
        {
            _vm?.PausarDesfazer(item);
        }
    }

    private void AoSairDaLinhaDeDesfazer(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MarcadorDoPainel item } linha && !linha.IsKeyboardFocusWithin)
        {
            _vm?.RetomarDesfazer(item);
        }
    }

    private void AoFocarNaLinhaDeDesfazer(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MarcadorDoPainel item })
        {
            _itemComFocoNoDesfazer = item;
            _vm?.PausarDesfazer(item);
        }
    }

    private void AoPerderOFocoDaLinhaDeDesfazer(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: MarcadorDoPainel item } linha || (e.NewFocus is DependencyObject novo && linha.IsAncestorOf(novo)))
        {
            return;
        }

        if (e.NewFocus is not null)
        {
            _itemComFocoNoDesfazer = null; // o foco foi para outro lugar de verdade; sem destino (nulo) pode ser a linha saindo da arvore
        }

        if (!linha.IsMouseOver)
        {
            _vm?.RetomarDesfazer(item);
        }
    }

    private MarcadorDoPainel? _itemComFocoNoDesfazer;

    /// <summary>
    /// Um item saiu das listas (a linha de desfazer acabou, ou o painel recalculou): se o foco estava no Desfazer dele, vai ao proximo item do
    /// painel; sem proximo, ao anterior; sem nenhum, ao botao do painel (LEITOR-ERROS 13.2).
    /// </summary>
    private void AoMudarOsMarcadores(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Remove || e.OldItems is not [MarcadorDoPainel saiu] || !ReferenceEquals(saiu, _itemComFocoNoDesfazer))
        {
            return;
        }

        _itemComFocoNoDesfazer = null;
        var indice = e.OldStartingIndex;
        var lista = ReferenceEquals(sender, _vm?.MarcadoresForaDoLivro) ? ListaForaDoLivro : ListaDeMarcadores;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_vm is null || Keyboard.FocusedElement is UIElement { IsVisible: true } and not Window && IsKeyboardFocusWithin)
            {
                return; // o foco ja esta em outro lugar da tela
            }

            var itens = lista == ListaForaDoLivro ? _vm.MarcadoresForaDoLivro : _vm.Marcadores;
            foreach (var alvo in AlvosDeFocoVizinhos(itens, indice, lista))
            {
                if (alvo.Focus())
                {
                    return;
                }
            }

            BotaoPainel.Focus();
        });
    }

    /// <summary>O botao de ir (ou, fora do livro, a lixeira) do item que ocupa o lugar, depois dos anteriores.</summary>
    private IEnumerable<Button> AlvosDeFocoVizinhos(System.Collections.ObjectModel.ReadOnlyObservableCollection<MarcadorDoPainel> itens, int indice, ItemsControl lista)
    {
        var ordem = new List<int>();
        for (var i = indice; i < itens.Count; i++)
        {
            ordem.Add(i);
        }

        for (var i = Math.Min(indice, itens.Count) - 1; i >= 0; i--)
        {
            ordem.Add(i);
        }

        foreach (var i in ordem)
        {
            if (lista.ItemContainerGenerator.ContainerFromIndex(i) is not DependencyObject recipiente)
            {
                continue;
            }

            var botao = Descendente<Button>(recipiente, "IrParaOMarcador") is { IsVisible: true } ir ? ir : Descendente<Button>(recipiente, "ExcluirOMarcador");
            if (botao is { IsVisible: true })
            {
                yield return botao;
            }
        }
    }

    private static T? Descendente<T>(DependencyObject raiz, string nome) where T : FrameworkElement
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = System.Windows.Media.VisualTreeHelper.GetChild(raiz, i);
            if (filho is T t && t.Name == nome)
            {
                return t;
            }

            if (Descendente<T>(filho, nome) is { } achado)
            {
                return achado;
            }
        }

        return null;
    }

    /// <summary>
    /// Foco por teclado numa linha do painel: o contorno ouro fica 2 px FORA do botao e o ScrollViewer o corta se a linha encostar na borda.
    /// O pedido de "ver este item" e refeito com 4 px de folga em volta (o ultimo item tem 8 px de respiro embaixo para isso valer ate o fim).
    /// </summary>
    private void AoPedirParaVerUmItem(object sender, RequestBringIntoViewEventArgs e)
    {
        if (_ampliandoOPedido || e.TargetObject is not FrameworkElement { ActualHeight: > 0 } alvo)
        {
            return;
        }

        _ampliandoOPedido = true;
        try
        {
            e.Handled = true;
            alvo.BringIntoView(new Rect(-FolgaDoFocoNaLista, -FolgaDoFocoNaLista, alvo.ActualWidth + 2 * FolgaDoFocoNaLista, alvo.ActualHeight + 2 * FolgaDoFocoNaLista));
        }
        finally
        {
            _ampliandoOPedido = false;
        }
    }

    private void AoDispensarOAviso(object sender, RoutedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.ErroDeMarcador = null;
        }
    }

    /// <summary>O titulo ocupa o que sobra entre o Voltar e a pagina/zoom, sem empurrar o grupo central para fora do lugar do design.</summary>
    private void LimitarOTitulo()
    {
        var emErro = Fase == FaseDaTela.Erro;
        var separador = Separador.Visibility == Visibility.Visible ? Separador.ActualWidth + Separador.Margin.Left + Separador.Margin.Right : 0;
        var usado = 32 + BotaoVoltar.ActualWidth + separador
            + (emErro ? 0 : PaginaEZoom.ActualWidth + LarguraDaReserva) + 2 * FolgaMinimaDaBarra;
        TituloEAutor.MaxWidth = Math.Max(120, ActualWidth - usado);
    }

    /// <summary>
    /// Tamanho da pagina-esqueleto: a conta do prototipo (<c>k = min((alturaUtil - 32) / 680, (larguraUtil - 80) / 520, 1,25)</c>) sobre a area
    /// da area da pagina (a que sobra ao lado do painel e acima da regua e do aviso).
    /// </summary>
    private void AjustarEsqueleto()
    {
        var k = EscalaDoEsqueleto(AreaDaPagina.ActualWidth, AreaDaPagina.ActualHeight);
        PaginaDoEsqueleto.Width = Math.Round(520 * k);
        PaginaDoEsqueleto.Height = Math.Round(680 * k);
    }

    internal static double EscalaDoEsqueleto(double larguraUtil, double alturaUtil)
    {
        if (larguraUtil <= 0 || alturaUtil <= 0)
        {
            return 1;
        }

        return Math.Max(0.1, Math.Min(Math.Min((alturaUtil - 32) / 680, (larguraUtil - 80) / 520), 1.25));
    }
}
