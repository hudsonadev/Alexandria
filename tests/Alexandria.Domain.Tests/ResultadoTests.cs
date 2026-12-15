namespace Alexandria.Domain.Tests;

public class ResultadoTests
{
    private static readonly Erro ErroDeExemplo = new(new CodigoErro("arquivo_ausente"), "O PDF nao esta na pasta.");

    [Fact]
    public void Ok_sem_valor_e_sucesso()
    {
        var r = Resultado.Ok();

        Assert.True(r.Sucesso);
        Assert.False(r.Falhou);
    }

    [Fact]
    public void Ok_com_valor_expoe_o_valor()
    {
        var r = Resultado<int>.Ok(42);

        Assert.True(r.Sucesso);
        Assert.Equal(42, r.Valor);
    }

    [Fact]
    public void Falha_expoe_o_erro()
    {
        var r = Resultado<int>.Falha(ErroDeExemplo);

        Assert.True(r.Falhou);
        Assert.Equal(ErroDeExemplo, r.Erro);
    }

    [Fact]
    public void Ler_valor_de_falha_lanca()
    {
        var r = Resultado<int>.Falha(ErroDeExemplo);

        Assert.Throws<InvalidOperationException>(() => r.Valor);
    }

    [Fact]
    public void Ler_erro_de_sucesso_lanca()
    {
        Assert.Throws<InvalidOperationException>(() => Resultado.Ok().Erro);
        Assert.Throws<InvalidOperationException>(() => Resultado<int>.Ok(1).Erro);
    }

    [Fact]
    public void Falha_sem_valor_e_resultado_generico_sao_compativeis()
    {
        Resultado r = Resultado<string>.Falha(ErroDeExemplo);

        Assert.True(r.Falhou);
        Assert.Equal(ErroDeExemplo, r.Erro);
    }

    [Fact]
    public void Valor_pode_ser_tupla()
    {
        var r = Resultado<(int, string)>.Ok((1, "a"));

        Assert.Equal((1, "a"), r.Valor);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void CodigoErro_rejeita_vazio(string valor)
    {
        Assert.Throws<ArgumentException>(() => new CodigoErro(valor));
    }

    [Fact]
    public void Erro_exige_mensagem()
    {
        Assert.Throws<ArgumentException>(() => new Erro(new CodigoErro("x"), " "));
    }
}
