using Alexandria.Application.Leitura;

namespace Alexandria.Application.Tests.Leitura;

/// <summary>Regras do corpo da nota (E4-3): vazio vale, 20.000 caracteres e o teto, controle so quebra de linha e tabulacao.</summary>
public sealed class LimitesDeNotaTests
{
    [Theory]
    [InlineData("", true, false)]
    [InlineData("   ", true, false)]
    [InlineData("linha 1\nlinha 2\r\n\ttab", true, false)]
    [InlineData("acentuação — ok", true, false)]
    public void Corpos_validos(string corpo, bool valido, bool longo)
    {
        Assert.Equal(valido, LimitesDeNota.CorpoValido(corpo, out var longoDemais));
        Assert.Equal(longo, longoDemais);
    }

    [Fact]
    public void O_limite_e_inclusivo_e_acima_dele_e_longo_demais()
    {
        Assert.True(LimitesDeNota.CorpoValido(new string('a', LimitesDeNota.CaracteresDoCorpo), out _));
        Assert.False(LimitesDeNota.CorpoValido(new string('a', LimitesDeNota.CaracteresDoCorpo + 1), out var longo));
        Assert.True(longo);
    }

    [Theory]
    [InlineData("a\u0000b")]
    [InlineData("a\u001bb")]
    [InlineData("a\u007fb")]
    public void Caractere_de_controle_e_recusado_sem_ser_longo_demais(string corpo)
    {
        Assert.False(LimitesDeNota.CorpoValido(corpo, out var longo));
        Assert.False(longo);
    }

    [Fact]
    public void Nulo_e_recusado()
    {
        Assert.False(LimitesDeNota.CorpoValido(null, out _));
    }
}
