using Alexandria.Application.Catalogo;

namespace Alexandria.Application.Tests.Catalogo;

public class MaquinaDeEstadosDoLoteTests
{
    private const EstadoDoLote Oc = EstadoDoLote.Ociosa;
    private const EstadoDoLote Em = EstadoDoLote.EmAndamento;
    private const EstadoDoLote Ag = EstadoDoLote.AguardandoDecisao;
    private const EstadoDoLote Ca = EstadoDoLote.Cancelando;
    private const EstadoDoLote Co = EstadoDoLote.Concluida;

    /// <summary>A tabela inteira: 5 estados x 5 eventos. null = proibido.</summary>
    public static TheoryData<EstadoDoLote, EventoDoLote, EstadoDoLote?> Tabela => new()
    {
        { Oc, EventoDoLote.Iniciar, Em }, { Oc, EventoDoLote.PedirDecisao, null }, { Oc, EventoDoLote.ReceberDecisao, null }, { Oc, EventoDoLote.Cancelar, null }, { Oc, EventoDoLote.Concluir, null },
        { Em, EventoDoLote.Iniciar, null }, { Em, EventoDoLote.PedirDecisao, Ag }, { Em, EventoDoLote.ReceberDecisao, null }, { Em, EventoDoLote.Cancelar, Ca }, { Em, EventoDoLote.Concluir, Co },
        { Ag, EventoDoLote.Iniciar, null }, { Ag, EventoDoLote.PedirDecisao, null }, { Ag, EventoDoLote.ReceberDecisao, Em }, { Ag, EventoDoLote.Cancelar, Ca }, { Ag, EventoDoLote.Concluir, null },
        { Ca, EventoDoLote.Iniciar, null }, { Ca, EventoDoLote.PedirDecisao, null }, { Ca, EventoDoLote.ReceberDecisao, Ca }, { Ca, EventoDoLote.Cancelar, Ca }, { Ca, EventoDoLote.Concluir, Co },
        { Co, EventoDoLote.Iniciar, Em }, { Co, EventoDoLote.PedirDecisao, null }, { Co, EventoDoLote.ReceberDecisao, null }, { Co, EventoDoLote.Cancelar, null }, { Co, EventoDoLote.Concluir, null },
    };

    [Theory]
    [MemberData(nameof(Tabela))]
    public void Tabela_de_transicoes(EstadoDoLote de, EventoDoLote evento, EstadoDoLote? para) =>
        Assert.Equal(para, MaquinaDeEstadosDoLote.Proximo(de, evento));

    [Fact]
    public void Comeca_ociosa()
    {
        Assert.Equal(EstadoDoLote.Ociosa, new MaquinaDeEstadosDoLote().Estado);
    }

    [Fact]
    public void Caminho_feliz_com_decisao_e_novo_lote_depois_de_concluida()
    {
        var m = new MaquinaDeEstadosDoLote();

        Assert.True(m.Aplicar(EventoDoLote.Iniciar));
        Assert.True(m.Aplicar(EventoDoLote.PedirDecisao));
        Assert.Equal(Ag, m.Estado);
        Assert.True(m.Aplicar(EventoDoLote.ReceberDecisao));
        Assert.True(m.Aplicar(EventoDoLote.Concluir));
        Assert.Equal(Co, m.Estado);
        Assert.True(m.Aplicar(EventoDoLote.Iniciar));
        Assert.Equal(Em, m.Estado);
    }

    [Fact]
    public void Cancelar_durante_a_espera_da_decisao_vai_para_cancelando_e_a_resposta_tardia_nao_reabre_o_lote()
    {
        var m = new MaquinaDeEstadosDoLote();
        m.Aplicar(EventoDoLote.Iniciar);
        m.Aplicar(EventoDoLote.PedirDecisao);

        Assert.True(m.Aplicar(EventoDoLote.Cancelar));
        Assert.True(m.Aplicar(EventoDoLote.ReceberDecisao));

        Assert.Equal(Ca, m.Estado);
    }

    [Fact]
    public void Evento_proibido_devolve_false_e_nao_muda_o_estado()
    {
        var m = new MaquinaDeEstadosDoLote();
        m.Aplicar(EventoDoLote.Iniciar);

        Assert.False(m.Aplicar(EventoDoLote.Iniciar)); // recusa de lote concorrente
        Assert.Equal(Em, m.Estado);
    }

    [Fact]
    public async Task Dois_Iniciar_simultaneos_deixam_passar_exatamente_um()
    {
        var m = new MaquinaDeEstadosDoLote();
        var resultados = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() => m.Aplicar(EventoDoLote.Iniciar))));

        Assert.Single(resultados, true);
    }
}
