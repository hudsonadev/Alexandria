using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// Item da grade: um <see cref="ListBoxItem"/> que tambem sabe se esta pressionado (a capa vai a 92% enquanto o botao do mouse esta
/// para baixo sobre ela). Hover e foco vem dos gatilhos de IsMouseOver e IsKeyboardFocused do estilo.
/// </summary>
public sealed class CapaDaGrade : ListBoxItem
{
    public static readonly DependencyProperty EstaPressionadaProperty = DependencyProperty.Register(
        nameof(EstaPressionada), typeof(bool), typeof(CapaDaGrade), new PropertyMetadata(false));

    /// <summary>
    /// Largura da capa deste item (100 a 132 com a imagem da pagina; 120 desenhada), vinda do ViewModel. O painel a usa para a sombra de contato e o hover e o foco
    /// seguem a capa, nao a coluna de 132. Muda a imagem: so a madeira e redesenhada.
    /// </summary>
    public static readonly DependencyProperty LarguraDaCapaProperty = DependencyProperty.Register(
        nameof(LarguraDaCapa), typeof(double), typeof(CapaDaGrade),
        new PropertyMetadata(GeometriaDaEstante.LarguraDaCapaDesenhada, AoMudarALargura));

    // A sombra de contato e pintada pelo painel (nao por um filho): quando a largura da capa muda, ele redesenha.
    private static void AoMudarALargura(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        (System.Windows.Media.VisualTreeHelper.GetParent(d) as UIElement)?.InvalidateVisual();

    public double LarguraDaCapa
    {
        get => (double)GetValue(LarguraDaCapaProperty);
        set => SetValue(LarguraDaCapaProperty, value);
    }

    public bool EstaPressionada
    {
        get => (bool)GetValue(EstaPressionadaProperty);
        private set => SetValue(EstaPressionadaProperty, value);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        EstaPressionada = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        EstaPressionada = false;
        base.OnMouseLeftButtonUp(e);
    }

    // Sem captura do mouse: quem aperta e arrasta para fora nao abre o livro ao soltar (o clique so vale soltando sobre a capa).
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        EstaPressionada = false;
        base.OnMouseLeave(e);
    }
}
