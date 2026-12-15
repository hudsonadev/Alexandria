using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Leitor;
using CommunityToolkit.Mvvm.Input;

namespace Alexandria.Desktop.Views;

/// <summary>
/// Painel de destaques e notas na LeitorView (E4-3, parte 2): secoes (abas), foco, teclado e anuncios. So apresentacao: as regras (criar,
/// salvar, excluir, ir para) sao do <see cref="LeitorViewModel"/>; aqui o que e da tela e o que fica em foco, qual aba aparece e a pergunta
/// "excluir destaque que tem nota?" (que o ViewModel deixa para a tela: <see cref="DestaqueDoPainel.ConfirmacaoDeExclusao"/>).
/// </summary>
public partial class LeitorView
{
    public static readonly DependencyProperty AbaAtualProperty = DependencyProperty.Register(
        nameof(AbaAtual), typeof(AbaDoPainel), typeof(LeitorView), new PropertyMetadata(AbaDoPainel.Marcadores));

    private Action? _cancelarEspera;
    private bool _restaurarFocoAposRemocao;

    /// <summary>A secao do painel que esta a vista (Marcadores, Destaques ou Notas).</summary>
    public AbaDoPainel AbaAtual
    {
        get => (AbaDoPainel)GetValue(AbaAtualProperty);
        private set => SetValue(AbaAtualProperty, value);
    }

    internal ICommand AnotarPeloTecladoCommand { get; private set; } = null!;

    internal ItemsControl ListaDeDestaquesDoPainel => ListaDeDestaques;

    internal ItemsControl ListaDeNotasDoPainel => ListaDeNotas;

    internal RadioButton BotaoDaAbaMarcadores => AbaMarcadores;

    internal RadioButton BotaoDaAbaDestaques => AbaDestaques;

    internal RadioButton BotaoDaAbaNotas => AbaNotas;

    internal Button BotaoDaNotaNestaPagina => BotaoNotaNestaPagina;

    internal Border FaixaDeAvisoDeAnotacao => AvisoDeAnotacaoFaixa;

    internal TextBlock TextoDaFaixaDeAnotacao => TextoDoAvisoDeAnotacao;

    internal FrameworkElement AvisoDoPdfSemTextoDoPainel => AvisoDoPdfSemTexto;

    internal FrameworkElement BlocoDoAvisoInformativo => AvisoInformativoDoPainelBloco;

    internal TextBlock TextoDoAvisoInformativoDoPainel => TextoDoAvisoInformativo;

    internal ScrollViewer RolagemDoPainelDeAnotacoes => RolagemDoPainel;

    /// <summary>"Marcadores 3 · Destaques 0 · Notas 0": o que as abas mostram agora (a de Destaques some em PDF so imagem).</summary>
    internal string TextoDasAbas => string.Join(
        " · ", new[] { (AbaMarcadores, TextoDaAbaMarcadores), (AbaDestaques, TextoDaAbaDestaques), (AbaNotas, TextoDaAbaNotas) }
            .Where(a => a.Item1.Visibility == Visibility.Visible).Select(a => a.Item2.Text));

    private void ConfigurarAnotacoes()
    {
        // Ctrl+J (Anotar): fora do WebView2 vale este KeyBinding; com o foco no viewer a tecla chega pelo protocolo ao ViewModel (um dono por tecla).
        AnotarPeloTecladoCommand = new RelayCommand(() => ComandoDoLeitorPeloTeclado(vm => vm.AnotarSelecaoCommand));
        InputBindings.Add(new KeyBinding(AnotarPeloTecladoCommand, Key.J, ModifierKeys.Control));
        Painel.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(AoClicarNoPainel));
        Painel.AddHandler(PreviewKeyDownEvent, new KeyEventHandler(AoTeclarNoPainel));
        Painel.AddHandler(PreviewMouseWheelEvent, new MouseWheelEventHandler(AoRolarComARoda));
        // Desfazer da exclusao de destaque (E7-5, A-05): pausa com o mouse ou o foco na linha, como o desfazer do marcador. O template nao tem code-behind, entao os eventos sobem ate o painel.
        Painel.AddHandler(PreviewMouseMoveEvent, new MouseEventHandler(AoMoverOMouseNoPainel));
        Painel.MouseLeave += (_, _) => AtualizarALinhaSobOMouse(null);
        Painel.AddHandler(GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(AoFocarNoPainel));
        Painel.AddHandler(LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(AoPerderOFocoNoPainel));
        // Saida recusada por nota nao salva (E7-5): painel aberto na nota, foco em "Copiar o texto".
    }

    private void LigarAnotacoes(LeitorViewModel vm)
    {
        vm.PainelDeveAbrirItem += AoPedirParaAbrirUmItem;
        vm.PinoClicado += AoClicarNoPino;
        vm.SaidaBloqueadaPelaNota += AoBloquearASaidaPelaNota;
        ((INotifyCollectionChanged)vm.Notas).CollectionChanged += AoMudarAsAnotacoes;
        ((INotifyCollectionChanged)vm.DestaquesNoPainel).CollectionChanged += AoMudarAsAnotacoes;
    }

    private void DesligarAnotacoes(LeitorViewModel vm)
    {
        vm.PainelDeveAbrirItem -= AoPedirParaAbrirUmItem;
        vm.PinoClicado -= AoClicarNoPino;
        vm.SaidaBloqueadaPelaNota -= AoBloquearASaidaPelaNota;
        ((INotifyCollectionChanged)vm.Notas).CollectionChanged -= AoMudarAsAnotacoes;
        ((INotifyCollectionChanged)vm.DestaquesNoPainel).CollectionChanged -= AoMudarAsAnotacoes;
        CancelarAEspera();
    }

    // ---------- abas ----------

    private void AoEscolherAba(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string marca } && Enum.TryParse<AbaDoPainel>(marca, out var aba))
        {
            AbaAtual = aba;
        }
    }

    private void SelecionarAba(AbaDoPainel aba)
    {
        if (aba == AbaDoPainel.Destaques && _vm?.PdfSemTexto == true)
        {
            aba = AbaDoPainel.Marcadores; // PDF so imagem nao tem Destaques
        }

        AbaAtual = aba;
        var botao = aba switch
        {
            AbaDoPainel.Destaques => AbaDestaques,
            AbaDoPainel.Notas => AbaNotas,
            _ => AbaMarcadores,
        };
        if (botao.IsChecked != true)
        {
            botao.IsChecked = true;
        }
    }

    /// <summary>Dicas das abas para o leitor de tela ("2 notas": concordancia de numero) e a aba que nao existe mais.</summary>
    private void AtualizarAsAbas()
    {
        if (_vm is null)
        {
            return;
        }

        AutomationProperties.SetHelpText(AbaMarcadores, TextosDoPainelDeAnotacoes.DescricaoDaAba(AbaDoPainel.Marcadores, _vm.ContagemDeMarcadores));
        AutomationProperties.SetHelpText(AbaDestaques, TextosDoPainelDeAnotacoes.DescricaoDaAba(AbaDoPainel.Destaques, _vm.ContagemDeDestaques));
        AutomationProperties.SetHelpText(AbaNotas, TextosDoPainelDeAnotacoes.DescricaoDaAba(AbaDoPainel.Notas, _vm.ContagemDeNotas));
        AutomationProperties.SetItemStatus(AbaMarcadores, string.Empty);
        ApoioDoVazioDeNotas.Text = _vm.PdfSemTexto ? TextosDoPainelDeAnotacoes.NotasVazioApoioSemTexto : TextosDoPainelDeAnotacoes.NotasVazioApoio;
        if (_vm.PdfSemTexto && AbaAtual == AbaDoPainel.Destaques)
        {
            SelecionarAba(AbaDoPainel.Marcadores);
        }
    }

    // ---------- painel aberto e foco ----------

    private void GarantirOPainelAberto()
    {
        AjustarOModoDoPainel();
        if (!PainelAberto && Fase != FaseDaTela.Erro)
        {
            AlternarOPainel(vindoDoViewer: Keyboard.FocusedElement is null);
        }
    }

    /// <summary>Reacao a "mostre este item": o clique no destaque do texto ou o pino de nota (vem do viewer).</summary>
    private void AoPedirParaAbrirUmItem(object? sender, ItemSolicitadoNoPainel pedido)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AoPedirParaAbrirUmItem(sender, pedido));
            return;
        }

        if (_vm is null || Fase == FaseDaTela.Erro)
        {
            return;
        }

        GarantirOPainelAberto();
        var nota = pedido.NotaId is { } notaId ? _vm.Notas.FirstOrDefault(n => n.Id == notaId) : null;
        if (pedido.Origem == OrigemDoItemSolicitado.Pino && nota is not null)
        {
            SelecionarAba(AbaDoPainel.Notas);
            FocarNoItem(ListaDeNotas, nota, nota.EmEdicao ? "CampoDaNota" : "IrParaANota");
            return;
        }

        var destaque = _vm.DestaquesNoPainel.FirstOrDefault(d => d.Id == pedido.DestaqueId);
        if (destaque is null)
        {
            return;
        }

        SelecionarAba(AbaDoPainel.Destaques);
        FocarNoItem(ListaDeDestaques, destaque, "IrParaODestaque");
    }

    private void AoClicarNoPino(object? sender, Guid destaqueId)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AoClicarNoPino(sender, destaqueId));
            return;
        }

        if (_vm is null || Fase == FaseDaTela.Erro || !_vm.Notas.Any(n => n.DestaqueId == destaqueId))
        {
            return;
        }

        GarantirOPainelAberto();
        SelecionarAba(AbaDoPainel.Notas);
    }

    /// <summary>Uma nota abriu para editar (criada agora, pino, "Editar"): o painel aparece na aba Notas e o foco vai para o campo.</summary>
    private void AoAbrirAEdicaoDeUmaNota(NotaDoPainel nota)
    {
        if (Fase == FaseDaTela.Erro)
        {
            return;
        }

        GarantirOPainelAberto();
        SelecionarAba(AbaDoPainel.Notas);
        FocarNoItem(ListaDeNotas, nota, "CampoDaNota");
    }

    /// <summary>Saida (ou troca de nota) recusada: o painel abre na aba Notas, rola ate a nota e o foco vai para "Copiar o texto" (ou, depois de "Voltar a nota" da janela de fechar, para o campo).</summary>
    private void AoBloquearASaidaPelaNota(object? sender, PedidoDeNotaNaoSalva pedido)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AoBloquearASaidaPelaNota(sender, pedido));
            return;
        }

        if (_vm is null || Fase == FaseDaTela.Erro)
        {
            return;
        }

        GarantirOPainelAberto();
        SelecionarAba(AbaDoPainel.Notas);
        FocarNoItem(ListaDeNotas, pedido.Nota, pedido.FocarNoCopiar ? "CopiarOTextoDaNota" : "CampoDaNota");
    }

    // ---------- desfazer da exclusao de destaque: pausa ----------

    private DestaqueDoPainel? _destaqueSobOMouse;

    private static DestaqueDoPainel? DestaqueDaLinhaDeDesfazer(object? origem)
    {
        for (var atual = origem as DependencyObject; atual is not null; atual = PaiNaArvore(atual))
        {
            if (atual is FrameworkElement { Name: "LinhaDeDesfazerDoDestaque", DataContext: DestaqueDoPainel destaque })
            {
                return destaque;
            }
        }

        return null;
    }

    /// <summary>
    /// O pai na arvore visual; para elementos de conteudo (um <see cref="System.Windows.Documents.Run"/> dentro de um TextBlock, por exemplo, que e o
    /// OriginalSource quando o mouse esta sobre texto) a arvore logica, porque <see cref="VisualTreeHelper.GetParent"/> lanca para quem nao e Visual.
    /// </summary>
    private static DependencyObject? PaiNaArvore(DependencyObject elemento) =>
        elemento is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(elemento) : LogicalTreeHelper.GetParent(elemento);

    private void AoMoverOMouseNoPainel(object sender, MouseEventArgs e) => AtualizarALinhaSobOMouse(DestaqueDaLinhaDeDesfazer(e.OriginalSource));

    private void AtualizarALinhaSobOMouse(DestaqueDoPainel? agora)
    {
        if (ReferenceEquals(agora, _destaqueSobOMouse))
        {
            return;
        }

        var antes = _destaqueSobOMouse;
        _destaqueSobOMouse = agora;
        if (antes is not null && !ReferenceEquals(antes, _destaqueComFocoNoDesfazer))
        {
            _vm?.RetomarDesfazerDeDestaque(antes);
        }

        if (agora is not null)
        {
            _vm?.PausarDesfazerDeDestaque(agora);
        }
    }

    private DestaqueDoPainel? _destaqueComFocoNoDesfazer;

    private void AoFocarNoPainel(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.OriginalSource is Button { Name: "BotaoDesfazerODestaque", DataContext: DestaqueDoPainel destaque })
        {
            _destaqueComFocoNoDesfazer = destaque;
            _restaurarFocoAposRemocao = true; // se a linha acabar com o foco nela: proximo item, senao o anterior, senao a aba
            _vm?.PausarDesfazerDeDestaque(destaque);
        }
    }

    private void AoPerderOFocoNoPainel(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.OriginalSource is not Button { Name: "BotaoDesfazerODestaque", DataContext: DestaqueDoPainel destaque })
        {
            return;
        }

        if (e.NewFocus is null)
        {
            return; // a linha pode estar saindo da arvore; o foco volta pela remocao do item
        }

        _destaqueComFocoNoDesfazer = null;
        _restaurarFocoAposRemocao = false;
        if (!ReferenceEquals(destaque, _destaqueSobOMouse))
        {
            _vm?.RetomarDesfazerDeDestaque(destaque);
        }
    }

    /// <summary>Rola ate o item e poe o foco no elemento de nome <paramref name="nome"/> dele, depois do proximo layout.</summary>
    private void FocarNoItem(ItemsControl lista, object item, string nome)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!Painel.IsVisible)
            {
                return;
            }

            Painel.UpdateLayout();
            if (lista.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement recipiente)
            {
                return;
            }

            recipiente.BringIntoView();
            if (Descendente<FrameworkElement>(recipiente, nome) is { IsVisible: true, Focusable: true } alvo)
            {
                alvo.Focus();
                Keyboard.Focus(alvo);
                if (alvo is TextBox campo)
                {
                    campo.CaretIndex = campo.Text.Length;
                }
            }
        });
    }

    // ---------- cliques nos itens ----------

    private void AoClicarNoPainel(object sender, RoutedEventArgs e)
    {
        if (_vm is null || e.OriginalSource is not Button botao)
        {
            return;
        }

        switch (botao.Name)
        {
            case "ExcluirODestaque" when botao.DataContext is DestaqueDoPainel destaque:
                ExcluirODestaque(botao, destaque);
                break;
            case "ManterODestaque" when botao.DataContext is DestaqueDoPainel destaque:
                MostrarAConfirmacaoDoDestaque(botao, false);
                FocarNoItem(ListaDeDestaques, destaque, "ExcluirODestaque");
                break;
            case "ConfirmarExclusaoDoDestaque" when botao.DataContext is DestaqueDoPainel:
                _restaurarFocoAposRemocao = botao.IsKeyboardFocused;
                MostrarAConfirmacaoDoDestaque(botao, false);
                break;
            case "AbrirANotaDoDestaque" when botao.DataContext is DestaqueDoPainel { NotaId: { } notaId }:
                _ = ExecutarAsync(() => AbrirANotaDoDestaqueAsync(notaId));
                break;
            case "ExcluirANota" when botao.DataContext is NotaDoPainel nota:
                EsperarPor(nota, nameof(NotaDoPainel.PedindoExclusao), () => nota.PedindoExclusao, () => FocarNoItem(ListaDeNotas, nota, "ManterANota"));
                break;
            case "ManterANota" when botao.DataContext is NotaDoPainel nota:
                EsperarPor(nota, nameof(NotaDoPainel.PedindoExclusao), () => !nota.PedindoExclusao, () => FocarNoItem(ListaDeNotas, nota, nota.EmEdicao ? "ExcluirANota" : "EditarANota"));
                break;
            case "DescartarOTexto" when botao.DataContext is NotaDoPainel nota:
                EsperarPor(nota, nameof(NotaDoPainel.PedindoDescarte), () => nota.PedindoDescarte, () => FocarNoItem(ListaDeNotas, nota, "ManterOTextoDaNota"));
                break;
            case "ManterOTextoDaNota" when botao.DataContext is NotaDoPainel nota:
                EsperarPor(nota, nameof(NotaDoPainel.PedindoDescarte), () => !nota.PedindoDescarte, () => FocarNoItem(ListaDeNotas, nota, "DescartarOTexto"));
                break;
            case "ConfirmarDescarteDaNota" when botao.DataContext is NotaDoPainel nota:
                // descartado o texto, a nota volta a Salvo: o foco vai para "Pronto"
                EsperarPor(nota, nameof(NotaDoPainel.PedindoDescarte), () => !nota.PedindoDescarte, () => FocarNoItem(ListaDeNotas, nota, "BotaoPronto"));
                break;
            case "BotaoDesfazerODestaque" when botao.DataContext is DestaqueDoPainel destaque:
                _restaurarFocoAposRemocao = false;
                if (botao.IsKeyboardFocused)
                {
                    EsperarPor(destaque, nameof(DestaqueDoPainel.ExclusaoRecente), () => !destaque.ExclusaoRecente, () => FocarNoItem(ListaDeDestaques, destaque, "IrParaODestaque"));
                }

                break;
            case "ConfirmarExclusaoDaNota" when botao.DataContext is NotaDoPainel:
                _restaurarFocoAposRemocao = botao.IsKeyboardFocused;
                break;
            case "BotaoPronto" when botao.DataContext is NotaDoPainel nota:
                EsperarPor(nota, nameof(NotaDoPainel.EmEdicao), () => !nota.EmEdicao, () => FocarDepoisDoPronto(nota));
                break;
            case "BotaoDispensarAvisoInformativo":
                // o foco nao fica num botao que vai sumir
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocarNaAbaAtual());
                break;
        }
    }

    private void ExcluirODestaque(Button botao, DestaqueDoPainel destaque)
    {
        if (destaque.TemNota)
        {
            // A nota nao se perde (vira nota de pagina): pergunta ANTES, na linha, com o foco em "Manter".
            MostrarAConfirmacaoDoDestaque(botao, true);
            FocarNoItem(ListaDeDestaques, destaque, "ManterODestaque");
            return;
        }

        _restaurarFocoAposRemocao = botao.IsKeyboardFocused;
        if (botao.IsKeyboardFocused)
        {
            // Com desfazer a linha NAO some: vira "Destaque excluido · Desfazer" e o foco vai para Desfazer (sem desfazer ela some e vale o foco depois de remover).
            EsperarPor(destaque, nameof(DestaqueDoPainel.ExclusaoRecente), () => destaque.ExclusaoRecente, () => FocarNoItem(ListaDeDestaques, destaque, "BotaoDesfazerODestaque"));
        }

        if (_vm!.ExcluirDestaqueDoPainelCommand.CanExecute(destaque))
        {
            _vm.ExcluirDestaqueDoPainelCommand.Execute(destaque);
        }
    }

    private static void MostrarAConfirmacaoDoDestaque(DependencyObject dentroDaLinha, bool mostrar)
    {
        for (DependencyObject? atual = dentroDaLinha; atual is not null; atual = VisualTreeHelper.GetParent(atual))
        {
            if (atual is FrameworkElement { Name: "Raiz" } raiz)
            {
                EstadoDaLinha.SetConfirmandoExclusao(raiz, mostrar);
                return;
            }
        }
    }

    private async Task AbrirANotaDoDestaqueAsync(Guid notaId)
    {
        if (_vm?.Notas.FirstOrDefault(n => n.Id == notaId) is not { } nota)
        {
            return;
        }

        await _vm.EditarNotaCommand.ExecuteAsync(nota).ConfigureAwait(true);
        if (nota.EmEdicao)
        {
            AoAbrirAEdicaoDeUmaNota(nota);
        }
    }

    private void FocarDepoisDoPronto(NotaDoPainel nota)
    {
        if (_vm is not null && _vm.Notas.Contains(nota))
        {
            FocarNoItem(ListaDeNotas, nota, "EditarANota");
        }
        else
        {
            FocarNaAbaAtual(); // nota nova que ficou vazia foi descartada
        }
    }

    private void FocarNaAbaAtual()
    {
        var aba = AbaAtual switch
        {
            AbaDoPainel.Destaques => AbaDestaques,
            AbaDoPainel.Notas => AbaNotas,
            _ => AbaMarcadores,
        };
        if (aba.IsVisible)
        {
            aba.Focus();
        }
    }

    // ---------- teclado dentro do painel ----------

    /// <summary>Esc na pergunta "Excluir ...?" mantem (nao sobe ao Esc da tela, que voltaria a Estante).</summary>
    private void AoTeclarNoPainel(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || _vm is null || Keyboard.FocusedElement is not FrameworkElement focado)
        {
            return;
        }

        switch (focado.DataContext)
        {
            case DestaqueDoPainel destaque when EstaConfirmandoAExclusao(focado):
                e.Handled = true;
                MostrarAConfirmacaoDoDestaque(focado, false);
                FocarNoItem(ListaDeDestaques, destaque, "ExcluirODestaque");
                break;
            case NotaDoPainel { PedindoDescarte: true } nota:
                e.Handled = true;
                EsperarPor(nota, nameof(NotaDoPainel.PedindoDescarte), () => !nota.PedindoDescarte, () => FocarNoItem(ListaDeNotas, nota, "DescartarOTexto"));
                _vm.ManterTextoCommand.Execute(nota);
                break;
            case NotaDoPainel { PedindoExclusao: true } nota:
                e.Handled = true;
                EsperarPor(nota, nameof(NotaDoPainel.PedindoExclusao), () => !nota.PedindoExclusao, () => FocarNoItem(ListaDeNotas, nota, nota.EmEdicao ? "ExcluirANota" : "EditarANota"));
                _vm.ManterNotaCommand.Execute(nota);
                break;
        }
    }

    private static bool EstaConfirmandoAExclusao(FrameworkElement dentroDaLinha)
    {
        for (DependencyObject? atual = dentroDaLinha; atual is not null; atual = VisualTreeHelper.GetParent(atual))
        {
            if (atual is FrameworkElement { Name: "Raiz" } raiz)
            {
                return EstadoDaLinha.GetConfirmandoExclusao(raiz);
            }
        }

        return false;
    }

    /// <summary>A roda sobre um campo de nota que nao tem mais o que rolar passa para a lista (senao o campo "engole" a roda).</summary>
    private void AoRolarComARoda(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || e.OriginalSource is not DependencyObject origem)
        {
            return;
        }

        TextBox? campo = null;
        for (var atual = origem; atual is not null; atual = PaiNaArvore(atual))
        {
            if (atual is TextBox { Name: "CampoDaNota" } t)
            {
                campo = t;
                break;
            }
        }

        if (campo?.Template.FindName("PART_ContentHost", campo) is not ScrollViewer interna)
        {
            return;
        }

        var noLimite = e.Delta < 0 ? interna.VerticalOffset >= interna.ScrollableHeight - 0.5 : interna.VerticalOffset <= 0.5;
        if (noLimite)
        {
            e.Handled = true;
            RolagemDoPainel.ScrollToVerticalOffset(RolagemDoPainel.VerticalOffset - e.Delta);
        }
    }

    // ---------- foco depois de remover ----------

    private void AoMudarAsAnotacoes(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Remove || !_restaurarFocoAposRemocao || _vm is null)
        {
            return;
        }

        _restaurarFocoAposRemocao = false;
        var indice = e.OldStartingIndex;
        var ehNota = ReferenceEquals(sender, _vm.Notas);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_vm is null || (Keyboard.FocusedElement is DependencyObject focado && Painel.IsAncestorOf(focado)))
            {
                return; // o foco ja esta em outro lugar do painel
            }

            Painel.UpdateLayout();
            var lista = ehNota ? ListaDeNotas : ListaDeDestaques;
            var quantos = ehNota ? _vm.Notas.Count : _vm.DestaquesNoPainel.Count;
            var nome = ehNota ? "IrParaANota" : "IrParaODestaque";
            foreach (var i in OrdemDeVizinhos(indice, quantos))
            {
                if (lista.ItemContainerGenerator.ContainerFromIndex(i) is DependencyObject recipiente
                    && Descendente<Button>(recipiente, nome) is { IsVisible: true } alvo && alvo.Focus())
                {
                    return;
                }
            }

            FocarNaAbaAtual();
        });
    }

    private static IEnumerable<int> OrdemDeVizinhos(int indice, int quantos)
    {
        for (var i = indice; i < quantos; i++)
        {
            yield return i;
        }

        for (var i = Math.Min(indice, quantos) - 1; i >= 0; i--)
        {
            yield return i;
        }
    }

    // ---------- espera por uma mudanca do item (para devolver o foco) ----------

    private void CancelarAEspera()
    {
        _cancelarEspera?.Invoke();
        _cancelarEspera = null;
    }

    /// <summary>Quando a propriedade do item chegar ao esperado, roda a acao uma vez (no proximo layout). Um novo pedido cancela o anterior.</summary>
    private void EsperarPor(INotifyPropertyChanged item, string propriedade, Func<bool> condicao, Action acao)
    {
        CancelarAEspera();
        PropertyChangedEventHandler? ouvir = null;
        ouvir = (_, e) =>
        {
            if (e.PropertyName != propriedade || !condicao())
            {
                return;
            }

            CancelarAEspera();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, acao);
        };
        item.PropertyChanged += ouvir;
        _cancelarEspera = () => item.PropertyChanged -= ouvir;
    }

    // ---------- faixas ----------

    private void AoDispensarOAvisoDeAnotacao(object sender, RoutedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.ErroDeAnotacao = null;
            _vm.AvisoDeAnotacao = null;
        }
    }

    /// <summary>Reage as propriedades do ViewModel que so as anotacoes usam (chamado de <c>AoMudarOViewModel</c>).</summary>
    private void AoMudarOViewModelDeAnotacoes(string? propriedade)
    {
        if (_vm is null)
        {
            return;
        }

        switch (propriedade)
        {
            case nameof(LeitorViewModel.NotaEmEdicao) when _vm.NotaEmEdicao is { } nota:
                AoAbrirAEdicaoDeUmaNota(nota);
                break;
            case nameof(LeitorViewModel.AvisoInformativoDoPainel) when _vm.AvisoInformativoDoPainel is not null:
                AnunciarONaRegiaoViva(TextoDoAvisoInformativo);
                break;
            case nameof(LeitorViewModel.AvisoDeAnotacao) when _vm.AvisoDeAnotacao is not null:
                AnunciarONaRegiaoViva(TextoDoAvisoDeAnotacao);
                break;
        }
    }

    private static void AnunciarONaRegiaoViva(UIElement elemento)
    {
        if (UIElementAutomationPeer.CreatePeerForElement(elemento) is { } par)
        {
            par.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
