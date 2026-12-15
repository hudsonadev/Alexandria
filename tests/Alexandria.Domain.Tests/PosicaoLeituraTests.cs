namespace Alexandria.Domain.Tests;

public class PosicaoLeituraTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Cria_posicao_valida()
    {
        var p = new PosicaoLeitura(LivroId.Novo(), new NumeroPagina(112), 0.25, ModoZoom.Ajustar, Agora);

        Assert.Equal(112, p.Pagina.Valor);
        Assert.Equal(0.25, p.FracaoDaPagina);
    }

    [Theory]
    [InlineData(-0.001)]
    [InlineData(1.001)]
    [InlineData(double.NaN)]
    public void Rejeita_fracao_fora_de_0_a_1(double fracao)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PosicaoLeitura(LivroId.Novo(), new NumeroPagina(1), fracao, ModoZoom.Ajustar, Agora));
    }

    [Fact]
    public void Rejeita_pagina_default()
    {
        Assert.Throws<ArgumentException>(() =>
            new PosicaoLeitura(LivroId.Novo(), default, 0, ModoZoom.Ajustar, Agora));
    }
}
