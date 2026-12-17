using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Alexandria.Application.Capas;

namespace Alexandria.Desktop.Servicos;

/// <summary>
/// Carrega o JPEG do cache de capas como imagem do WPF: <see cref="BitmapCacheOption.OnLoad"/> (o arquivo e lido e solto na hora, nada fica preso) e
/// <c>DecodePixelHeight</c> pela altura exibida e pela escala do monitor (CAPA-DO-LIVRO 2.1: a miniatura em cache tem 336 px, o dobro da grade; a 100% decodifica 168).
/// Congelada: pode ser criada em qualquer thread e entregue a interface.
/// </summary>
internal static class ImagensDeCapa
{
    /// <summary>Escala do monitor da janela principal (1, 1,25, 1,5, 2...); 1 sem janela. So na thread da interface.</summary>
    public static double EscalaDoMonitor()
    {
        try
        {
            if (System.Windows.Application.Current?.MainWindow is { } janela && PresentationSource.FromVisual(janela) is not null)
            {
                return Math.Max(1.0, VisualTreeHelper.GetDpi(janela).DpiScaleY);
            }
        }
        catch (InvalidOperationException)
        {
            // Sem acesso a janela nesta thread: vale 1.
        }

        return 1.0;
    }

    /// <summary>Altura de decodificacao: a exibida vezes a escala, no maximo os pixels do proprio JPEG.</summary>
    public static int AlturaDeDecodificacao(int alturaExibida, double escala, int alturaDoJpeg)
    {
        var desejada = (int)Math.Ceiling(alturaExibida * Math.Max(1.0, escala));
        return Math.Clamp(desejada, 1, Math.Max(1, alturaDoJpeg));
    }

    /// <summary>A imagem pronta, ou nulo se o arquivo sumiu ou nao decodifica (a tela fica com a capa desenhada).</summary>
    public static ImageSource? Carregar(CapaDoCache capa, int alturaExibida, double escala)
    {
        if (capa.Estado != EstadoDaCapa.Pronta || capa.CaminhoDoJpeg is not { Length: > 0 } caminho)
        {
            return null;
        }

        return Carregar(caminho, AlturaDeDecodificacao(alturaExibida, escala, capa.Altura));
    }

    public static ImageSource? Carregar(string caminho, int alturaDeDecodificacao)
    {
        try
        {
            using var arquivo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var imagem = new BitmapImage();
            imagem.BeginInit();
            imagem.CacheOption = BitmapCacheOption.OnLoad;
            // So IgnoreColorProfile: com StreamSource, IgnoreImageCache faz o WPF lancar ArgumentNullException (chave do cache nula) no EndInit.
            imagem.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            imagem.DecodePixelHeight = alturaDeDecodificacao;
            imagem.StreamSource = arquivo;
            imagem.EndInit();
            imagem.Freeze();
            return imagem;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or FileFormatException or ArgumentException)
        {
            return null;
        }
    }
}
