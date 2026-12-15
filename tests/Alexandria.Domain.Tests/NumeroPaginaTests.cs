namespace Alexandria.Domain.Tests;

public class NumeroPaginaTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(340)]
    [InlineData(int.MaxValue)]
    public void Aceita_a_partir_de_1(int valor)
    {
        Assert.Equal(valor, new NumeroPagina(valor).Valor);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Rejeita_menor_que_1(int valor)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumeroPagina(valor));
    }

    [Fact]
    public void Ordena_por_valor()
    {
        Assert.True(new NumeroPagina(2).CompareTo(new NumeroPagina(10)) < 0);
    }
}
