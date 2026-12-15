using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Domain;

namespace Alexandria.Desktop.Views;

/// <summary>
/// Code-behind so de apresentacao: foco, menu de ordenacao, arrastar e soltar e o que o XAML nao expressa.
/// Nenhuma regra de negocio aqui; tudo passa pelos comandos do <see cref="EstanteViewModel"/>.
/// </summary>
public partial class EstanteView : UserControl
{
    /// <summary>Largura abaixo da qual a barra encurta os rotulos (design: abaixo de 1200 px).</summary>
    public const double LarguraDaBarraCompacta = 1200;

    public static readonly DependencyProperty BarraCompactaProperty = DependencyProperty.Register(
        nameof(BarraCompacta), typeof(bool), typeof(EstanteView), new PropertyMetadata(false));

    public static readonly DependencyProperty ArrasteBloqueadoProperty = DependencyProperty.Register(
        nameof(ArrasteBloqueado), typeof(bool), typeof(EstanteView), new PropertyMetadata(false));

    public static readonly DependencyProperty EstaArrastandoProperty = DependencyProperty.Register(
        nameof(EstaArrastando), typeof(bool), typeof(EstanteView), new PropertyMetadata(false));

    internal GradeDeLivros GradeDeTeste => Grade;

    private EstanteViewModel? _vm;
    private bool _carregou;

    public EstanteView()
    {
        InitializeComponent();
        DataContextChanged += AoMudarODataContext;
        Loaded += AoCarregar;
        Unloaded += AoDescarregar;
        SizeChanged += (_, e) => BarraCompacta = e.NewSize.Width < LarguraDaBarraCompacta;
    }

    public bool BarraCompacta
    {
        get => (bool)GetValue(BarraCompactaProperty);
        private set => SetValue(BarraCompactaProperty, value);
    }

    /// <summary>Arrastando PDF durante um backup: o veu de "Espere o backup terminar" aparece e o soltar e recusado.</summary>
    public bool ArrasteBloqueado
    {
        get => (bool)GetValue(ArrasteBloqueadoProperty);
        private set => SetValue(ArrasteBloqueadoProperty, value);
    }

    public bool EstaArrastando
    {
        get => (bool)GetValue(EstaArrastandoProperty);
        private set => SetValue(EstaArrastandoProperty, value);
    }

    private void AoMudarODataContext(object sender, DependencyPropertyChangedEventArgs e)
    {
        Desligar();
        _vm = e.NewValue as EstanteViewModel;
        if (_vm is not null && IsLoaded)
        {
            Ligar();
        }
    }

    private void AoCarregar(object sender, RoutedEventArgs e)
    {
        if (_vm is null)
        {
            return;
        }

        Ligar();
        if (!_carregou)
        {
            _carregou = true;
            _vm.CarregarCommand.Execute(null);
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Focus());
    }

    private void AoDescarregar(object sender, RoutedEventArgs e) => Desligar();

    private void Ligar()
    {
        if (_vm is null)
        {
            return;
        }

        Desligar();
        _vm.FocoNaBuscaSolicitado += AoPedirFocoNaBusca;
        _vm.FocoNoLivroSolicitado += AoPedirFocoNoLivro;
        _vm.Dialogos.PropertyChanged += AoMudarODialogo;
        Grade.AcaoIndisponivelSolicitada += AoAcaoIndisponivel;
    }

    private void Desligar()
    {
        if (_vm is null)
        {
            return;
        }

        _vm.FocoNaBuscaSolicitado -= AoPedirFocoNaBusca;
        _vm.FocoNoLivroSolicitado -= AoPedirFocoNoLivro;
        _vm.Dialogos.PropertyChanged -= AoMudarODialogo;
        Grade.AcaoIndisponivelSolicitada -= AoAcaoIndisponivel;
    }

    /// <summary>Del numa capa durante um backup: o leitor de tela ouve "Remover indisponivel ate o backup terminar" (Polite, so no gesto).</summary>
    private void AoAcaoIndisponivel(object? sender, Key tecla)
    {
        var texto = _vm?.AnuncioDeRemocaoIndisponivel;
        if (texto is null)
        {
            return;
        }

        AnuncioDeAcaoIndisponivel.Text = tecla == Key.Delete ? texto : texto.Replace("Remover", "Editar");
        if (UIElementAutomationPeer.FromElement(AnuncioDeAcaoIndisponivel) is { } peer)
        {
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    private void AoPedirFocoNaBusca(object? sender, EventArgs e)
    {
        CaixaDeBusca.Focus();
        CaixaDeBusca.SelectAll();
    }

    private void AoPedirFocoNoLivro(object? sender, LivroId id)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_vm is null)
            {
                return;
            }

            for (var i = 0; i < _vm.Livros.Count; i++)
            {
                if (_vm.Livros[i].Id == id)
                {
                    Grade.FocarItem(i);
                    return;
                }
            }
        });
    }

    private IInputElement? _focoAnterior;

    /// <summary>Ao fechar um dialogo, devolve o foco a quem o tinha (gosto.md: foco volta ao que abriu).</summary>
    private void AoMudarODialogo(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FilaDeDialogos.TemDialogo) || _vm is null)
        {
            return;
        }

        if (_vm.Dialogos.TemDialogo)
        {
            _focoAnterior ??= Keyboard.FocusedElement;
            return;
        }

        var alvo = _focoAnterior;
        _focoAnterior = null;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (alvo is UIElement { IsVisible: true } elemento && elemento.Focusable)
            {
                elemento.Focus();
            }
            else
            {
                Focus();
            }
        });
    }

    private void AoSoltarOCliqueNoLivro(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: LivroItemViewModel { EhLivro: true } livro }
            && livro.AbrirCommand.CanExecute(null))
        {
            livro.AbrirCommand.Execute(null);
        }
    }

    private void AoClicarEmOrdenar(object sender, RoutedEventArgs e)
    {
        if (_vm is null || sender is not Button botao)
        {
            return;
        }

        var menu = new ContextMenu
        {
            Style = (Style)FindResource("MenuDoLivro"),
            PlacementTarget = botao,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            MinWidth = 220,
        };
        foreach (var opcao in _vm.OpcoesDeOrdenacao)
        {
            var item = new MenuItem
            {
                Header = opcao.Rotulo,
                IsChecked = opcao == _vm.Ordenacao,
                Style = (Style)FindResource("ItemDeMenu"),
                Command = _vm.DefinirOrdenacaoCommand,
                CommandParameter = opcao,
            };
            AutomationProperties.SetName(item, opcao.Rotulo);
            menu.Items.Add(item);
        }

        menu.Closed += (_, _) => botao.Focus();
        menu.IsOpen = true;
    }

    /// <summary>
    /// O menu "…" (E6-5): Fazer backup, Restaurar backup… e Abrir pasta da biblioteca, montado a cada abertura a partir do
    /// <see cref="BackupDaEstanteViewModel.CriarMenu"/> (pasta lembrada, ultimo backup e motivo de indisponibilidade mudam).
    /// </summary>
    internal ContextMenu CriarMenuDeMaisOpcoes(UIElement alvo)
    {
        var menu = new ContextMenu
        {
            Style = (Style)FindResource("MenuDoLivro"),
            PlacementTarget = alvo,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            HorizontalOffset = -268,
            MinWidth = 300,
            MaxWidth = 300,
        };
        AutomationProperties.SetName(menu, "Mais opções");
        var modelo = _vm?.Backup?.CriarMenu();
        if (modelo is null)
        {
            return menu;
        }

        for (var i = 0; i < modelo.Itens.Count; i++)
        {
            var dado = modelo.Itens[i];
            var item = new MenuItem
            {
                Header = dado.Rotulo,
                Tag = dado.Subtitulo,
                IsEnabled = dado.Habilitado,
                Style = (Style)FindResource("ItemDeMenuDeBackup"),
                Command = dado.Comando,
                ToolTip = dado.Dica,
            };
            AutomationProperties.SetName(item, dado.NomeAcessivel);
            if (dado.Subtitulo is not null)
            {
                AutomationProperties.SetHelpText(item, dado.Subtitulo);
            }

            menu.Items.Add(item);
            if (i == modelo.Itens.Count - 2)
            {
                menu.Items.Add(new Separator());
            }
        }

        menu.Items.Add(new Separator());
        var meta = new MenuItem { Header = modelo.LinhaMeta, Style = (Style)FindResource("LinhaDeMotivoDoMenu") };
        AutomationProperties.SetName(meta, modelo.LinhaMeta);
        menu.Items.Add(meta);
        return menu;
    }

    private void AoClicarEmMaisOpcoes(object sender, RoutedEventArgs e)
    {
        if (sender is not Button botao)
        {
            return;
        }

        var menu = CriarMenuDeMaisOpcoes(botao);
        menu.Closed += (_, _) => botao.Focus();
        menu.IsOpen = true;
    }

    protected override void OnDragEnter(DragEventArgs e) => AtualizarArraste(e);

    protected override void OnDragOver(DragEventArgs e) => AtualizarArraste(e);

    protected override void OnDragLeave(DragEventArgs e)
    {
        EstaArrastando = false;
        ArrasteBloqueado = false;
        AtualizarSolteParaImportar();
        base.OnDragLeave(e);
    }

    protected override void OnDrop(DragEventArgs e)
    {
        EstaArrastando = false;
        ArrasteBloqueado = false;
        AtualizarSolteParaImportar();
        if (_vm is { BloqueadoPorBackup: true })
        {
            e.Handled = true; // o veu ja avisou; nada entra durante o backup
            return;
        }

        if (_vm is not null && e.Data.GetData(DataFormats.FileDrop) is string[] caminhos && caminhos.Length > 0)
        {
            e.Handled = true;
            _vm.ImportarCaminhosCommand.Execute(caminhos);
        }
    }

    private void AtualizarArraste(DragEventArgs e)
    {
        e.Effects = ResolverArraste(e.Data.GetDataPresent(DataFormats.FileDrop));
        e.Handled = true;
    }

    /// <summary>
    /// Decide o que o arrastar de arquivos sobre a estante faz: copiar (veu "Solte para importar"), recusar durante um backup ou uma
    /// restauracao (veu "Espere o backup terminar para importar", cursor de proibido) ou ignorar (importacao em andamento, ou nao sao arquivos).
    /// </summary>
    internal DragDropEffects ResolverArraste(bool sinaArquivos)
    {
        var temArquivos = sinaArquivos && _vm is { ImportacaoEmAndamento: false };
        var bloqueado = temArquivos && _vm is { BloqueadoPorBackup: true };
        temArquivos &= !bloqueado;
        EstaArrastando = temArquivos;
        ArrasteBloqueado = bloqueado;
        AtualizarSolteParaImportar();
        return temArquivos ? DragDropEffects.Copy : DragDropEffects.None;
    }

    /// <summary>O veu "Solte para importar" so aparece sobre a estante com livros; na vazia o alvo tracejado ja vira ouro.</summary>
    internal void SolteParaImportarParaTeste() => AtualizarSolteParaImportar();

    private void AtualizarSolteParaImportar()
    {
        SolteParaImportar.Visibility = EstaArrastando && _vm is { MostrarGrade: true } ? Visibility.Visible : Visibility.Collapsed;
        ArrasteBloqueadoVeu.Visibility = ArrasteBloqueado ? Visibility.Visible : Visibility.Collapsed;
    }
}
