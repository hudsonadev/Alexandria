using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// Lista de capas da Estante. Teclado (FLUXO 6): setas navegam entre as capas (esquerda e direita uma, cima e baixo uma fileira),
/// Home e End vao as pontas, Enter abre, F2 edita, Del remove. As acoes saem dos itens (<see cref="Estante.IAcoesDoLivro"/>).
/// </summary>
public sealed class GradeDeLivros : ListBox
{
    /// <summary>x da primeira capa (100 com moldura, 32 no compacto); o painel publica, o cabecalho da lista alinha por ele.</summary>
    public static readonly DependencyProperty XDaPrimeiraCapaProperty = DependencyProperty.Register(
        nameof(XDaPrimeiraCapa), typeof(double), typeof(GradeDeLivros), new PropertyMetadata(32.0));

    public double XDaPrimeiraCapa
    {
        get => (double)GetValue(XDaPrimeiraCapaProperty);
        set => SetValue(XDaPrimeiraCapaProperty, value);
    }

    /// <summary>
    /// Del (ou F2) numa capa cuja acao esta indisponivel por backup em andamento: nada acontece e a tela anuncia o motivo ao leitor de tela
    /// (Polite). O argumento e a tecla pressionada.
    /// </summary>
    public event EventHandler<Key>? AcaoIndisponivelSolicitada;

    public GradeDeLivros()
    {
        // Quem chega a uma capa pelo Tab (ou pela automacao) tambem a seleciona: Enter, F2 e Del agem sobre a capa focada.
        AddHandler(GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(AoReceberFoco));
    }

    private void AoReceberFoco(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.OriginalSource is ListBoxItem item && ItemContainerGenerator.IndexFromContainer(item) is var indice and >= 0)
        {
            SelectedIndex = indice;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Handled || Items.Count == 0)
        {
            base.OnKeyDown(e);
            return;
        }

        var colunas = ColunasAtuais();
        var atual = Math.Max(0, SelectedIndex);
        switch (e.Key)
        {
            case Key.Right:
                Mover(atual + 1);
                break;
            case Key.Left:
                Mover(atual - 1);
                break;
            case Key.Down:
                Mover(atual + colunas);
                break;
            case Key.Up:
                Mover(atual - colunas);
                break;
            case Key.Home:
                Mover(0);
                break;
            case Key.End:
                Mover(Items.Count - 1);
                break;
            case Key.Enter or Key.Return:
                Executar(a => a.AbrirCommand);
                break;
            case Key.F2:
                Executar(a => a.EditarCommand, Key.F2);
                break;
            case Key.Delete:
                Executar(a => a.RemoverCommand, Key.Delete);
                break;
            default:
                base.OnKeyDown(e);
                return;
        }

        e.Handled = true;
    }

    private int ColunasAtuais() => ItemsHost() is PainelDePrateleira painel ? painel.Colunas : 1;

    private Panel? ItemsHost() => FindItemsHost(this);

    private static Panel? FindItemsHost(DependencyObject raiz)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = System.Windows.Media.VisualTreeHelper.GetChild(raiz, i);
            if (filho is PainelDePrateleira painel)
            {
                return painel;
            }

            if (FindItemsHost(filho) is { } achado)
            {
                return achado;
            }
        }

        return null;
    }

    private void Mover(int indice)
    {
        indice = Math.Clamp(indice, 0, Items.Count - 1);
        SelectedIndex = indice;
        FocarItem(indice);
    }

    /// <summary>Poe o livro a vista e leva o foco do teclado a ele.</summary>
    public void FocarItem(int indice)
    {
        if (indice < 0 || indice >= Items.Count)
        {
            return;
        }

        SelectedIndex = indice;
        ScrollIntoView(Items[indice]);
        if (ItemContainerGenerator.ContainerFromIndex(indice) is ListBoxItem container)
        {
            container.Focus();
        }
        else
        {
            UpdateLayout();
            (ItemContainerGenerator.ContainerFromIndex(indice) as ListBoxItem)?.Focus();
        }
    }

    private void Executar(Func<Estante.IAcoesDoLivro, ICommand> comando, Key? tecla = null)
    {
        if (SelectedItem is Estante.IAcoesDoLivro { EhLivro: true } acoes && comando(acoes) is { } c)
        {
            if (c.CanExecute(null))
            {
                c.Execute(null);
            }
            else if (tecla is { } t && acoes.MotivoDoBloqueio is not null)
            {
                AcaoIndisponivelSolicitada?.Invoke(this, t);
            }
        }
    }

    protected override DependencyObject GetContainerForItemOverride() => new CapaDaGrade();

    protected override bool IsItemItsOwnContainerOverride(object item) => item is CapaDaGrade;
}
