namespace Alexandria.Domain.Tests;

public class AnotacaoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NotaDePagina_nao_tem_destaque()
    {
        var a = Anotacao.NovaDePagina(LivroId.Novo(), new NumeroPagina(5), "texto", Agora);

        Assert.Null(a.DestaqueId);
        Assert.False(a.EhNotaDeDestaque);
        Assert.Equal(Agora, a.CriadoEm);
        Assert.Equal(Agora, a.AtualizadaEm);
    }

    [Fact]
    public void NotaDeDestaque_guarda_o_vinculo()
    {
        var destaqueId = IdentificadoresV7.Novo();

        var a = Anotacao.NovaDeDestaque(LivroId.Novo(), new NumeroPagina(5), destaqueId, "", Agora);

        Assert.Equal(destaqueId, a.DestaqueId);
        Assert.True(a.EhNotaDeDestaque);
    }

    [Fact]
    public void Texto_pode_ser_vazio_mas_nao_nulo()
    {
        Assert.Equal("", Anotacao.NovaDePagina(LivroId.Novo(), new NumeroPagina(1), "", Agora).Texto);
        Assert.Throws<ArgumentNullException>(() =>
            Anotacao.NovaDePagina(LivroId.Novo(), new NumeroPagina(1), null!, Agora));
    }

    [Fact]
    public void ComTexto_devolve_nova_anotacao_com_data_atualizada()
    {
        var original = Anotacao.NovaDePagina(LivroId.Novo(), new NumeroPagina(1), "a", Agora);
        var depois = Agora.AddMinutes(1);

        var editada = original.ComTexto("b", depois);

        Assert.Equal("b", editada.Texto);
        Assert.Equal(original.Id, editada.Id);
        Assert.Equal(original.CriadoEm, editada.CriadoEm);
        Assert.Equal(depois, editada.AtualizadaEm);
        Assert.Equal("a", original.Texto);
    }

    [Fact]
    public void Rejeita_atualizacao_anterior_a_criacao()
    {
        Assert.Throws<ArgumentException>(() =>
            new Anotacao(IdentificadoresV7.Novo(), LivroId.Novo(), new NumeroPagina(1), null, "", Agora, Agora.AddSeconds(-1)));
    }

    [Fact]
    public void Destacar_vinculo_com_destaque_vazio_e_rejeitado()
    {
        Assert.Throws<ArgumentException>(() =>
            Anotacao.NovaDeDestaque(LivroId.Novo(), new NumeroPagina(1), Guid.Empty, "", Agora));
    }
}
