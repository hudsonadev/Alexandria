namespace Alexandria.Domain.Tests;

public class RetanguloNormalizadoTests
{
    [Fact]
    public void Aceita_retangulo_dentro_de_0_e_1()
    {
        var r = new RetanguloNormalizado(0.112, 0.204, 0.503, 0.221);

        Assert.Equal(0.112, r.X0);
        Assert.Equal(0.204, r.Y0);
        Assert.Equal(0.503, r.X1);
        Assert.Equal(0.221, r.Y1);
    }

    [Theory]
    [InlineData(-0.01, 0.0, 1.0, 1.0)]
    [InlineData(0.0, -0.01, 1.0, 1.0)]
    [InlineData(0.0, 0.0, 1.01, 1.0)]
    [InlineData(0.0, 0.0, 1.0, 1.01)]
    public void Aceita_tolerancia_de_arredondamento_nas_bordas(double x0, double y0, double x1, double y1)
    {
        var r = new RetanguloNormalizado(x0, y0, x1, y1);

        Assert.Equal(x0, r.X0);
    }

    [Theory]
    [InlineData(-0.0101, 0.0, 1.0, 1.0)]
    [InlineData(0.0, -0.0101, 1.0, 1.0)]
    [InlineData(0.0, 0.0, 1.0101, 1.0)]
    [InlineData(0.0, 0.0, 1.0, 1.0101)]
    public void Rejeita_fora_da_tolerancia(double x0, double y0, double x1, double y1)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetanguloNormalizado(x0, y0, x1, y1));
    }

    [Theory]
    [InlineData(0.5, 0.1, 0.5, 0.2)]   // largura zero
    [InlineData(0.6, 0.1, 0.5, 0.2)]   // x0 > x1
    [InlineData(0.1, 0.2, 0.5, 0.2)]   // altura zero
    [InlineData(0.1, 0.3, 0.5, 0.2)]   // y0 > y1
    public void Rejeita_ordem_invalida(double x0, double y0, double x1, double y1)
    {
        Assert.Throws<ArgumentException>(() => new RetanguloNormalizado(x0, y0, x1, y1));
    }

    [Theory]
    [InlineData(double.NaN, 0.1, 0.5, 0.2)]
    [InlineData(0.1, double.NaN, 0.5, 0.2)]
    [InlineData(0.1, 0.1, double.PositiveInfinity, 0.2)]
    [InlineData(0.1, 0.1, 0.5, double.NegativeInfinity)]
    public void Rejeita_valores_nao_finitos(double x0, double y0, double x1, double y1)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetanguloNormalizado(x0, y0, x1, y1));
    }

    [Fact]
    public void TentarCriar_nao_lanca_para_entrada_invalida()
    {
        Assert.False(RetanguloNormalizado.TentarCriar(double.NaN, 0, 1, 1, out _));
        Assert.False(RetanguloNormalizado.TentarCriar(0.9, 0, 0.1, 1, out _));
        Assert.False(RetanguloNormalizado.TentarCriar(0, 0, 5, 1, out _));
    }

    [Fact]
    public void TentarCriar_devolve_o_retangulo_valido()
    {
        Assert.True(RetanguloNormalizado.TentarCriar(0.1, 0.2, 0.3, 0.4, out var r));
        Assert.Equal(new RetanguloNormalizado(0.1, 0.2, 0.3, 0.4), r);
    }
}
