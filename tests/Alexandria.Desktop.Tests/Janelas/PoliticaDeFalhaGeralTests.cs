using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Tests.Estante;

namespace Alexandria.Desktop.Tests.Janelas;

public sealed class PoliticaDeFalhaGeralTests
{
    [Fact]
    public void Uma_falha_isolada_deixa_o_app_continuar()
    {
        var politica = new PoliticaDeFalhaGeral(new RelogioManual());

        Assert.Equal(DecisaoDeFalhaGeral.Continuar, politica.Registrar(new InvalidOperationException()));
    }

    [Fact]
    public void A_terceira_falha_em_30_segundos_fecha_o_app()
    {
        var relogio = new RelogioManual();
        var politica = new PoliticaDeFalhaGeral(relogio);

        Assert.Equal(DecisaoDeFalhaGeral.Continuar, politica.Registrar(new InvalidOperationException()));
        relogio.Avancar(TimeSpan.FromSeconds(10));
        Assert.Equal(DecisaoDeFalhaGeral.Continuar, politica.Registrar(new InvalidOperationException()));
        relogio.Avancar(TimeSpan.FromSeconds(10));
        Assert.Equal(DecisaoDeFalhaGeral.Fechar, politica.Registrar(new InvalidOperationException()));
    }

    [Fact]
    public void Falhas_espacadas_demais_nao_acumulam()
    {
        var relogio = new RelogioManual();
        var politica = new PoliticaDeFalhaGeral(relogio);

        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(DecisaoDeFalhaGeral.Continuar, politica.Registrar(new InvalidOperationException()));
            relogio.Avancar(TimeSpan.FromSeconds(31));
        }
    }

    [Fact]
    public void Falta_de_memoria_fecha_na_hora()
    {
        var politica = new PoliticaDeFalhaGeral(new RelogioManual());

        Assert.Equal(DecisaoDeFalhaGeral.Fechar, politica.Registrar(new OutOfMemoryException()));
    }
}
