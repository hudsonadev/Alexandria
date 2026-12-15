using System.Globalization;
using System.Text;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>E4-2: comandos de destaque (host para viewer), <c>acaoSelecao</c> e <c>destaqueClicado</c> (viewer para host), validacao estrita e fuzz.</summary>
public sealed class DestaquesProtocoloTests
{
    private static readonly Guid IdA = Guid.Parse("0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");

    private static DestaqueNoViewer Item(Guid? id = null, int pagina = 3, params RetanguloNormalizado[] retangulos) =>
        new(id ?? IdA, pagina, retangulos.Length == 0 ? [new RetanguloNormalizado(0.1, 0.2, 0.5, 0.25)] : retangulos);

    private static string Envelope(string tipo, string dados) => "{\"v\":1,\"tipo\":\"" + tipo + "\",\"dados\":" + dados + "}";

    // ---------- host para viewer ----------

    [Fact]
    public void Definir_destaques_vira_o_envelope_com_itens_ids_minusculos_e_retangulos_como_listas()
    {
        var json = SerializadorDeComandos.Serializar(new ComandoDefinirDestaques([Item()]));

        Assert.Equal(
            "{\"v\":1,\"tipo\":\"definirDestaques\",\"dados\":{\"itens\":[{\"id\":\"0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b\",\"pagina\":3,\"retangulos\":[[0.1,0.2,0.5,0.25]],\"temNota\":false}]}}",
            json);
    }

    [Fact]
    public void Adicionar_atualizar_e_remover_tem_o_formato_do_item_e_so_o_id()
    {
        Assert.Contains("\"tipo\":\"adicionarDestaque\",\"dados\":{\"id\":\"" + IdA.ToString("D") + "\",\"pagina\":3", SerializadorDeComandos.Serializar(new ComandoAdicionarDestaque(Item())));
        Assert.Contains("\"tipo\":\"atualizarDestaque\",\"dados\":{\"id\":", SerializadorDeComandos.Serializar(new ComandoAtualizarDestaque(Item())));
        Assert.Equal("{\"v\":1,\"tipo\":\"removerDestaque\",\"dados\":{\"id\":\"" + IdA.ToString("D") + "\"}}", SerializadorDeComandos.Serializar(new ComandoRemoverDestaque(IdA)));
    }

    [Fact]
    public void Definir_destaques_vazio_e_valido_e_limpa_tudo()
    {
        Assert.Null(ValidadorDeComandos.Validar(new ComandoDefinirDestaques([])));
    }

    [Fact]
    public void O_serializador_recusa_destaque_invalido_antes_de_enviar()
    {
        Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(new ComandoAdicionarDestaque(Item(Guid.Empty))));
        Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(new ComandoAdicionarDestaque(Item(pagina: 0))));
        Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(new ComandoAdicionarDestaque(new DestaqueNoViewer(IdA, 3, []))));
        Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(new ComandoRemoverDestaque(Guid.Empty)));
    }

    [Fact]
    public void Retangulo_fora_de_0_a_1_ou_invertido_e_recusado_sem_a_tolerancia_do_dominio()
    {
        // O dominio tolera 0,01 de arredondamento; o viewer, nao.
        Assert.True(RetanguloNormalizado.TentarCriar(-0.005, 0.1, 0.5, 0.2, out var tolerado));
        var motivo = ValidadorDeComandos.Validar(new ComandoAdicionarDestaque(new DestaqueNoViewer(IdA, 1, [tolerado])));
        Assert.NotNull(motivo);
    }

    [Fact]
    public void Definir_destaques_recusa_id_repetido_itens_demais_e_retangulos_demais()
    {
        Assert.NotNull(ValidadorDeComandos.Validar(new ComandoDefinirDestaques([Item(), Item()])));
        var demais = Enumerable.Range(0, LimitesDoProtocolo.DestaquesPorDefinicao + 1).Select(_ => Item(Guid.CreateVersion7())).ToList();
        Assert.NotNull(ValidadorDeComandos.Validar(new ComandoDefinirDestaques(demais)));
        var retangulos = Enumerable.Repeat(new RetanguloNormalizado(0.1, 0.1, 0.2, 0.2), LimitesDoProtocolo.DestaqueRetangulosMaximos).ToArray();
        var itensGrandes = Enumerable.Range(0, 21).Select(_ => Item(Guid.CreateVersion7(), 1, retangulos)).ToList(); // 21 x 500 = 10.500
        Assert.NotNull(ValidadorDeComandos.Validar(new ComandoDefinirDestaques(itensGrandes)));
        Assert.Null(ValidadorDeComandos.Validar(new ComandoDefinirDestaques(itensGrandes.Take(20).ToList())));
        Assert.NotNull(ValidadorDeComandos.Validar(new ComandoAdicionarDestaque(Item(IdA, 1, [.. retangulos, new RetanguloNormalizado(0.1, 0.1, 0.2, 0.2)]))));
    }

    [Fact]
    public void O_destaque_do_dominio_vira_item_com_retangulos_presos_a_0_e_1()
    {
        var destaque = Destaque.Novo(LivroId.Novo(), new NumeroPagina(5),
            [new RetanguloNormalizado(-0.005, 0.1, 0.5, 0.2), new RetanguloNormalizado(0.2, 0.3, 1.005, 0.4)], "texto", DateTimeOffset.UnixEpoch);

        var item = DestaqueNoViewer.De(destaque);

        Assert.NotNull(item);
        Assert.Equal(destaque.Id, item!.Id);
        Assert.Equal(5, item.Pagina);
        Assert.Equal(0, item.Retangulos[0].X0);
        Assert.Equal(1, item.Retangulos[1].X1);
        Assert.False(item.TemNota);
        Assert.Null(ValidadorDeComandos.Validar(new ComandoAdicionarDestaque(item)));
    }

    // ---------- viewer para host: acaoSelecao ----------

    private const string Pagina3 = "{\"pagina\":3,\"retangulos\":[[0.1,0.2,0.5,0.25]],\"citacao\":\"texto\"}";

    private static string Acao(string acao = "destacar", string? paginas = null, bool tem = true, bool incompleta = false) =>
        Envelope("acaoSelecao", "{\"acao\":\"" + acao + "\",\"temSelecao\":" + (tem ? "true" : "false") + ",\"paginas\":[" + (paginas ?? Pagina3) + "],\"incompleta\":" + (incompleta ? "true" : "false") + "}");

    [Fact]
    public void Acao_destacar_com_selecao_completa_chega_com_a_selecao()
    {
        var leitura = LeitorDeEventos.Ler(Acao());

        Assert.True(leitura.Valida, leitura.Motivo.ToString());
        var acao = Assert.IsType<AcaoDaSelecao>(leitura.Evento);
        Assert.Equal(AcaoDeSelecao.Destacar, acao.Acao);
        Assert.True(acao.Selecao.PodeGravar);
        Assert.Equal(3, Assert.Single(acao.Selecao.Paginas).Pagina);
    }

    [Theory]
    [InlineData("Anotar")]
    [InlineData("Destacar")]
    [InlineData("ANOTAR")]
    [InlineData("")]
    [InlineData("excluir")]
    [InlineData("anotar ")]
    public void Acao_diferente_de_destacar_e_anotar_e_recusada(string acao)
    {
        Assert.False(LeitorDeEventos.Ler(Acao(acao)).Valida);
    }

    [Fact]
    public void Acao_anotar_com_selecao_completa_chega_como_Anotar_com_a_mesma_selecao_do_destacar()
    {
        var anotar = LeitorDeEventos.Ler(Acao("anotar"));
        var destacar = LeitorDeEventos.Ler(Acao("destacar"));

        var a = Assert.IsType<AcaoDaSelecao>(anotar.Evento);
        var d = Assert.IsType<AcaoDaSelecao>(destacar.Evento);
        Assert.Equal(AcaoDeSelecao.Anotar, a.Acao);
        Assert.True(a.Selecao.PodeGravar);
        Assert.Equal(d.Selecao.Paginas[0].Citacao, a.Selecao.Paginas[0].Citacao);
    }

    [Fact]
    public void Acao_anotar_sem_selecao_ou_incompleta_e_recusada_como_o_destacar()
    {
        Assert.False(LeitorDeEventos.Ler(Acao("anotar", paginas: "", tem: false)).Valida);
        Assert.False(LeitorDeEventos.Ler(Acao("anotar", incompleta: true)).Valida);
    }

    [Fact]
    public void Acao_sem_selecao_ou_com_selecao_incompleta_e_recusada()
    {
        Assert.False(LeitorDeEventos.Ler(Acao(paginas: "", tem: false)).Valida);
        Assert.False(LeitorDeEventos.Ler(Acao(incompleta: true)).Valida);
        Assert.False(LeitorDeEventos.Ler(Acao(paginas: Pagina3.Replace("\"pagina\":3", "\"pagina\":3") + "," + Pagina3.Replace("\"pagina\":3", "\"pagina\":9"), incompleta: true)).Valida);
    }

    [Fact]
    public void Acao_com_campo_extra_ou_sem_acao_e_recusada()
    {
        Assert.False(LeitorDeEventos.Ler(Envelope("acaoSelecao", "{\"temSelecao\":true,\"paginas\":[" + Pagina3 + "],\"incompleta\":false}")).Valida);
        Assert.False(LeitorDeEventos.Ler(Envelope("acaoSelecao", "{\"acao\":\"destacar\",\"extra\":1,\"temSelecao\":true,\"paginas\":[" + Pagina3 + "],\"incompleta\":false}")).Valida);
        Assert.False(LeitorDeEventos.Ler(Envelope("acaoSelecao", "{\"acao\":1,\"temSelecao\":true,\"paginas\":[" + Pagina3 + "],\"incompleta\":false}")).Valida);
    }

    // ---------- viewer para host: destaqueClicado ----------

    [Fact]
    public void Destaque_clicado_traz_o_id()
    {
        var leitura = LeitorDeEventos.Ler(Envelope("destaqueClicado", "{\"id\":\"" + IdA.ToString("D") + "\"}"));

        Assert.True(leitura.Valida);
        Assert.Equal(IdA, Assert.IsType<DestaqueClicado>(leitura.Evento).DestaqueId);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"id\":\"\"}")]
    [InlineData("{\"id\":\"nao-e-uuid\"}")]
    [InlineData("{\"id\":\"0197A1B2-C3D4-7E5F-8A9B-0C1D2E3F4A5B\"}")]
    [InlineData("{\"id\":\"00000000-0000-0000-0000-000000000000\"}")]
    [InlineData("{\"id\":\"0197a1b2c3d47e5f8a9b0c1d2e3f4a5b\"}")]
    [InlineData("{\"id\":\"{0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b}\"}")]
    [InlineData("{\"id\":5}")]
    [InlineData("{\"id\":null}")]
    [InlineData("{\"id\":\"0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b\",\"x\":1}")]
    [InlineData("null")]
    [InlineData("[]")]
    public void Destaque_clicado_hostil_e_descartado(string dados)
    {
        Assert.False(LeitorDeEventos.Ler(Envelope("destaqueClicado", dados)).Valida);
    }

    [Fact]
    public void Mutacoes_de_acaoSelecao_e_destaqueClicado_nunca_lancam_excecao()
    {
        string[] bases = [Acao(), Envelope("destaqueClicado", "{\"id\":\"" + IdA.ToString("D") + "\"}")];
        var aleatorio = new Random(20261211);
        foreach (var @base in bases)
        {
            for (var i = 0; i < 20_000; i++)
            {
                var c = @base.ToCharArray();
                for (var m = aleatorio.Next(1, 4); m > 0; m--)
                {
                    c[aleatorio.Next(c.Length)] = (char)aleatorio.Next(32, 127);
                }

                var leitura = LeitorDeEventos.Ler(new string(c));
                Assert.True(leitura.Valida || leitura.Motivo is not null);
                if (leitura.Evento is AcaoDaSelecao a)
                {
                    Assert.True(a.Selecao.PodeGravar);
                    Assert.Equal(AcaoDeSelecao.Destacar, a.Acao);
                }

                if (leitura.Evento is DestaqueClicado d)
                {
                    Assert.NotEqual(Guid.Empty, d.DestaqueId);
                }
            }
        }
    }

    [Fact]
    public void Rajada_de_definirDestaques_aleatorios_o_validador_do_host_nunca_lanca_e_so_aceita_o_que_cumpre_as_regras()
    {
        var aleatorio = new Random(1211);
        var aceitos = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var itens = new List<DestaqueNoViewer>();
            for (var n = aleatorio.Next(0, 4); n > 0; n--)
            {
                var rects = new List<RetanguloNormalizado>();
                for (var r = aleatorio.Next(0, 3); r > 0; r--)
                {
                    var x0 = aleatorio.NextDouble() * 1.2 - 0.1;
                    var y0 = aleatorio.NextDouble() * 1.2 - 0.1;
                    if (RetanguloNormalizado.TentarCriar(x0, y0, x0 + aleatorio.NextDouble() * 0.5, y0 + aleatorio.NextDouble() * 0.5, out var ret))
                    {
                        rects.Add(ret);
                    }
                }

                itens.Add(new DestaqueNoViewer(aleatorio.Next(5) == 0 ? Guid.Empty : Guid.NewGuid(), aleatorio.Next(-1, 5), rects));
            }

            var comando = new ComandoDefinirDestaques(itens);
            var motivo = ValidadorDeComandos.Validar(comando);
            if (motivo is null)
            {
                aceitos++;
                Assert.All(itens, item =>
                {
                    Assert.InRange(item.Pagina, 1, LimitesDoProtocolo.PaginaMaxima);
                    Assert.NotEmpty(item.Retangulos);
                    Assert.All(item.Retangulos, r => Assert.True(r.X0 >= 0 && r.X1 <= 1 && r.Y0 >= 0 && r.Y1 <= 1 && r.X0 < r.X1 && r.Y0 < r.Y1));
                });
                Assert.Contains("definirDestaques", SerializadorDeComandos.Serializar(comando));
            }
            else
            {
                Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(comando));
            }
        }

        Assert.True(aceitos > 100);
    }

    [Fact]
    public void As_acoes_da_selecao_sao_so_Destacar_e_Anotar()
    {
        Assert.Equal(["Destacar", "Anotar"], Enum.GetNames<AcaoDeSelecao>());
    }

    // ---------- viewer para host: pinoClicado (E4-3) ----------

    [Fact]
    public void Pino_clicado_traz_o_id_do_destaque()
    {
        var leitura = LeitorDeEventos.Ler(Envelope("pinoClicado", "{\"id\":\"" + IdA.ToString("D") + "\"}"));

        Assert.True(leitura.Valida, leitura.Motivo.ToString());
        Assert.Equal(IdA, Assert.IsType<PinoClicado>(leitura.Evento).DestaqueId);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"id\":\"\"}")]
    [InlineData("{\"id\":\"nao-e-uuid\"}")]
    [InlineData("{\"id\":\"0197A1B2-C3D4-7E5F-8A9B-0C1D2E3F4A5B\"}")]
    [InlineData("{\"id\":\"00000000-0000-0000-0000-000000000000\"}")]
    [InlineData("{\"id\":5}")]
    [InlineData("{\"id\":null}")]
    [InlineData("{\"id\":\"0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b\",\"x\":1}")]
    [InlineData("null")]
    [InlineData("[]")]
    public void Pino_clicado_hostil_e_descartado(string dados)
    {
        Assert.False(LeitorDeEventos.Ler(Envelope("pinoClicado", dados)).Valida);
    }

    [Fact]
    public void Mutacoes_de_anotar_e_pinoClicado_nunca_lancam_excecao_e_so_aceitam_o_que_cumpre_as_regras()
    {
        string[] bases = [Acao("anotar"), Envelope("pinoClicado", "{\"id\":\"" + IdA.ToString("D") + "\"}")];
        var aleatorio = new Random(20261212);
        foreach (var @base in bases)
        {
            for (var i = 0; i < 20_000; i++)
            {
                var c = @base.ToCharArray();
                for (var m = aleatorio.Next(1, 4); m > 0; m--)
                {
                    c[aleatorio.Next(c.Length)] = (char)aleatorio.Next(32, 127);
                }

                var leitura = LeitorDeEventos.Ler(new string(c));
                Assert.True(leitura.Valida || leitura.Motivo is not null);
                if (leitura.Evento is AcaoDaSelecao a)
                {
                    Assert.True(a.Selecao.PodeGravar);
                }

                if (leitura.Evento is PinoClicado p)
                {
                    Assert.NotEqual(Guid.Empty, p.DestaqueId);
                }
            }
        }
    }
}
