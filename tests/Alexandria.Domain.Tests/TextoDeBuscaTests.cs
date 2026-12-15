using Alexandria.Domain;

namespace Alexandria.Domain.Tests;

public class TextoDeBuscaTests
{
    [Theory]
    [InlineData("Meditações", "meditacoes")]
    [InlineData("ÇÃO  de   Ângulo", "cao de angulo")]
    [InlineData("  Dom Casmurro \t\n", "dom casmurro")]
    [InlineData("O Pequeno Príncipe", "o pequeno principe")]
    [InlineData("100%_certo", "100%_certo")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void Normaliza_sem_acento_sem_caixa_e_com_espacos_colapsados(string entrada, string esperado) =>
        Assert.Equal(esperado, TextoDeBusca.Normalizar(entrada));

    [Fact]
    public void Nulo_vira_vazio() => Assert.Equal(string.Empty, TextoDeBusca.Normalizar(null));

    [Fact]
    public void Forma_decomposta_e_composta_dao_o_mesmo_resultado() =>
        Assert.Equal(TextoDeBusca.Normalizar("café"), TextoDeBusca.Normalizar("café"));
}
