using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// Propriedade anexada: o elemento recebe o foco do teclado assim que carrega. Os dialogos a usam no botao padrao
/// (a opcao menos destrutiva, FLUXO 5) ou no primeiro campo.
/// </summary>
public static class FocoInicial
{
    public static readonly DependencyProperty AtivoProperty = DependencyProperty.RegisterAttached(
        "Ativo", typeof(bool), typeof(FocoInicial), new PropertyMetadata(false, AoMudarAtivo));

    public static bool GetAtivo(DependencyObject objeto) => (bool)objeto.GetValue(AtivoProperty);

    public static void SetAtivo(DependencyObject objeto, bool valor) => objeto.SetValue(AtivoProperty, valor);

    private static void AoMudarAtivo(DependencyObject objeto, DependencyPropertyChangedEventArgs e)
    {
        if (objeto is not FrameworkElement elemento || e.NewValue is not true)
        {
            return;
        }

        if (elemento.IsLoaded)
        {
            Focar(elemento);
        }
        else
        {
            elemento.Loaded += AoCarregar;
        }
    }

    private static void AoCarregar(object sender, RoutedEventArgs e)
    {
        var elemento = (FrameworkElement)sender;
        elemento.Loaded -= AoCarregar;
        Focar(elemento);
    }

    private static void Focar(FrameworkElement elemento) =>
        elemento.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            Keyboard.Focus(elemento);
            if (elemento is System.Windows.Controls.TextBox caixa)
            {
                caixa.SelectAll();
            }
        });
}
