using System.Text;
using System.Text.Json;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>Protocolo v1 (ARCHITECTURE 3.2): serializacao dos comandos e leitura estrita dos eventos, incluindo entrada hostil.</summary>
public sealed class ProtocoloDoViewerTests
{
    private const string UrlValida = "https://livros.alexandria.local/0123456789abcdef0123456789abcdef.pdf";

    private static string Envelope(string tipo, string? dados, string? id = null, int v = 1) =>
        "{\"v\":" + v + ",\"tipo\":\"" + tipo + "\"" + (id is null ? "" : ",\"id\":\"" + id + "\"") + (dados is null ? "" : ",\"dados\":" + dados) + "}";

    // ---------- comandos do host ----------

    [Fact]
    public void Abrir_leva_o_titulo_so_quando_ha_e_o_validador_limita_o_tamanho()
    {
        using var com = JsonDocument.Parse(SerializadorDeComandos.Serializar(
            new ComandoAbrir(UrlValida, 1, 0, ZoomDoViewer.AjustarALargura, false, "Meditações"), "c1"));
        Assert.Equal("Meditações", com.RootElement.GetProperty("dados").GetProperty("titulo").GetString());
        using var sem = JsonDocument.Parse(SerializadorDeComandos.Serializar(new ComandoAbrir(UrlValida, 1, 0, ZoomDoViewer.AjustarALargura, false), "c2"));
        Assert.False(sem.RootElement.GetProperty("dados").TryGetProperty("titulo", out _));
        Assert.NotNull(ValidadorDeComandos.Validar(new ComandoAbrir(UrlValida, 1, 0, ZoomDoViewer.AjustarALargura, false, new string('x', 201))));
        Assert.Null(ValidadorDeComandos.Validar(new ComandoAbrir(UrlValida, 1, 0, ZoomDoViewer.AjustarALargura, false, "Meditações")));
    }

    [Fact]
    public void Abrir_vira_o_envelope_versionado_com_todos_os_campos()
    {
        var json = SerializadorDeComandos.Serializar(
            new ComandoAbrir(UrlValida, 112, 0.25, ZoomDoViewer.ComFator(1.5), AltoContraste: true), "c1");

        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement;
        Assert.Equal(1, raiz.GetProperty("v").GetInt32());
        Assert.Equal("abrir", raiz.GetProperty("tipo").GetString());
        Assert.Equal("c1", raiz.GetProperty("id").GetString());
        var d = raiz.GetProperty("dados");
        Assert.Equal(UrlValida, d.GetProperty("url").GetString());
        Assert.Equal(112, d.GetProperty("paginaInicial").GetInt32());
        Assert.Equal(0.25, d.GetProperty("fracao").GetDouble());
        Assert.Equal("fator", d.GetProperty("zoom").GetProperty("modo").GetString());
        Assert.Equal(1.5, d.GetProperty("zoom").GetProperty("valor").GetDouble());
        Assert.True(d.GetProperty("altoContraste").GetBoolean());
    }

    [Fact]
    public void Fechar_nao_leva_dados_e_zoom_de_ajuste_nao_leva_valor()
    {
        using var fechar = JsonDocument.Parse(SerializadorDeComandos.Serializar(new ComandoFechar(), "c2"));
        Assert.False(fechar.RootElement.TryGetProperty("dados", out _));

        using var zoom = JsonDocument.Parse(SerializadorDeComandos.Serializar(new ComandoDefinirZoom(ZoomDoViewer.AjustarAPagina)));
        Assert.Equal("pagina", zoom.RootElement.GetProperty("dados").GetProperty("modo").GetString());
        Assert.False(zoom.RootElement.GetProperty("dados").TryGetProperty("valor", out _));
        Assert.False(zoom.RootElement.TryGetProperty("id", out _));
    }

    [Fact]
    public void Demais_comandos_serializam_o_nome_e_os_campos_do_contrato()
    {
        Assert.Equal("{\"v\":1,\"tipo\":\"irParaPagina\",\"dados\":{\"pagina\":7}}", SerializadorDeComandos.Serializar(new ComandoIrParaPagina(7)));
        Assert.Equal("{\"v\":1,\"tipo\":\"irParaPagina\",\"dados\":{\"pagina\":7,\"fracao\":0.5}}", SerializadorDeComandos.Serializar(new ComandoIrParaPagina(7, 0.5)));
        Assert.Equal("{\"v\":1,\"tipo\":\"definirRotacao\",\"dados\":{\"graus\":270}}", SerializadorDeComandos.Serializar(new ComandoDefinirRotacao(270)));
        Assert.Equal("{\"v\":1,\"tipo\":\"definirPreferencias\",\"dados\":{\"altoContraste\":true}}", SerializadorDeComandos.Serializar(new ComandoDefinirPreferencias(true, null)));
        Assert.Equal("{\"v\":1,\"tipo\":\"definirZoom\",\"dados\":{\"modo\":\"ajustar\"}}", SerializadorDeComandos.Serializar(new ComandoDefinirZoom(ZoomDoViewer.AjustarALargura)));
    }

    public static TheoryData<ComandoDoViewer> ComandosInvalidos => new()
    {
        new ComandoAbrir("C:\\livros\\a.pdf", 1, 0, ZoomDoViewer.AjustarALargura, false),
        new ComandoAbrir("https://exemplo.com/a.pdf", 1, 0, ZoomDoViewer.AjustarALargura, false),
        new ComandoAbrir("https://livros.alexandria.local/../x.pdf", 1, 0, ZoomDoViewer.AjustarALargura, false),
        new ComandoAbrir(UrlValida, 0, 0, ZoomDoViewer.AjustarALargura, false),
        new ComandoAbrir(UrlValida, 1, 1.01, ZoomDoViewer.AjustarALargura, false),
        new ComandoAbrir(UrlValida, 1, double.NaN, ZoomDoViewer.AjustarALargura, false),
        new ComandoAbrir(UrlValida, 1, 0, ZoomDoViewer.ComFator(4.01), false),
        new ComandoAbrir(UrlValida, 1, 0, new ZoomDoViewer(ModoDeZoomDoViewer.Fator, null), false),
        new ComandoAbrir(UrlValida, 1, 0, new ZoomDoViewer(ModoDeZoomDoViewer.Ajustar, 1.0), false),
        new ComandoIrParaPagina(0),
        new ComandoIrParaPagina(1_000_001),
        new ComandoIrParaPagina(1, -0.1),
        new ComandoDefinirZoom(ZoomDoViewer.ComFator(0.49)),
        new ComandoDefinirRotacao(45),
        new ComandoDefinirRotacao(-90),
    };

    [Theory]
    [MemberData(nameof(ComandosInvalidos))]
    public void Comando_fora_da_faixa_nao_sai_do_host(ComandoDoViewer comando)
    {
        Assert.NotNull(ValidadorDeComandos.Validar(comando));
        Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(comando));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("a\"b")]
    [InlineData("ção")]
    public void Id_de_correlacao_invalido_e_recusado(string id) =>
        Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(new ComandoFechar(), id));

    // ---------- eventos do viewer: casos validos ----------

    [Fact]
    public void Le_cada_evento_valido_do_contrato()
    {
        Assert.Equal(new ViewerPronto(1, "6.5.438"), LeitorDeEventos.Ler(Envelope("pronto", "{\"protocolo\":1,\"versaoPdfjs\":\"6.5.438\"}")).Evento);
        Assert.Equal(new DocumentoAberto(346) { Id = "c1" }, LeitorDeEventos.Ler(Envelope("documentoAberto", "{\"totalPaginas\":346}", "c1")).Evento);
        Assert.Equal(new ErroDeDocumento(ClasseDeErroDoDocumento.Senha, "PasswordException: x"), LeitorDeEventos.Ler(Envelope("erroDocumento", "{\"classe\":\"senha\",\"mensagemTecnica\":\"PasswordException: x\"}")).Evento);
        Assert.Equal(new PosicaoRestaurada(112, 0.25, ZoomDoViewer.ComFator(1.5)), LeitorDeEventos.Ler(Envelope("posicaoRestaurada", "{\"pagina\":112,\"fracao\":0.25,\"zoom\":{\"modo\":\"fator\",\"valor\":1.5}}")).Evento);
        Assert.Equal(new PosicaoMudou(1, 0, new ZoomDoViewer(ModoDeZoomDoViewer.Ajustar, 1.2345)), LeitorDeEventos.Ler(Envelope("posicaoMudou", "{\"pagina\":1,\"fracao\":0,\"zoom\":{\"modo\":\"ajustar\",\"valor\":1.2345}}")).Evento);
        Assert.Equal(new AtalhoPressionado("Ctrl+F"), LeitorDeEventos.Ler(Envelope("atalho", "{\"combinacao\":\"Ctrl+F\"}")).Evento);
        Assert.Equal(new DocumentoFechado { Id = "c9" }, LeitorDeEventos.Ler(Envelope("fechado", null, "c9")).Evento);
        Assert.Equal(new DocumentoFechado(), LeitorDeEventos.Ler(Envelope("fechado", "{}")).Evento);
    }

    [Fact]
    public void Le_o_diagnostico_com_os_campos_opcionais()
    {
        var leitura = LeitorDeEventos.Ler(Envelope("diagnostico",
            "{\"evento\":\"primeiroTexto\",\"ms\":212.5,\"heapMb\":18.4,\"canvases\":3,\"camadasDeTexto\":3,\"paginasNoDom\":346,\"varianciaPrimeiraPagina\":1500.2,\"mensagensIgnoradas\":0,\"violacoesCsp\":0}"));

        var d = Assert.IsType<Diagnostico>(leitura.Evento);
        Assert.Equal(EventoDeDiagnostico.PrimeiroTexto, d.Evento);
        Assert.Equal(212.5, d.Milissegundos);
        Assert.Equal(3, d.Canvases);
        Assert.Equal(346, d.PaginasNoDom);
        Assert.Null(d.TarefaDestruida);

        var fechamento = Assert.IsType<Diagnostico>(LeitorDeEventos.Ler(Envelope("diagnostico", "{\"evento\":\"fechamento\",\"tarefaDestruida\":true,\"canvases\":0}")).Evento);
        Assert.True(fechamento.TarefaDestruida);
    }

    [Fact]
    public void Le_o_menu_da_pagina_com_pagina_e_ponto()
    {
        Assert.Equal(new MenuDaPaginaPedido(37, 412.5, 280), LeitorDeEventos.Ler(Envelope("menuDaPagina", "{\"pagina\":37,\"x\":412.5,\"y\":280}")).Evento);
        Assert.Equal(new MenuDaPaginaPedido(1, 0, 0), LeitorDeEventos.Ler(Envelope("menuDaPagina", "{\"pagina\":1,\"x\":0,\"y\":0}")).Evento);
        Assert.Equal(
            new MenuDaPaginaPedido(LimitesDoProtocolo.PaginaMaxima, LimitesDoProtocolo.PontoDoMenuMaximo, LimitesDoProtocolo.PontoDoMenuMaximo),
            LeitorDeEventos.Ler(Envelope("menuDaPagina", "{\"pagina\":1000000,\"x\":20000,\"y\":20000}")).Evento);
    }

    [Theory]
    [InlineData("{\"pagina\":0,\"x\":1,\"y\":1}")]
    [InlineData("{\"pagina\":1000001,\"x\":1,\"y\":1}")]
    [InlineData("{\"pagina\":1.5,\"x\":1,\"y\":1}")]
    [InlineData("{\"pagina\":2,\"x\":-0.5,\"y\":1}")]
    [InlineData("{\"pagina\":2,\"x\":1,\"y\":20001}")]
    [InlineData("{\"pagina\":2,\"x\":\"1\",\"y\":1}")]
    [InlineData("{\"pagina\":2,\"x\":1}")]
    [InlineData("{\"pagina\":2,\"x\":1,\"y\":1,\"extra\":true}")]
    [InlineData("{}")]
    public void Menu_da_pagina_com_dados_fora_do_contrato_e_recusado(string dados) =>
        Assert.False(LeitorDeEventos.Ler(Envelope("menuDaPagina", dados)).Valida);

    [Fact]
    public void Todo_atalho_permitido_e_aceito()
    {
        foreach (var combinacao in LimitesDoProtocolo.AtalhosPermitidos)
        {
            Assert.IsType<AtalhoPressionado>(LeitorDeEventos.Ler(Envelope("atalho", "{\"combinacao\":\"" + combinacao + "\"}")).Evento);
        }
    }

    // ---------- eventos do viewer: entrada hostil ----------

    public static TheoryData<string, MotivoDeRejeicao> MensagensHostis => new()
    {
        { "", MotivoDeRejeicao.JsonInvalido },
        { "   ", MotivoDeRejeicao.JsonInvalido },
        { "{", MotivoDeRejeicao.JsonInvalido },
        { "{\"v\":1,\"tipo\":\"fechado\"} lixo", MotivoDeRejeicao.JsonInvalido },
        { "{\"v\":1,\"tipo\":\"fechado\",}", MotivoDeRejeicao.JsonInvalido },
        { "{/*c*/\"v\":1,\"tipo\":\"fechado\"}", MotivoDeRejeicao.JsonInvalido },
        { "[]", MotivoDeRejeicao.NaoEObjeto },
        { "\"pronto\"", MotivoDeRejeicao.NaoEObjeto },
        { "null", MotivoDeRejeicao.NaoEObjeto },
        { "42", MotivoDeRejeicao.NaoEObjeto },
        { "{\"tipo\":\"fechado\"}", MotivoDeRejeicao.CampoAusente },
        { "{\"v\":1}", MotivoDeRejeicao.CampoAusente },
        { "{\"v\":2,\"tipo\":\"fechado\"}", MotivoDeRejeicao.VersaoDesconhecida },
        { "{\"v\":0,\"tipo\":\"fechado\"}", MotivoDeRejeicao.VersaoDesconhecida },
        { "{\"v\":\"1\",\"tipo\":\"fechado\"}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1.0,\"tipo\":\"fechado\"}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":7}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"abrir\"}", MotivoDeRejeicao.TipoDesconhecido },
        { "{\"v\":1,\"tipo\":\"selecaoMudou\",\"dados\":{}}", MotivoDeRejeicao.CampoAusente },
        // E4-2: acaoSelecao e destaqueClicado existem (corpo incompleto ou invalido e recusado); as demais mensagens do E4 ainda nao.
        { "{\"v\":1,\"tipo\":\"acaoSelecao\",\"dados\":{\"acao\":\"destacar\"}}", MotivoDeRejeicao.CampoAusente },
        { "{\"v\":1,\"tipo\":\"destaqueClicado\",\"dados\":{\"id\":\"x\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"pinoClicado\",\"dados\":{\"id\":\"x\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"notaClicada\",\"dados\":{\"id\":\"x\"}}", MotivoDeRejeicao.TipoDesconhecido },
        { "{\"v\":1,\"tipo\":\"definirDestaques\",\"dados\":{\"itens\":[]}}", MotivoDeRejeicao.TipoDesconhecido },
        { "{\"v\":1,\"tipo\":\"PRONTO\",\"dados\":{}}", MotivoDeRejeicao.TipoDesconhecido },
        { "{\"v\":1,\"tipo\":\"fechado\",\"extra\":1}", MotivoDeRejeicao.CampoDesconhecido },
        { "{\"v\":1,\"tipo\":\"fechado\",\"__proto__\":{}}", MotivoDeRejeicao.CampoDesconhecido },
        { "{\"v\":1,\"v\":1,\"tipo\":\"fechado\"}", MotivoDeRejeicao.CampoDuplicado },
        { "{\"v\":1,\"tipo\":\"fechado\",\"id\":\"a b\"}", MotivoDeRejeicao.IdInvalido },
        { "{\"v\":1,\"tipo\":\"fechado\",\"id\":\"\"}", MotivoDeRejeicao.IdInvalido },
        { "{\"v\":1,\"tipo\":\"fechado\",\"id\":5}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"documentoAberto\"}", MotivoDeRejeicao.CampoAusente },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":[]}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":null}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":{}}", MotivoDeRejeicao.CampoAusente },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":{\"totalPaginas\":0}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":{\"totalPaginas\":-5}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":{\"totalPaginas\":1000001}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":{\"totalPaginas\":3.5}}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":{\"totalPaginas\":1e999}}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":{\"totalPaginas\":99999999999999999999}}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":{\"totalPaginas\":\"3\"}}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":{\"totalPaginas\":3,\"x\":1}}", MotivoDeRejeicao.CampoDesconhecido },
        { "{\"v\":1,\"tipo\":\"documentoAberto\",\"dados\":{\"totalPaginas\":3,\"totalPaginas\":4}}", MotivoDeRejeicao.CampoDuplicado },
        { "{\"v\":1,\"tipo\":\"pronto\",\"dados\":{\"protocolo\":1,\"versaoPdfjs\":\"\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"pronto\",\"dados\":{\"protocolo\":1}}", MotivoDeRejeicao.CampoAusente },
        { "{\"v\":1,\"tipo\":\"erroDocumento\",\"dados\":{\"classe\":\"explodiu\",\"mensagemTecnica\":\"x\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"erroDocumento\",\"dados\":{\"classe\":\"outro\",\"mensagemTecnica\":\"a\\nb\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"erroDocumento\",\"dados\":{\"classe\":\"outro\",\"mensagemTecnica\":null}}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"posicaoMudou\",\"dados\":{\"pagina\":0,\"fracao\":0,\"zoom\":{\"modo\":\"ajustar\"}}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"posicaoMudou\",\"dados\":{\"pagina\":1,\"fracao\":1.0001,\"zoom\":{\"modo\":\"ajustar\"}}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"posicaoMudou\",\"dados\":{\"pagina\":1,\"fracao\":-0.1,\"zoom\":{\"modo\":\"ajustar\"}}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"posicaoMudou\",\"dados\":{\"pagina\":1,\"fracao\":0,\"zoom\":{\"modo\":\"fator\"}}}", MotivoDeRejeicao.CampoAusente },
        { "{\"v\":1,\"tipo\":\"posicaoMudou\",\"dados\":{\"pagina\":1,\"fracao\":0,\"zoom\":{\"modo\":\"fator\",\"valor\":9}}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"posicaoMudou\",\"dados\":{\"pagina\":1,\"fracao\":0,\"zoom\":{\"modo\":\"girar\"}}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"posicaoMudou\",\"dados\":{\"pagina\":1,\"fracao\":0,\"zoom\":1}}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"posicaoMudou\",\"dados\":{\"pagina\":1,\"fracao\":\"0\",\"zoom\":{\"modo\":\"ajustar\"}}}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"Ctrl+P\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"ctrl+f\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        // Teclas que NAO vao ao host (E3-4, um dono por tecla): navegacao nativa ou do viewer, e teclas de navegador.
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"PageDown\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"Home\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"ArrowRight\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"Ctrl+Alt+ArrowRight\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"F5\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"Ctrl+=\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"Ctrl+Shift+0\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"Ctrl+U\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"fechado\",\"dados\":{\"x\":1}}", MotivoDeRejeicao.CampoDesconhecido },
        { "{\"v\":1,\"tipo\":\"diagnostico\",\"dados\":{\"evento\":\"outro\"}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"diagnostico\",\"dados\":{\"evento\":\"fechamento\",\"canvases\":-1}}", MotivoDeRejeicao.ValorForaDaFaixa },
        { "{\"v\":1,\"tipo\":\"diagnostico\",\"dados\":{\"evento\":\"fechamento\",\"tarefaDestruida\":1}}", MotivoDeRejeicao.TipoDeCampoInvalido },
    };

    [Theory]
    [MemberData(nameof(MensagensHostis))]
    public void Mensagem_hostil_e_descartada_com_o_motivo_certo(string json, MotivoDeRejeicao esperado)
    {
        var leitura = LeitorDeEventos.Ler(json);

        Assert.False(leitura.Valida);
        Assert.Equal(esperado, leitura.Motivo);
    }

    [Fact]
    public void Nulo_e_mensagem_acima_de_2_MB_sao_descartados_sem_processar()
    {
        Assert.Equal(MotivoDeRejeicao.MensagemGrandeDemais, LeitorDeEventos.Ler(null).Motivo);

        var preenchimento = new string('a', LimitesDoProtocolo.TamanhoMaximoDaMensagemEmBytes);
        var grande = "{\"v\":1,\"tipo\":\"fechado\",\"id\":\"" + preenchimento + "\"}";
        Assert.Equal(MotivoDeRejeicao.MensagemGrandeDemais, LeitorDeEventos.Ler(grande).Motivo);

        // O limite e em bytes UTF-8: "ç" ocupa 2 bytes.
        var acentuado = "{\"v\":1,\"tipo\":\"erroDocumento\",\"dados\":{\"classe\":\"outro\",\"mensagemTecnica\":\"" + new string('ç', 1_100_000) + "\"}}";
        Assert.Equal(MotivoDeRejeicao.MensagemGrandeDemais, LeitorDeEventos.Ler(acentuado).Motivo);
    }

    [Fact]
    public void Aninhamento_profundo_e_recusado_e_nao_estoura_a_pilha()
    {
        var profundo = "{\"v\":1,\"tipo\":\"fechado\",\"dados\":" + new string('[', 5000) + new string(']', 5000) + "}";

        var leitura = LeitorDeEventos.Ler(profundo);

        Assert.False(leitura.Valida);
        Assert.Equal(MotivoDeRejeicao.JsonInvalido, leitura.Motivo);
    }

    [Fact]
    public void Texto_com_texto_acima_do_limite_ou_com_controle_e_recusado()
    {
        var longo = new string('x', LimitesDoProtocolo.TamanhoMaximoDaMensagemTecnica + 1);

        Assert.Equal(MotivoDeRejeicao.ValorForaDaFaixa, LeitorDeEventos.Ler(Envelope("erroDocumento", "{\"classe\":\"outro\",\"mensagemTecnica\":\"" + longo + "\"}")).Motivo);
        var noLimite = new string('x', LimitesDoProtocolo.TamanhoMaximoDaMensagemTecnica);
        Assert.True(LeitorDeEventos.Ler(Envelope("erroDocumento", "{\"classe\":\"outro\",\"mensagemTecnica\":\"" + noLimite + "\"}")).Valida);
        Assert.Equal(MotivoDeRejeicao.ValorForaDaFaixa, LeitorDeEventos.Ler(Envelope("erroDocumento", "{\"classe\":\"outro\",\"mensagemTecnica\":\"a\\u0000b\"}")).Motivo);
    }

    [Fact]
    public void O_log_da_rejeicao_nunca_carrega_o_conteudo_da_mensagem()
    {
        const string segredo = "C:\\Users\\fulano\\livros\\segredo.pdf";
        var leitura = LeitorDeEventos.Ler("{\"v\":1,\"tipo\":\"erroDocumento\",\"dados\":{\"classe\":\"outro\",\"mensagemTecnica\":\"" + segredo.Replace("\\", "\\\\") + "\\n\"}}");

        var texto = LeitorDeEventos.DescreverParaLog(leitura);

        Assert.DoesNotContain("fulano", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("segredo", texto, StringComparison.Ordinal);
        Assert.Contains("erroDocumento", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Tipo_desconhecido_nao_aparece_no_log_nem_na_leitura()
    {
        var leitura = LeitorDeEventos.Ler("{\"v\":1,\"tipo\":\"C:\\\\segredo\\\\x\",\"dados\":{}}");

        Assert.Null(leitura.TipoConhecido);
        Assert.DoesNotContain("segredo", LeitorDeEventos.DescreverParaLog(leitura), StringComparison.Ordinal);
    }

    [Fact]
    public void Rajada_de_lixo_aleatorio_nunca_lanca_excecao()
    {
        var aleatorio = new Random(20261209);
        var alfabeto = "{}[]\",:0123456789.eE-+truefalsenull\\u \n\tvdaos";
        for (var i = 0; i < 20_000; i++)
        {
            var sb = new StringBuilder();
            for (var j = aleatorio.Next(1, 80); j > 0; j--)
            {
                sb.Append(alfabeto[aleatorio.Next(alfabeto.Length)]);
            }

            var leitura = LeitorDeEventos.Ler(sb.ToString());
            Assert.True(leitura.Valida || leitura.Motivo is not null);
        }
    }

    [Fact]
    public void Mutacoes_de_uma_mensagem_valida_nunca_lancam_excecao()
    {
        const string base_ = "{\"v\":1,\"tipo\":\"posicaoMudou\",\"id\":\"c7\",\"dados\":{\"pagina\":12,\"fracao\":0.5,\"zoom\":{\"modo\":\"fator\",\"valor\":1.5}}}";
        var aleatorio = new Random(7);
        for (var i = 0; i < 20_000; i++)
        {
            var caracteres = base_.ToCharArray();
            caracteres[aleatorio.Next(caracteres.Length)] = (char)aleatorio.Next(32, 127);
            var leitura = LeitorDeEventos.Ler(new string(caracteres));
            Assert.True(leitura.Valida || leitura.Motivo is not null);
        }
    }
}
