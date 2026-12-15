using Alexandria.Desktop.Viewer;
using Alexandria.Domain;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// A superficie do Leitor na janela principal: onde o WebView2 vive. O <see cref="LeitorViewModel"/> pede o viewer por aqui, sem
/// tipos WPF. A implementacao (parte 2 do E3-2) cria o <c>WebView2</c>, a <c>PonteWebView2</c> e o <c>ControladorDoViewer</c> e e dona
/// do viewer: ele vive enquanto a janela viver e e descartado (<c>DisposeAsync</c> do controlador) ao fechar a janela, DEPOIS de
/// <see cref="LeitorViewModel.EncerrarAsync"/>.
/// </summary>
public interface IJanelaDoLeitor
{
    /// <summary>
    /// Devolve um viewer iniciado e pronto (handshake feito). Cria o primeiro na primeira chamada e o reaproveita nas seguintes.
    /// Se o viewer anterior ficou inutilizavel (<c>Estado</c> Indisponivel ou Descartado, p.ex. o processo do WebView2 caiu), descarta-o
    /// e cria outro. Falhas esperadas voltam como codigo <c>viewer_*</c> (WebView2 ausente, versao do protocolo, tempo esgotado).
    /// </summary>
    Task<Resultado<IViewerDoLeitor>> ObterViewerAsync(CancellationToken ct);
}
