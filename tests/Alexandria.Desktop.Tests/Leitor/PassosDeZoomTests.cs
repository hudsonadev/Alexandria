using Alexandria.Desktop.Leitor;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Leitor;

public sealed class PassosDeZoomTests
{
    [Fact]
    public void Os_passos_sao_os_definidos_estao_em_ordem_estrita_e_dentro_dos_limites_do_dominio()
    {
        Assert.Equal([0.5, 0.67, 0.75, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0, 4.0], PassosDeZoom.Valores);
        Assert.Equal(PassosDeZoom.Valores.Order().ToArray(), PassosDeZoom.Valores);
        Assert.Equal(PassosDeZoom.Valores.Count, PassosDeZoom.Valores.Distinct().Count());
        Assert.Equal(ModoZoom.FatorMinimo, PassosDeZoom.Minimo);
        Assert.Equal(ModoZoom.FatorMaximo, PassosDeZoom.Maximo);
        Assert.All(PassosDeZoom.Valores, v => Assert.Equal(v, ModoZoom.ComFator(v).Fator));
    }

    [Theory]
    [InlineData(1.0, 1.1)]
    [InlineData(1.1, 1.25)]
    [InlineData(1.25, 1.5)]
    [InlineData(0.5, 0.67)]
    [InlineData(3.0, 4.0)]
    [InlineData(1.2499, 1.5)]     // arredondamento do viewer: 125% e 125%, nao um passo morto
    [InlineData(1.2, 1.25)]
    [InlineData(2.9451, 3.0)]     // entre passos (vindo do "ajustar"): sobe ao proximo
    [InlineData(0.3, 0.5)]        // abaixo do minimo: o primeiro passo e 50%
    [InlineData(-5, 0.5)]
    public void Proximo_sobe_ao_menor_passo_acima(double atual, double esperado) => Assert.Equal(esperado, PassosDeZoom.Proximo(atual));

    [Theory]
    [InlineData(1.0, 0.9)]
    [InlineData(1.25, 1.1)]
    [InlineData(1.2501, 1.1)]
    [InlineData(4.0, 3.0)]
    [InlineData(0.67, 0.5)]
    [InlineData(1.0873, 1.0)]     // ajustar a largura com escala efetiva entre passos: desce ao de baixo
    [InlineData(9.0, 4.0)]
    public void Anterior_desce_ao_maior_passo_abaixo(double atual, double esperado) => Assert.Equal(esperado, PassosDeZoom.Anterior(atual));

    [Theory]
    [InlineData(4.0)]
    [InlineData(4.004)]
    [InlineData(7.5)]
    public void No_maximo_nao_ha_proximo(double atual) => Assert.Null(PassosDeZoom.Proximo(atual));

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.504)]
    [InlineData(0.3)]
    public void No_minimo_nao_ha_anterior(double atual) => Assert.Null(PassosDeZoom.Anterior(atual));

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Valor_que_nao_e_numero_nao_tem_passo(double atual)
    {
        Assert.Null(PassosDeZoom.Proximo(atual));
        Assert.Null(PassosDeZoom.Anterior(atual));
    }

    [Fact]
    public void Subir_do_minimo_ao_maximo_passa_por_todos_os_passos_uma_vez_e_descer_volta_pelo_mesmo_caminho()
    {
        var subida = new List<double> { PassosDeZoom.Minimo };
        while (PassosDeZoom.Proximo(subida[^1]) is { } p)
        {
            subida.Add(p);
        }

        Assert.Equal(PassosDeZoom.Valores, subida);

        var descida = new List<double> { PassosDeZoom.Maximo };
        while (PassosDeZoom.Anterior(descida[^1]) is { } p)
        {
            descida.Add(p);
        }

        Assert.Equal(PassosDeZoom.Valores.Reverse(), descida);
    }

    [Fact]
    public void Proximo_e_Anterior_sao_idempotentes_nos_extremos_e_inversos_entre_si_no_meio()
    {
        foreach (var passo in PassosDeZoom.Valores.Skip(1).SkipLast(1))
        {
            Assert.Equal(passo, PassosDeZoom.Anterior(PassosDeZoom.Proximo(passo)!.Value));
            Assert.Equal(passo, PassosDeZoom.Proximo(PassosDeZoom.Anterior(passo)!.Value));
        }
    }
}
