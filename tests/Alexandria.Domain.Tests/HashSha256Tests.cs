namespace Alexandria.Domain.Tests;

public class HashSha256Tests
{
    private static readonly string HexValido = new('a', 64);

    [Fact]
    public void Aceita_64_caracteres_hex_minusculos()
    {
        Assert.Equal(HexValido, new HashSha256(HexValido).Hex);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("gggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggg")]
    public void Rejeita_formato_invalido(string hex)
    {
        Assert.Throws<ArgumentException>(() => new HashSha256(hex));
    }

    [Fact]
    public void Rejeita_nulo()
    {
        Assert.Throws<ArgumentNullException>(() => new HashSha256(null!));
    }

    [Fact]
    public void Igualdade_por_valor()
    {
        Assert.Equal(new HashSha256(HexValido), new HashSha256(HexValido));
    }
}
