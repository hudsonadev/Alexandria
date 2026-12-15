namespace Alexandria.Domain.Tests;

public class IdentificadoresTests
{
    [Fact]
    public void LivroId_Novo_gera_guid_versao_7()
    {
        var id = LivroId.Novo();

        Assert.True(IdentificadoresV7.EhVersao7(id.Valor));
    }

    [Fact]
    public void LivroId_Novo_com_instante_ordena_pelo_tempo_em_texto()
    {
        var antes = LivroId.Novo(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var depois = LivroId.Novo(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));

        Assert.True(string.CompareOrdinal(antes.ToString(), depois.ToString()) < 0);
    }

    [Fact]
    public void LivroId_ToString_e_minusculo_com_36_caracteres()
    {
        var id = new LivroId(Guid.Parse("019B1C2E-0000-7000-8000-00000000ABCD"));

        Assert.Equal("019b1c2e-0000-7000-8000-00000000abcd", id.ToString());
    }

    [Fact]
    public void LivroId_rejeita_guid_vazio()
    {
        Assert.Throws<ArgumentException>(() => new LivroId(Guid.Empty));
    }

    [Fact]
    public void LivroId_Tentar_converter_texto()
    {
        var original = LivroId.Novo();

        Assert.True(LivroId.TentarConverter(original.ToString(), out var lido));
        Assert.Equal(original, lido);
        Assert.False(LivroId.TentarConverter("nao-e-guid", out _));
        Assert.False(LivroId.TentarConverter(Guid.Empty.ToString(), out _));
    }

    [Fact]
    public void IdentificadoresV7_Novo_gera_versao_7_e_EhVersao7_rejeita_outras()
    {
        Assert.True(IdentificadoresV7.EhVersao7(IdentificadoresV7.Novo()));
        Assert.False(IdentificadoresV7.EhVersao7(Guid.NewGuid()));
        Assert.False(IdentificadoresV7.EhVersao7(Guid.Empty));
    }
}
