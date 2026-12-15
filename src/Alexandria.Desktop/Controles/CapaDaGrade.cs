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
