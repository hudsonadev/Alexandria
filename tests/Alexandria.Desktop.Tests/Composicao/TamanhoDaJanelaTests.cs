using Alexandria.Desktop.Composicao;

namespace Alexandria.Desktop.Tests.Composicao;

public sealed class TamanhoDaJanelaTests
{
    [Fact]
    public void Sem_config_usa_o_padrao()
    {
        var tamanho = TamanhoDaJanela.Calcular(null, null, 1920, 1040);

        Assert.Equal(new TamanhoDaJanela(1280, 800), tamanho);
    }

    [Fact]
    public void Usa_o_tamanho_da_config()
    {
        var tamanho = TamanhoDaJanela.Calcular(1000, 700, 1920, 1040);

        Assert.Equal(new TamanhoDaJanela(1000, 700), tamanho);
    }

    [Fact]
    public void Nao_passa_da_area_de_trabalho_do_monitor()
    {
        var tamanho = TamanhoDaJanela.Calcular(5000, 4000, 1366, 728);

        Assert.Equal(new TamanhoDaJanela(1366, 728), tamanho);
    }

    [Fact]
    public void Padrao_tambem_e_limitado_pela_area()
    {
        var tamanho = TamanhoDaJanela.Calcular(null, null, 1024, 700);

        Assert.Equal(new TamanhoDaJanela(1024, 700), tamanho);
    }
}
