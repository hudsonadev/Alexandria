namespace Alexandria.Domain.Tests;

public class ModoZoomTests
{
    [Fact]
    public void Ajustar_e_o_valor_padrao_e_nao_tem_fator()
    {
        Assert.True(ModoZoom.Ajustar.EhAjustar);
        Assert.Null(ModoZoom.Ajustar.Fator);
        Assert.Equal(ModoZoom.Ajustar, default(ModoZoom));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1.0)]
    [InlineData(4.0)]
    public void ComFator_aceita_de_50_a_400_por_cento(double fator)
    {
        var zoom = ModoZoom.ComFator(fator);

        Assert.False(zoom.EhAjustar);
        Assert.Equal(fator, zoom.Fator);
    }

    [Theory]
    [InlineData(0.49)]
    [InlineData(4.01)]
    [InlineData(0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ComFator_rejeita_fora_da_faixa(double fator)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ModoZoom.ComFator(fator));
    }
}
