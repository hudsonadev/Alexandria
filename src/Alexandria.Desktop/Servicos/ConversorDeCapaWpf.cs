using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Alexandria.Application.Capas;

namespace Alexandria.Desktop.Servicos;

/// <summary>
/// <see cref="IConversorDeCapa"/> com o WPF (sem dependencia nova): BGRA do extrator para Bgr32 (sem transparencia; o fundo ja e branco opaco) e JPEG com qualidade 85.
/// Mesma cadeia medida no spike da capa (2 a 4 ms por miniatura). Funciona em qualquer thread: o bitmap nasce e morre aqui, sem tocar a interface.
/// </summary>
internal sealed class ConversorDeCapaWpf : IConversorDeCapa
{
    public const int QualidadeDoJpeg = 85;

    public byte[] ParaJpeg(PaginaRenderizada pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        if (pagina.Largura < 1 || pagina.Altura < 1 || pagina.PixelsBgra.Length != checked(4 * pagina.Largura * pagina.Altura))
        {
            throw new ArgumentException("Os pixels nao conferem com a largura e a altura.", nameof(pagina));
        }

        var origem = BitmapSource.Create(pagina.Largura, pagina.Altura, 96, 96, PixelFormats.Bgra32, null, pagina.PixelsBgra, pagina.Largura * 4);
        var semAlfa = new FormatConvertedBitmap(origem, PixelFormats.Bgr32, null, 0);
        var codificador = new JpegBitmapEncoder { QualityLevel = QualidadeDoJpeg };
        codificador.Frames.Add(BitmapFrame.Create(semAlfa));
        using var memoria = new MemoryStream();
        codificador.Save(memoria);
        return memoria.ToArray();
    }
}
