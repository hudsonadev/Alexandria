namespace Alexandria.Domain.Tests;

public class DestaqueTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private static readonly RetanguloNormalizado Linha = new(0.1, 0.2, 0.5, 0.22);

    [Fact]
    public void Novo_cria_destaque_com_id_v7_e_geometria_versao_1()
    {
        var d = Destaque.Novo(LivroId.Novo(), new NumeroPagina(3), [Linha], "trecho", Agora);

        Assert.True(IdentificadoresV7.EhVersao7(d.Id));
        Assert.Equal(Destaque.VersaoGeometriaAtual, d.VersaoGeometria);
        Assert.Equal(1, d.VersaoGeometria);
        Assert.Single(d.Retangulos);
    }

    [Fact]
    public void Copia_a_lista_de_retangulos()
    {
        var origem = new List<RetanguloNormalizado> { Linha };
        var d = Destaque.Novo(LivroId.Novo(), new NumeroPagina(3), origem, "trecho", Agora);

        origem.Clear();

        Assert.Single(d.Retangulos);
    }

    [Fact]
    public void Rejeita_lista_vazia_de_retangulos()
    {
        Assert.Throws<ArgumentException>(() =>
            Destaque.Novo(LivroId.Novo(), new NumeroPagina(3), [], "trecho", Agora));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Rejeita_citacao_vazia(string citacao)
    {
        Assert.Throws<ArgumentException>(() =>
            Destaque.Novo(LivroId.Novo(), new NumeroPagina(3), [Linha], citacao, Agora));
    }

    [Fact]
    public void Rejeita_versao_de_geometria_menor_que_1()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Destaque(IdentificadoresV7.Novo(), LivroId.Novo(), new NumeroPagina(3), [Linha], "t", 0, Agora));
    }
}
