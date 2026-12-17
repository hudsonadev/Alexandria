using System.Text.Json;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>Logica do host do viewer sem WebView2 real: ponte e armazenamento falsos (ARCHITECTURE 3.2, 3.4 e 3.9).</summary>
public sealed class ControladorDoViewerTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "alexandria-tests", "ctrl-" + Guid.NewGuid().ToString("N"));
    private readonly PonteFalsa _ponte = new();
    private readonly ArmazenamentoFalsoDoLeitor _armazenamento = new();
    private readonly ServidorDeLivrosVirtuais _servidor = new();
    private readonly LogCapturado<ControladorDoViewer> _log = new();
    private readonly ControladorDoViewer _controlador;

    public ControladorDoViewerTests()
    {
        Directory.CreateDirectory(_pasta);
        var arquivo = Path.Combine(_pasta, "Dom Casmurro (segredo).pdf");
        File.WriteAllBytes(arquivo, PdfsDeTeste.Simples());
        _armazenamento.Adicionar("livros/abc/dom.pdf", arquivo);
        _controlador = Criar(_ponte);
        // O viewer simulado: responde ao abrir e ao fechar com o mesmo id.
        _ponte.AoEnviar = (json, raiz) =>
        {
            var tipo = raiz.GetProperty("tipo").GetString();
            var id = raiz.TryGetProperty("id", out var i) ? i.GetString() : null;
            if (tipo == "abrir" && Abertura is not null)
            {
                _ponte.Receber(Abertura(id));
            }
            else if (tipo == "fechar" && Fechamento is not null)
            {
                _ponte.Receber(Fechamento(id));
            }
        };
    }

    private Func<string?, string>? Abertura { get; set; } = id => PonteFalsa.Aberto(id, 346);

    private Func<string?, string>? Fechamento { get; set; } = PonteFalsa.Fechado;

    private ControladorDoViewer Criar(IPonteDoViewer ponte, OpcoesDoControladorDoViewer? opcoes = null) =>
        new(ponte, _armazenamento, _servidor, _log, opcoes ?? new OpcoesDoControladorDoViewer
        {
            TempoParaFicarPronto = TimeSpan.FromMilliseconds(300),
            TempoParaAbrir = TimeSpan.FromMilliseconds(300),
            TempoParaFechar = TimeSpan.FromMilliseconds(300),
        });

    public void Dispose()
    {
        try
        {
            Directory.Delete(_pasta, recursive: true);
        }
        catch (IOException)
        {
            // limpeza de melhor esforco
        }
    }

    private async Task Iniciado()
    {
        _ponte.AoIniciar = () =>
        {
            _ponte.Receber(PonteFalsa.Pronto());
            return Task.FromResult(Alexandria.Domain.Resultado.Ok());
        };
        var r = await _controlador.IniciarAsync();
        Assert.True(r.Sucesso);
    }

    private static PedidoDeAbertura Pedido(int pagina = 1) => new("livros/abc/dom.pdf", pagina);

    // ---------- handshake ----------

    [Fact]
    public async Task Handshake_com_a_versao_certa_deixa_o_viewer_pronto()
    {
        Assert.Equal(EstadoDoViewer.Novo, _controlador.Estado);

        await Iniciado();

        Assert.Equal(EstadoDoViewer.Pronto, _controlador.Estado);
    }

    [Fact]
    public async Task Versao_do_protocolo_diferente_aborta_com_codigo_proprio()
    {
        _ponte.AoIniciar = () =>
        {
            _ponte.Receber(PonteFalsa.Pronto(protocolo: 2));
            return Task.FromResult(Alexandria.Domain.Resultado.Ok());
        };

        var r = await _controlador.IniciarAsync();

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Leitor.ViewerVersaoIncompativel, r.Erro.Codigo);
        Assert.Equal(EstadoDoViewer.Indisponivel, _controlador.Estado);
        var aberto = await _controlador.AbrirAsync(Pedido());
        Assert.Equal(CodigosDeErro.Leitor.ViewerIndisponivel, aberto.Erro.Codigo);
    }

    [Fact]
    public async Task Falha_da_ponte_ao_iniciar_vira_viewer_indisponivel()
    {
        _ponte.AoIniciar = () => Task.FromResult(Alexandria.Domain.Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerIndisponivel)));

        var r = await _controlador.IniciarAsync();

        Assert.Equal(CodigosDeErro.Leitor.ViewerIndisponivel, r.Erro.Codigo);
        Assert.Equal(EstadoDoViewer.Indisponivel, _controlador.Estado);
    }

    [Fact]
    public async Task Viewer_que_nunca_diz_pronto_estoura_o_prazo()
    {
        var r = await _controlador.IniciarAsync();

        Assert.Equal(CodigosDeErro.Leitor.ViewerNaoRespondeu, r.Erro.Codigo);
        Assert.Equal(EstadoDoViewer.Indisponivel, _controlador.Estado);
    }

    [Fact]
    public async Task Iniciar_duas_vezes_e_recusado()
    {
        await Iniciado();

        var r = await _controlador.IniciarAsync();

        Assert.Equal(CodigosDeErro.Leitor.ViewerIndisponivel, r.Erro.Codigo);
    }

    // ---------- abrir ----------

    [Fact]
    public async Task Abrir_manda_so_a_url_virtual_e_devolve_o_total_de_paginas()
    {
        await Iniciado();

        var r = await _controlador.AbrirAsync(new PedidoDeAbertura("livros/abc/dom.pdf", 12, 0.5, ZoomDoViewer.ComFator(1.25), true));

        Assert.True(r.Sucesso);
        Assert.Equal(346, r.Valor.TotalPaginas);
        Assert.Equal(EstadoDoViewer.Aberto, _controlador.Estado);
        var enviada = Assert.Single(_ponte.Enviadas);
        using var doc = JsonDocument.Parse(enviada);
        var d = doc.RootElement.GetProperty("dados");
        Assert.Matches("^https://livros\\.alexandria\\.local/[0-9a-f]{32}\\.pdf$", d.GetProperty("url").GetString());
        Assert.Equal(12, d.GetProperty("paginaInicial").GetInt32());
        Assert.Equal(0.5, d.GetProperty("fracao").GetDouble());
        // Nada do caminho nem do nome do arquivo chega ao viewer (nem ao log).
        Assert.DoesNotContain("segredo", enviada, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_pasta, enviada, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_log.Mensagens, m => m.Contains("segredo", StringComparison.OrdinalIgnoreCase) || m.Contains(_pasta, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, _servidor.PublicacoesAtivas);
    }

    [Fact]
    public async Task Arquivo_ausente_na_biblioteca_nao_chega_a_falar_com_o_viewer()
    {
        await Iniciado();

        var r = await _controlador.AbrirAsync(new PedidoDeAbertura("livros/xyz/sumiu.pdf"));

        Assert.Equal(CodigosDeErro.Armazenamento.ArquivoAusente, r.Erro.Codigo);
        Assert.Empty(_ponte.Enviadas);
        Assert.Equal(EstadoDoViewer.Pronto, _controlador.Estado);
        Assert.Equal(0, _servidor.PublicacoesAtivas);
    }

    [Fact]
    public async Task Arquivo_apagado_depois_do_Existe_e_recusado_na_publicacao()
    {
        await Iniciado();
        File.Delete(Path.Combine(_pasta, "Dom Casmurro (segredo).pdf"));

        var r = await _controlador.AbrirAsync(Pedido());

        Assert.Equal(CodigosDeErro.Armazenamento.ArquivoAusente, r.Erro.Codigo);
        Assert.Empty(_ponte.Enviadas);
    }

    [Theory]
    [InlineData("senha", "leitor_pdf_protegido_por_senha")]
    [InlineData("invalido", "leitor_pdf_invalido")]
    [InlineData("ausente", "arquivo_ausente")]
    [InlineData("outro", "leitor_falha_ao_abrir")]
    public async Task Erro_de_documento_vira_codigo_tipado_e_revoga_a_url(string classe, string codigo)
    {
        await Iniciado();
        Abertura = id => PonteFalsa.Erro(id, classe);

        var r = await _controlador.AbrirAsync(Pedido());

        Assert.True(r.Falhou);
        Assert.Equal(codigo, r.Erro.Codigo.Valor);
        Assert.Equal(EstadoDoViewer.Pronto, _controlador.Estado);
        Assert.Equal(0, _servidor.PublicacoesAtivas);
        Assert.DoesNotContain("falha tecnica", r.Erro.Mensagem);
    }

    [Fact]
    public async Task Abrir_outro_livro_manda_fechar_antes_e_revoga_a_url_anterior()
    {
        await Iniciado();
        await _controlador.AbrirAsync(Pedido());
        var primeira = JsonDocument.Parse(_ponte.Enviadas[0]).RootElement.GetProperty("dados").GetProperty("url").GetString();

        var segunda = await _controlador.AbrirAsync(Pedido(5));

        Assert.True(segunda.Sucesso);
        Assert.Equal(["abrir", "fechar", "abrir"], _ponte.Tipos);
        var urlNova = JsonDocument.Parse(_ponte.Enviadas[2]).RootElement.GetProperty("dados").GetProperty("url").GetString();
        Assert.NotEqual(primeira, urlNova);
        Assert.Equal(1, _servidor.PublicacoesAtivas);
        Assert.Equal(404, _servidor.Responder(new RequisicaoDeLivro("GET", new Uri(primeira!).AbsolutePath, HostsDoViewer.OrigemDoViewer, "bytes=0-9")).Status);
    }

    [Fact]
    public async Task Viewer_que_nao_responde_ao_abrir_estoura_o_prazo_manda_fechar_e_volta_a_pronto()
    {
        await Iniciado();
        Abertura = null;

        var r = await _controlador.AbrirAsync(Pedido());

        Assert.Equal(CodigosDeErro.Leitor.ViewerNaoRespondeu, r.Erro.Codigo);
        Assert.Equal(["abrir", "fechar"], _ponte.Tipos);
        Assert.Equal(EstadoDoViewer.Pronto, _controlador.Estado);
        Assert.Equal(0, _servidor.PublicacoesAtivas);
    }

    [Fact]
    public async Task Cancelar_a_abertura_lanca_cancelamento_e_nao_deixa_a_url_publicada()
    {
        await Iniciado();
        Abertura = null;
        using var cts = new CancellationTokenSource();
        var tarefa = _controlador.AbrirAsync(Pedido(), cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tarefa);

        Assert.Equal(0, _servidor.PublicacoesAtivas);
    }

    [Fact]
    public async Task Resposta_com_id_de_outra_abertura_e_ignorada()
    {
        await Iniciado();
        Abertura = id =>
        {
            _ponte.Receber(PonteFalsa.Aberto("c999", 7));
            _ponte.Receber(PonteFalsa.Aberto(null, 8));
            return PonteFalsa.Aberto(id, 346);
        };

        var r = await _controlador.AbrirAsync(Pedido());

        Assert.Equal(346, r.Valor.TotalPaginas);
    }

    [Theory]
    [InlineData(0, 0.0)]
    [InlineData(1, -0.5)]
    [InlineData(1, 1.5)]
    [InlineData(1_000_001, 0.0)]
    public async Task Pedido_fora_da_faixa_e_defeito_do_chamador_e_nao_envia_nada(int pagina, double fracao)
    {
        await Iniciado();

        var r = await _controlador.AbrirAsync(new PedidoDeAbertura("livros/abc/dom.pdf", pagina, fracao));

        Assert.Equal(CodigosDeErro.Leitor.ComandoInvalido, r.Erro.Codigo);
        Assert.Empty(_ponte.Enviadas);
    }

    [Fact]
    public async Task Caminho_relativo_vazio_e_recusado()
    {
        await Iniciado();

        var r = await _controlador.AbrirAsync(new PedidoDeAbertura("  "));

        Assert.Equal(CodigosDeErro.Leitor.ComandoInvalido, r.Erro.Codigo);
    }

    // ---------- fechar ----------

    [Fact]
    public async Task Fechar_espera_o_fechado_revoga_a_url_e_volta_a_pronto()
    {
        await Iniciado();
        await _controlador.AbrirAsync(Pedido());

        var r = await _controlador.FecharAsync();

        Assert.True(r.Sucesso);
        Assert.Equal(["abrir", "fechar"], _ponte.Tipos);
        Assert.Equal(EstadoDoViewer.Pronto, _controlador.Estado);
        Assert.Equal(0, _servidor.PublicacoesAtivas);
    }

    [Fact]
    public async Task Fechar_sem_documento_aberto_nao_envia_nada()
    {
        await Iniciado();

        var r = await _controlador.FecharAsync();

        Assert.True(r.Sucesso);
        Assert.Empty(_ponte.Enviadas);
    }

    [Fact]
    public async Task Viewer_que_nao_confirma_o_fechamento_deixa_o_controlador_indisponivel()
    {
        await Iniciado();
        await _controlador.AbrirAsync(Pedido());
        Fechamento = null;

        var r = await _controlador.FecharAsync();

        Assert.Equal(CodigosDeErro.Leitor.ViewerNaoRespondeu, r.Erro.Codigo);
        Assert.Equal(EstadoDoViewer.Indisponivel, _controlador.Estado);
        Assert.Equal(0, _servidor.PublicacoesAtivas);
    }

    [Fact]
    public async Task Descartar_com_livro_aberto_manda_fechar_revoga_tudo_e_descarta_a_ponte()
    {
        await Iniciado();
        await _controlador.AbrirAsync(Pedido());

        await _controlador.DisposeAsync();
        await _controlador.DisposeAsync();

        Assert.Equal(["abrir", "fechar"], _ponte.Tipos);
        Assert.Equal(EstadoDoViewer.Descartado, _controlador.Estado);
        Assert.True(_ponte.Descartada);
        Assert.Equal(0, _servidor.PublicacoesAtivas);
        var r = await _controlador.AbrirAsync(Pedido());
        Assert.Equal(CodigosDeErro.Leitor.ViewerIndisponivel, r.Erro.Codigo);
    }

    [Fact]
    public async Task Descartar_com_viewer_mudo_nao_trava_nem_lanca()
    {
        await Iniciado();
        await _controlador.AbrirAsync(Pedido());
        Fechamento = null;

        await _controlador.DisposeAsync();

        Assert.Equal(EstadoDoViewer.Descartado, _controlador.Estado);
        Assert.True(_ponte.Descartada);
    }

    // ---------- comandos de navegacao ----------

    [Fact]
    public async Task Comandos_de_navegacao_exigem_documento_aberto_e_valores_validos()
    {
        await Iniciado();
        Assert.Equal(CodigosDeErro.Leitor.ViewerIndisponivel, (await _controlador.IrParaPaginaAsync(3)).Erro.Codigo);
        await _controlador.AbrirAsync(Pedido());

        Assert.True((await _controlador.IrParaPaginaAsync(3, 0.25)).Sucesso);
        Assert.True((await _controlador.DefinirZoomAsync(ZoomDoViewer.ComFator(2))).Sucesso);
        Assert.True((await _controlador.DefinirZoomAsync(ZoomDoViewer.AjustarAPagina)).Sucesso);
        Assert.True((await _controlador.DefinirRotacaoAsync(90)).Sucesso);
        Assert.True((await _controlador.DefinirPreferenciasAsync(true, null)).Sucesso);

        Assert.Equal(CodigosDeErro.Leitor.ComandoInvalido, (await _controlador.IrParaPaginaAsync(0)).Erro.Codigo);
        Assert.Equal(CodigosDeErro.Leitor.ComandoInvalido, (await _controlador.DefinirZoomAsync(ZoomDoViewer.ComFator(5))).Erro.Codigo);
        Assert.Equal(CodigosDeErro.Leitor.ComandoInvalido, (await _controlador.DefinirRotacaoAsync(45)).Erro.Codigo);
        Assert.Equal(["abrir", "irParaPagina", "definirZoom", "definirZoom", "definirRotacao", "definirPreferencias"], _ponte.Tipos);
    }

    [Fact]
    public async Task Preferencias_podem_ser_enviadas_com_o_viewer_pronto_mesmo_sem_livro()
    {
        await Iniciado();

        var r = await _controlador.DefinirPreferenciasAsync(null, true);

        Assert.True(r.Sucesso);
        Assert.Equal(["definirPreferencias"], _ponte.Tipos);
    }

    // ---------- eventos e mensagens invalidas ----------

    [Fact]
    public async Task Menu_da_pagina_vira_evento_tipado_so_com_documento_aberto_e_dados_validos()
    {
        await Iniciado();
        MenuDaPaginaPedido? pedido = null;
        _controlador.AoPedirMenuDaPagina += p => pedido = p;
        const string mensagem = "{\"v\":1,\"tipo\":\"menuDaPagina\",\"dados\":{\"pagina\":37,\"x\":412,\"y\":280}}";

        _ponte.Receber(mensagem); // ainda sem documento aberto
        Assert.Null(pedido);

        await _controlador.AbrirAsync(Pedido());
        _ponte.Receber(mensagem);
        Assert.Equal(new MenuDaPaginaPedido(37, 412, 280), pedido);

        pedido = null;
        _ponte.Receber("{\"v\":1,\"tipo\":\"menuDaPagina\",\"dados\":{\"pagina\":0,\"x\":1,\"y\":1}}");
        _ponte.Receber("{\"v\":1,\"tipo\":\"menuDaPagina\",\"dados\":{\"pagina\":2,\"x\":-1,\"y\":1}}");
        Assert.Null(pedido);
    }

    [Fact]
    public async Task Eventos_do_viewer_viram_eventos_tipados_do_controlador()
    {
        await Iniciado();
        await _controlador.AbrirAsync(Pedido());
        PosicaoMudou? mudou = null;
        PosicaoRestaurada? restaurada = null;
        string? atalho = null;
        Diagnostico? diagnostico = null;
        _controlador.AoMudarPosicao += p => mudou = p;
        _controlador.AoRestaurarPosicao += p => restaurada = p;
        _controlador.AoPressionarAtalho += a => atalho = a;
        _controlador.AoReceberDiagnostico += d => diagnostico = d;

        _ponte.Receber("{\"v\":1,\"tipo\":\"posicaoMudou\",\"dados\":{\"pagina\":3,\"fracao\":0.5,\"zoom\":{\"modo\":\"ajustar\",\"valor\":1.1}}}");
        _ponte.Receber("{\"v\":1,\"tipo\":\"posicaoRestaurada\",\"id\":\"c1\",\"dados\":{\"pagina\":3,\"fracao\":0.5,\"zoom\":{\"modo\":\"fator\",\"valor\":2}}}");
        _ponte.Receber("{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"Escape\"}}");
        _ponte.Receber("{\"v\":1,\"tipo\":\"diagnostico\",\"dados\":{\"evento\":\"primeiroTexto\",\"ms\":120}}");

        Assert.Equal(3, mudou?.Pagina);
        Assert.Equal(0.5, restaurada?.Fracao);
        Assert.Equal("Escape", atalho);
        Assert.Equal(120, diagnostico?.Milissegundos);
        Assert.Equal(0, _controlador.MensagensDescartadas);
    }

    [Fact]
    public async Task PosicaoMudou_fora_de_um_documento_aberto_e_ignorada()
    {
        await Iniciado();
        var chamadas = 0;
        _controlador.AoMudarPosicao += _ => chamadas++;

        _ponte.Receber("{\"v\":1,\"tipo\":\"posicaoMudou\",\"dados\":{\"pagina\":3,\"fracao\":0.5,\"zoom\":{\"modo\":\"ajustar\"}}}");

        Assert.Equal(0, chamadas);
    }

    [Fact]
    public async Task Mensagem_invalida_e_contada_e_logada_sem_conteudo()
    {
        await Iniciado();
        var chamadas = 0;
        _controlador.AoPressionarAtalho += _ => chamadas++;

        _ponte.Receber("{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"C:\\\\Users\\\\fulano\\\\segredo\"}}");
        _ponte.Receber("lixo");
        _ponte.Receber("{\"v\":9,\"tipo\":\"atalho\"}");

        Assert.Equal(3, _controlador.MensagensDescartadas);
        Assert.Equal(0, chamadas);
        Assert.Equal(3, _log.Mensagens.Count(m => m.Contains("descartada", StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(_log.Mensagens, m => m.Contains("fulano") || m.Contains("segredo") || m.Contains("lixo"));
    }

    [Fact]
    public async Task Excecao_em_quem_assina_o_evento_nao_derruba_a_ponte()
    {
        await Iniciado();
        _controlador.AoPressionarAtalho += _ => throw new InvalidOperationException("defeito do assinante com C:\\segredo");

        _ponte.Receber("{\"v\":1,\"tipo\":\"atalho\",\"dados\":{\"combinacao\":\"F6\"}}");

        Assert.Contains(_log.Mensagens, m => m.Contains(nameof(InvalidOperationException)));
        Assert.DoesNotContain(_log.Mensagens, m => m.Contains("segredo"));
        Assert.True((await _controlador.AbrirAsync(Pedido())).Sucesso);
    }

    // ---------- queda do processo ----------

    [Fact]
    public async Task Queda_do_processo_durante_a_abertura_falha_a_espera_e_torna_o_viewer_indisponivel()
    {
        await Iniciado();
        Abertura = null;
        Erro? falha = null;
        _controlador.AoFalhar += e => falha = e;
        var tarefa = _controlador.AbrirAsync(Pedido());

        _ponte.Falhar("RenderProcessExited");
        var r = await tarefa;

        Assert.Equal(CodigosDeErro.Leitor.ViewerCaiu, r.Erro.Codigo);
        Assert.Equal(EstadoDoViewer.Indisponivel, _controlador.Estado);
        Assert.Equal(CodigosDeErro.Leitor.ViewerCaiu, falha?.Codigo);
        Assert.Equal(CodigosDeErro.Leitor.ViewerIndisponivel, (await _controlador.AbrirAsync(Pedido())).Erro.Codigo);
    }

    [Fact]
    public async Task Queda_antes_do_pronto_devolve_viewer_caiu()
    {
        _ponte.AoIniciar = () =>
        {
            _ponte.Falhar("BrowserProcessExited");
            return Task.FromResult(Alexandria.Domain.Resultado.Ok());
        };

        var r = await _controlador.IniciarAsync();

        Assert.Equal(CodigosDeErro.Leitor.ViewerCaiu, r.Erro.Codigo);
    }
}
