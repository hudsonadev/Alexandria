using System.IO;
using System.Windows.Media.Imaging;
using Alexandria.Application.Capas;
using Alexandria.Desktop.Servicos;
using Alexandria.Domain;
using Alexandria.Infrastructure.Capas;
using Alexandria.Desktop.Tests.Composicao;

namespace Alexandria.Desktop.Tests.Capas;

/// <summary>BGRA do extrator para JPEG qualidade 85 com o WPF (DEC-055): mesmas dimensoes, cores certas, aceito pelo cache.</summary>
[Collection(ColecaoWpf.Nome)]
public sealed class ConversorDeCapaWpfTests
{
    private static PaginaRenderizada Pagina(int largura, int altura, Func<int, int, (byte B, byte G, byte R)> cor)
    {
        var pixels = new byte[4 * largura * altura];
        for (var y = 0; y < altura; y++)
        {
            for (var x = 0; x < largura; x++)
            {
                var (b, g, r) = cor(x, y);
                var i = 4 * (y * largura + x);
                pixels[i] = b;
                pixels[i + 1] = g;
                pixels[i + 2] = r;
                pixels[i + 3] = 255;
            }
        }

        return new PaginaRenderizada(largura, altura, pixels, 1);
    }

    private static BitmapSource Decodificar(byte[] jpeg)
    {
        var decodificador = new JpegBitmapDecoder(new MemoryStream(jpeg), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        return new FormatConvertedBitmap(decodificador.Frames[0], System.Windows.Media.PixelFormats.Bgr32, null, 0);
    }

    private static (byte B, byte G, byte R) Ler(BitmapSource imagem, int x, int y)
    {
        var pixel = new byte[4];
        imagem.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return (pixel[0], pixel[1], pixel[2]);
    }

    [Fact]
    public void Gera_um_JPEG_com_as_mesmas_dimensoes_e_as_cores_certas()
    {
        // Metade esquerda preta, metade direita branca: ordem dos canais e fundo.
        var pagina = Pagina(120, 336, (x, _) => x < 60 ? ((byte)0, (byte)0, (byte)0) : ((byte)255, (byte)255, (byte)255));

        var jpeg = new ConversorDeCapaWpf().ParaJpeg(pagina);

        Assert.Equal(0xFF, jpeg[0]);
        Assert.Equal(0xD8, jpeg[1]);
        var imagem = Decodificar(jpeg);
        Assert.Equal((120, 336), (imagem.PixelWidth, imagem.PixelHeight));
        var (b, g, r) = Ler(imagem, 20, 100);
        Assert.True(b < 12 && g < 12 && r < 12, $"preto esperado, veio {r},{g},{b}");
        (b, g, r) = Ler(imagem, 100, 100);
        Assert.True(b > 243 && g > 243 && r > 243, $"branco esperado, veio {r},{g},{b}");
    }

    [Fact]
    public void A_ordem_BGR_nao_e_trocada_um_vermelho_continua_vermelho()
    {
        var pagina = Pagina(80, 336, (_, _) => ((byte)0, (byte)0, (byte)255)); // B=0 G=0 R=255

        var imagem = Decodificar(new ConversorDeCapaWpf().ParaJpeg(pagina));

        var (b, g, r) = Ler(imagem, 40, 168);
        Assert.True(r > 230 && g < 40 && b < 40, $"vermelho esperado, veio {r},{g},{b}");
    }

    [Theory]
    [InlineData(100, 336)]
    [InlineData(237, 336)]
    [InlineData(475, 336)]
    [InlineData(1, 16)]
    public void Qualquer_tamanho_do_extrator_sai_com_a_mesma_largura_e_altura(int largura, int altura)
    {
        var jpeg = new ConversorDeCapaWpf().ParaJpeg(Pagina(largura, altura, (x, y) => ((byte)(x * 7), (byte)(y * 3), (byte)(x + y))));

        var imagem = Decodificar(jpeg);

        Assert.Equal((largura, altura), (imagem.PixelWidth, imagem.PixelHeight));
    }

    [Fact]
    public void Pagina_toda_branca_vira_JPEG_valido_e_pequeno()
    {
        var jpeg = new ConversorDeCapaWpf().ParaJpeg(Pagina(237, 336, (_, _) => ((byte)255, (byte)255, (byte)255)));

        Assert.True(jpeg.Length < 20_000);
        Assert.Equal((237, 336), (Decodificar(jpeg).PixelWidth, Decodificar(jpeg).PixelHeight));
    }

    [Fact]
    public void O_JPEG_e_aceito_pelo_cache_em_disco_e_volta_do_disco_igual()
    {
        using var raiz = new RaizTemporaria();
        var cache = new CacheDeCapasEmDisco(Path.Combine(raiz.Caminho, "cache", "covers"));
        var jpeg = new ConversorDeCapaWpf().ParaJpeg(Pagina(237, 336, (x, y) => ((byte)(x), (byte)(y), (byte)128)));
        var chave = new ChaveDaCapa(new HashSha256(new string('a', 64)), 1);

        Assert.True(cache.Gravar(chave, jpeg));
        var lida = cache.Ler(chave);

        Assert.NotNull(lida);
        Assert.Equal((237, 336), (lida.Largura, lida.Altura));
        Assert.Equal(jpeg, File.ReadAllBytes(lida.Caminho));
    }

    [Fact]
    public void Funciona_fora_da_thread_da_interface_e_em_paralelo()
    {
        var conversor = new ConversorDeCapaWpf();
        var pagina = Pagina(237, 336, (x, y) => ((byte)x, (byte)y, (byte)0));

        var resultados = Enumerable.Range(0, 8).AsParallel().Select(_ => conversor.ParaJpeg(pagina)).ToList();

        Assert.All(resultados, r => Assert.Equal(resultados[0], r));
    }

    [Fact]
    public void Pixels_que_nao_conferem_com_as_dimensoes_sao_recusados()
    {
        var conversor = new ConversorDeCapaWpf();

        Assert.Throws<ArgumentException>(() => conversor.ParaJpeg(new PaginaRenderizada(10, 10, new byte[10], 0)));
        Assert.Throws<ArgumentException>(() => conversor.ParaJpeg(new PaginaRenderizada(0, 10, [], 0)));
        Assert.Throws<ArgumentNullException>(() => conversor.ParaJpeg(null!));
    }
}
