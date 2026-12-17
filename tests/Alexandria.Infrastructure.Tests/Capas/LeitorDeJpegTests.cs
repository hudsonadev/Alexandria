using Alexandria.Infrastructure.Capas;

namespace Alexandria.Infrastructure.Tests.Capas;

public sealed class LeitorDeJpegTests
{
    [Fact]
    public void Le_largura_e_altura_do_quadro()
    {
        Assert.True(LeitorDeJpeg.TentarLerDimensoes(JpegsDeTeste.Minimo(237, 336), out var l, out var a));
        Assert.Equal((237, 336), (l, a));
    }

    [Fact]
    public void Pula_segmentos_antes_do_quadro()
    {
        Assert.True(LeitorDeJpeg.TentarLerDimensoes(JpegsDeTeste.Minimo(100, 336, enchimento: 500), out var l, out var a));
        Assert.Equal((100, 336), (l, a));
    }

    [Fact]
    public void Recusa_vazio_curto_sem_SOI_sem_EOI_e_truncado()
    {
        var bom = JpegsDeTeste.Minimo();

        Assert.False(LeitorDeJpeg.TentarLerDimensoes([], out _, out _));
        Assert.False(LeitorDeJpeg.TentarLerDimensoes([0xFF, 0xD8], out _, out _));
        Assert.False(LeitorDeJpeg.TentarLerDimensoes(new byte[bom.Length], out _, out _));
        Assert.False(LeitorDeJpeg.TentarLerDimensoes(bom[1..], out _, out _));
        Assert.False(LeitorDeJpeg.TentarLerDimensoes(bom[..^1], out _, out _)); // sem o EOI inteiro
        Assert.False(LeitorDeJpeg.TentarLerDimensoes(bom[..(bom.Length / 2)], out _, out _));
        Assert.False(LeitorDeJpeg.TentarLerDimensoes("isto nao e uma imagem"u8, out _, out _));
    }

    [Fact]
    public void Recusa_quadro_com_dimensao_zero_e_segmento_com_tamanho_impossivel()
    {
        Assert.False(LeitorDeJpeg.TentarLerDimensoes(JpegsDeTeste.Minimo(0, 336), out _, out _));
        Assert.False(LeitorDeJpeg.TentarLerDimensoes(JpegsDeTeste.Minimo(237, 0), out _, out _));
        var absurdo = JpegsDeTeste.Minimo();
        absurdo[4] = 0xFF;
        absurdo[5] = 0xFF; // tamanho do SOF alem do arquivo
        Assert.False(LeitorDeJpeg.TentarLerDimensoes(absurdo, out _, out _));
    }

    [Fact]
    public void Nunca_lanca_com_lixo_aleatorio()
    {
        var aleatorio = new Random(42);
        for (var i = 0; i < 2000; i++)
        {
            var lixo = new byte[aleatorio.Next(0, 64)];
            aleatorio.NextBytes(lixo);
            if (lixo.Length > 3)
            {
                lixo[0] = 0xFF;
                lixo[1] = 0xD8;
                lixo[^2] = 0xFF;
                lixo[^1] = 0xD9;
            }

            _ = LeitorDeJpeg.TentarLerDimensoes(lixo, out _, out _);
        }
    }
}
