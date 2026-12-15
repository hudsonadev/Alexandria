using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// Os 9 recortes da estante de madeira, decodificados uma vez e congelados (compartilhaveis entre threads). Nativo = 1,6x a 2,2x
/// a exibicao (nitido ate 150% de escala do Windows); 1,7 MB decodificados no total. Ladrilhos ja com o viewport de exibicao.
/// </summary>
public sealed class ImagensDaMadeira
{
    private static readonly Lazy<ImagensDaMadeira> _instancia = new(() => new ImagensDaMadeira(), LazyThreadSafetyMode.ExecutionAndPublication);

    private ImagensDaMadeira()
    {
        TabuaMeio = Carregar("tabua-meio");
        TabuaPonta = Carregar("tabua-ponta");
        BaseMeio = Carregar("base-meio");
        BasePonta = Carregar("base-ponta");
        Lira = Carregar("lira");
        Poste = Carregar("poste");
        HeraAlto = Carregar("hera-alto");
        HeraBaixo = Carregar("hera-baixo");
        SombraDaCapa = Carregar("sombra-capa");

        // Ladrilhos com o viewport na origem; quem desenha empurra uma translacao para alinhar a textura ao x da peca.
        TabuaLadrilho = Ladrilho(TabuaMeio, new Rect(0, 0, 300, 20));
        CornijaLadrilho = Ladrilho(TabuaMeio, new Rect(-97, 0, 300, 20));
        BaseLadrilho = Ladrilho(BaseMeio, new Rect(0, 0, 339, 30));
        PosteLadrilho = Ladrilho(Poste, new Rect(0, 0, 13, 41));

        SombraDeParede = new LinearGradientBrush(Color.FromArgb(0x8C, 3, 6, 12), Color.FromArgb(0, 3, 6, 12), 90);
        SombraDeParede.Freeze();
    }

    public static ImagensDaMadeira Instancia => _instancia.Value;

    public BitmapSource TabuaMeio { get; }

    public BitmapSource TabuaPonta { get; }

    public BitmapSource BaseMeio { get; }

    public BitmapSource BasePonta { get; }

    public BitmapSource Lira { get; }

    public BitmapSource Poste { get; }

    public BitmapSource HeraAlto { get; }

    public BitmapSource HeraBaixo { get; }

    public BitmapSource SombraDaCapa { get; }

    public Brush TabuaLadrilho { get; }

    /// <summary>A cornija usa a mesma imagem da tabua, deslocada 97 px (para nao repetir a mesma mancha da tabua de baixo).</summary>
    public Brush CornijaLadrilho { get; }

    public Brush BaseLadrilho { get; }

    public Brush PosteLadrilho { get; }

    /// <summary>rgba(3,6,12,.55) para 0, de cima para baixo: a sombra que a tabua joga na parede.</summary>
    public LinearGradientBrush SombraDeParede { get; }

    public IReadOnlyList<BitmapSource> Todas =>
        [TabuaMeio, TabuaPonta, BaseMeio, BasePonta, Lira, Poste, HeraAlto, HeraBaixo, SombraDaCapa];

    /// <summary>Bytes das imagens decodificadas (BGRA, 4 por pixel): o criterio de aceite 6 pede ate 2 MB.</summary>
    public long BytesDecodificados => Todas.Sum(i => (long)i.PixelWidth * i.PixelHeight * (i.Format.BitsPerPixel / 8));

    private static BitmapImage Carregar(string nome)
    {
        var imagem = new BitmapImage();
        imagem.BeginInit();
        imagem.UriSource = new Uri($"pack://application:,,,/Alexandria;component/Tema/Madeira/{nome}.png", UriKind.Absolute);
        imagem.CacheOption = BitmapCacheOption.OnLoad;
        imagem.EndInit();
        imagem.Freeze();
        return imagem;
    }

    private static ImageBrush Ladrilho(ImageSource imagem, Rect viewport)
    {
        var pincel = new ImageBrush(imagem)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = viewport,
            Stretch = Stretch.Fill,
        };
        pincel.Freeze();
        return pincel;
    }
}
