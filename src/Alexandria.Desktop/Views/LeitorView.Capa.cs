using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Alexandria.Desktop.Leitor;
using Microsoft.Web.WebView2.Wpf;

namespace Alexandria.Desktop.Views;

/// <summary>
/// "Usar esta pagina como capa" na tela do Leitor (1.1.0): abre o menu da pagina no ponto que o viewer informou e posiciona o aviso depois da escolha. So apresentacao: o pedido, o
/// texto do item, o estado "ja e a capa", a gravacao e o aviso de 6 s sao do <see cref="LeitorViewModel"/>.
/// </summary>
public partial class LeitorView
{
    /// <summary>Distancia do aviso da capa ate a borda direita da area da pagina e acima da regua (CAPA-DO-LIVRO 5.2).</summary>
    internal const double MargemDoAvisoDaCapa = 24;

    internal ContextMenu MenuDaPaginaDoLeitor => MenuDaPagina;

    internal Popup AvisoDaCapaDoLeitor => AvisoDaCapaPopup;

    internal Border BlocoDoAvisoDaCapa => AvisoDaCapa;

    private void LigarACapa(LeitorViewModel vm)
    {
        vm.MenuDaPaginaSolicitado += AoSolicitarOMenuDaPagina;
        MenuDaPagina.DataContext = vm;
        AvisoDaCapaPopup.CustomPopupPlacementCallback = PosicaoDoAvisoDaCapa;
        MenuDaPagina.Closed -= AoFecharOMenuDaPagina;
        MenuDaPagina.Closed += AoFecharOMenuDaPagina;
    }

    private void DesligarACapa(LeitorViewModel vm)
    {
        vm.MenuDaPaginaSolicitado -= AoSolicitarOMenuDaPagina;
        MenuDaPagina.IsOpen = false;
        MenuDaPagina.DataContext = null;
        MenuDaPagina.Closed -= AoFecharOMenuDaPagina;
    }

    private void AoSolicitarOMenuDaPagina(object? sender, PedidoDeMenuDaPagina pedido)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AoSolicitarOMenuDaPagina(sender, pedido));
            return;
        }

        // O ponto vem em pixels da pagina web, relativos ao canto do WebView2; o zoom do WebView2 e 1, entao pixel = DIP e o menu abre onde a pessoa clicou.
        var alvo = AlvoDoMenu();
        MenuDaPagina.IsOpen = false;
        MenuDaPagina.PlacementTarget = alvo;
        MenuDaPagina.Placement = PlacementMode.Relative;
        MenuDaPagina.HorizontalOffset = pedido.X;
        MenuDaPagina.VerticalOffset = pedido.Y;
        MenuDaPagina.IsOpen = true;
        MenuDaPagina.Focus();
    }

    private void AoFecharOMenuDaPagina(object sender, RoutedEventArgs e) => FocarOViewer();

    /// <summary>O WebView2 (cujo canto e a origem das coordenadas do viewer); nos testes, a propria area do viewer.</summary>
    private FrameworkElement AlvoDoMenu()
    {
        foreach (var filho in AreaDoViewer.Children)
        {
            if (filho is WebView2 web)
            {
                return web;
            }
        }

        return AreaDoViewer;
    }

    /// <summary>Canto inferior direito da area da pagina, 24 da borda direita e 24 acima da regua (o Popup nao tem a regua na sua area: ela e outra linha da coluna).</summary>
    private static CustomPopupPlacement[] PosicaoDoAvisoDaCapa(Size popup, Size alvo, Point deslocamento) =>
    [
        new CustomPopupPlacement(new Point(alvo.Width - popup.Width - MargemDoAvisoDaCapa, alvo.Height - popup.Height - MargemDoAvisoDaCapa), PopupPrimaryAxis.None),
    ];
}
