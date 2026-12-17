using Alexandria.Application.Capas;

namespace Alexandria.Application.Tests.Capas;

/// <summary>CAPA-DO-LIVRO 2.1: largura = altura x razao da pagina, arredondada e presa entre o minimo e o maximo do lugar.</summary>
public class MedidasDaCapaTests
{
    [Theory]
    // Amostra do documento (razoes truncadas em 3 casas: 0,705 / 0,707 / 0,729 / 0,773). Com a razao exata da miniatura (237x336 = 0,70536) o 118 e o 122 do texto saem 119 e
    // 123 (meio pixel acima, arredondado para cima); os demais coincidem (Continuar: 102 · 102 · 105 · 111).
    [InlineData(LugarDaCapa.Grade, 237, 336, 119)]
    [InlineData(LugarDaCapa.Grade, 238, 336, 119)]
    [InlineData(LugarDaCapa.Grade, 245, 336, 123)]
    [InlineData(LugarDaCapa.Grade, 260, 336, 130)]
    [InlineData(LugarDaCapa.Continuar, 237, 336, 102)]
    [InlineData(LugarDaCapa.Continuar, 238, 336, 102)]
    [InlineData(LugarDaCapa.Continuar, 245, 336, 105)]
    [InlineData(LugarDaCapa.Continuar, 260, 336, 111)]
    [InlineData(LugarDaCapa.Edicao, 260, 336, 78)]
    public void Largura_pela_razao_da_pagina_como_na_especificacao(LugarDaCapa lugar, int larguraDaImagem, int alturaDaImagem, int esperada)
    {
        Assert.Equal(esperada, MedidasDaCapa.Largura(lugar, larguraDaImagem, alturaDaImagem));
    }

    [Theory]
    [InlineData(LugarDaCapa.Grade, 435, 336, 132)] // paisagem: presa no maximo
    [InlineData(LugarDaCapa.Grade, 100, 336, 100)] // muito estreita: presa no minimo
    [InlineData(LugarDaCapa.Continuar, 435, 336, 113)]
    [InlineData(LugarDaCapa.Continuar, 100, 336, 86)]
    [InlineData(LugarDaCapa.Edicao, 435, 336, 79)]
    [InlineData(LugarDaCapa.Edicao, 100, 336, 60)]
    public void Largura_fora_da_faixa_e_presa_nos_limites_do_lugar(LugarDaCapa lugar, int larguraDaImagem, int alturaDaImagem, int esperada)
    {
        Assert.Equal(esperada, MedidasDaCapa.Largura(lugar, larguraDaImagem, alturaDaImagem));
        Assert.True(MedidasDaCapa.ForaDaFaixa(lugar, larguraDaImagem, alturaDaImagem));
    }

    [Theory]
    [InlineData(LugarDaCapa.Grade, 237, 336)]
    [InlineData(LugarDaCapa.Grade, 260, 336)]
    [InlineData(LugarDaCapa.Continuar, 238, 336)]
    public void Dentro_da_faixa_nao_esta_fora_dela(LugarDaCapa lugar, int larguraDaImagem, int alturaDaImagem)
    {
        Assert.False(MedidasDaCapa.ForaDaFaixa(lugar, larguraDaImagem, alturaDaImagem));
    }

    [Theory]
    [InlineData(LugarDaCapa.Grade, 120)]
    [InlineData(LugarDaCapa.Continuar, 100)]
    [InlineData(LugarDaCapa.Edicao, 72)]
    public void Dimensoes_invalidas_valem_a_largura_da_capa_desenhada(LugarDaCapa lugar, int desenhada)
    {
        Assert.Equal(desenhada, MedidasDaCapa.Largura(lugar, 0, 336));
        Assert.Equal(desenhada, MedidasDaCapa.Largura(lugar, 237, 0));
        Assert.Equal(desenhada, MedidasDaCapa.Largura(lugar, -5, -5));
        Assert.False(MedidasDaCapa.ForaDaFaixa(lugar, 0, 0));
    }

    [Fact]
    public void Os_limites_exatos_da_grade_nao_sao_fora_da_faixa()
    {
        // 132/168 = 0,7857 e 100/168 = 0,5952: nos limites a capa cabe sem corte.
        Assert.Equal(132, MedidasDaCapa.Largura(LugarDaCapa.Grade, 264, 336));
        Assert.False(MedidasDaCapa.ForaDaFaixa(LugarDaCapa.Grade, 264, 336));
        Assert.Equal(100, MedidasDaCapa.Largura(LugarDaCapa.Grade, 200, 336));
        Assert.False(MedidasDaCapa.ForaDaFaixa(LugarDaCapa.Grade, 200, 336));
        Assert.True(MedidasDaCapa.ForaDaFaixa(LugarDaCapa.Grade, 268, 336)); // 134
        Assert.True(MedidasDaCapa.ForaDaFaixa(LugarDaCapa.Grade, 196, 336)); // 98
    }
}
