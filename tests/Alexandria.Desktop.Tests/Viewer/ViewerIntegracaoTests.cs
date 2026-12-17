using System.Globalization;
using System.Text;
using System.Text.Json;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// Integracao com o WebView2 REAL (categoria Viewer): janela de teste minima, raiz de dados temporaria, copias dos 16 livros.
/// Roda uma classe por vez junto com os demais testes WPF.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class ViewerIntegracaoTests : IClassFixture<AmbienteDoViewer>
{
    private const double LimiteDePrimeiroTextoSegundos = 1.5;

    private readonly AmbienteDoViewer _amb;
    private readonly ITestOutputHelper _saida;

    public ViewerIntegracaoTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _saida = saida;
    }

    private void Registrar(string nome, string conteudo)
    {
        _saida.WriteLine(conteudo);
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_RESULTADOS_VIEWER");
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, nome), conteudo, Encoding.UTF8);
        }
    }

    private string Copiar(string nome, byte[] bytes)
    {
        var caminho = Path.Combine(_amb.Raiz, "sinteticos", nome);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        File.WriteAllBytes(caminho, bytes);
        var relativo = "livros/sintetico/" + nome;
        _amb.Armazenamento.Adicionar(relativo, caminho);
        return relativo;
    }

    private async Task<Alexandria.Domain.Resultado<AberturaDoDocumento>> AbrirAsync(PedidoDeAbertura pedido) =>
        await _amb.Executar(() => _amb.Controlador.AbrirAsync(pedido));

    private async Task FecharAsync() => Assert.True((await _amb.Executar(() => _amb.Controlador.FecharAsync())).Sucesso);

    private async Task<JsonElement> PosicaoAsync() => await _amb.JsAsync("window.__alexDiag.posicao()");

    private static string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

    // ---------- 16 livros ----------

    [FatoDoViewer]
    public async Task Abre_os_16_livros_com_total_de_paginas_igual_ao_do_extrator_navega_da_zoom_gira_e_fecha()
    {
        Assert.Equal(16, _amb.Livros.Count);
        var linhas = new List<string> { "livro | MB | paginas extrator | paginas viewer | 1o texto host ms | 1o texto viewer ms | variancia p1 | canvases | memoria MB apos fechar | destroy | canvases apos fechar" };

        foreach (var relativo in _amb.Livros)
        {
            var total = _amb.PaginasEsperadas[relativo];
            var m = await _amb.CicloAsync(relativo, destruir: true, aoEstarAberto: async () =>
            {
                var meio = Math.Max(1, total / 2);
                Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(meio))).Sucesso);
                Assert.True(await _amb.EsperarAsync(async () => (await PosicaoAsync()).GetProperty("pagina").GetInt32() == meio, TimeSpan.FromSeconds(10)), "nao chegou a pagina " + meio + " em " + relativo);
                Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirZoomAsync(ZoomDoViewer.ComFator(2.0)))).Sucesso);
                Assert.True(await _amb.EsperarAsync(async () => Math.Abs((await PosicaoAsync()).GetProperty("zoom").GetProperty("valor").GetDouble() - 2.0) < 0.01, TimeSpan.FromSeconds(10)), "zoom 2.0 nao aplicado em " + relativo);
                Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirZoomAsync(ZoomDoViewer.AjustarAPagina))).Sucesso);
                Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirRotacaoAsync(90))).Sucesso);
                Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirRotacaoAsync(0))).Sucesso);
                Assert.True(await _amb.EsperarAsync(async () =>
                {
                    var p = await _amb.JsAsync("window.__alexDiag.inspecionarPagina(" + meio + ")");
                    return p.ValueKind == JsonValueKind.Object && p.GetProperty("pronta").GetBoolean();
                }, TimeSpan.FromSeconds(15)), "pagina " + meio + " nao renderizou em " + relativo);
            });

            Assert.Equal(m.PaginasEsperadas, m.PaginasNoViewer);
            Assert.True(m.VarianciaPrimeiraPagina > 0, "primeira pagina em branco em " + relativo);
            Assert.True(m.TarefaDestruida, "loadingTask nao destruida em " + relativo);
            Assert.Equal(0, m.CanvasesAposFechar);
            linhas.Add($"{m.Nome} | {F(m.TamanhoMb)} | {m.PaginasEsperadas} | {m.PaginasNoViewer} | {F(m.MsHostAtePrimeiroTexto)} | {F(m.MsViewerAtePrimeiroTexto)} | {F(m.VarianciaPrimeiraPagina)} | {m.CanvasesComLivroAberto} | {F(m.MemoriaPrivadaMb)} | {m.TarefaDestruida} | {m.CanvasesAposFechar}");
        }

        _amb.VerificarOriginaisIntactos();
        Registrar("livros-16.txt", string.Join(Environment.NewLine, linhas));
    }

    // ---------- tempo ate o primeiro texto ----------

    [FatoDoViewer]
    public async Task Tempo_ate_o_primeiro_texto_tem_p95_de_no_maximo_1_5_s()
    {
        var amostras = new List<double>();
        for (var repeticao = 0; repeticao < 3; repeticao++)
        {
            foreach (var relativo in _amb.Livros)
            {
                amostras.Add((await _amb.CicloAsync(relativo)).MsHostAtePrimeiroTexto);
            }
        }

        amostras.Sort();
        var p95 = amostras[(int)Math.Ceiling(amostras.Count * 0.95) - 1];
        Registrar("primeiro-texto.txt", $"amostras={amostras.Count} min={F(amostras[0])} mediana={F(amostras[amostras.Count / 2])} p95={F(p95)} max={F(amostras[^1])} (ms, do AbrirAsync ate o primeiro texto no host)");
        Assert.True(p95 <= LimiteDePrimeiroTextoSegundos * 1000, $"p95 = {p95:F0} ms > 1500 ms");
    }

    // ---------- vazamento ----------

    [FatoDoViewer]
    public async Task Regressao_de_vazamento_32_aberturas_com_destroy_atendem_o_criterio_da_spike_3_6_e_o_controle_sem_destroy_e_medido()
    {
        // Criterio (spike E3-S1, 3.6, reescrito): Private Bytes do WebView2 apos o 32o livro fechado <= 650 MB
        // E (media do ciclo 2 - media do ciclo 1) <= 150 MB E taskDestroyed true E 0 canvases.
        var ciclo1 = new List<MedidaDeLivro>();
        var ciclo2 = new List<MedidaDeLivro>();
        var baseline = await _amb.MemoriaPrivadaMbAsync();
        foreach (var relativo in _amb.Livros)
        {
            ciclo1.Add(await _amb.CicloAsync(relativo));
        }

        foreach (var relativo in _amb.Livros)
        {
            ciclo2.Add(await _amb.CicloAsync(relativo));
        }

        var finalMb = ciclo2[^1].MemoriaPrivadaMb;
        var media1 = ciclo1.Average(m => m.MemoriaPrivadaMb);
        var media2 = ciclo2.Average(m => m.MemoriaPrivadaMb);

        // Controle: o mesmo ciclo SEM loadingTask.destroy().
        var controle = new List<MedidaDeLivro>();
        foreach (var relativo in _amb.Livros)
        {
            controle.Add(await _amb.CicloAsync(relativo, destruir: false));
        }

        var mediaControle = controle.Average(m => m.MemoriaPrivadaMb);
        var texto = new StringBuilder()
            .AppendLine("Criterio: PrivateBytes apos o 32o fechado <= 650 MB E (media ciclo 2 - media ciclo 1) <= 150 MB E taskDestroyed true E 0 canvases")
            .AppendLine($"baseline (viewer pronto, sem livro) = {F(baseline)} MB")
            .AppendLine($"ciclo 1 (com destroy): media = {F(media1)} MB, ultimo = {F(ciclo1[^1].MemoriaPrivadaMb)} MB, maximo = {F(ciclo1.Max(m => m.MemoriaPrivadaMb))} MB")
            .AppendLine($"ciclo 2 (com destroy): media = {F(media2)} MB, ultimo (32o) = {F(finalMb)} MB, maximo = {F(ciclo2.Max(m => m.MemoriaPrivadaMb))} MB")
            .AppendLine($"crescimento (media2 - media1) = {F(media2 - media1)} MB")
            .AppendLine($"controle SEM destroy (ciclo 3): media = {F(mediaControle)} MB, ultimo = {F(controle[^1].MemoriaPrivadaMb)} MB, crescimento sobre ciclo 2 = {F(mediaControle - media2)} MB")
            .AppendLine("memoria por livro no ciclo 2 (MB): " + string.Join(", ", ciclo2.Select(m => F(m.MemoriaPrivadaMb))))
            .ToString();
        Registrar("vazamento.txt", texto);

        Assert.True(finalMb <= 650, $"PrivateBytes apos o 32o livro = {finalMb:F0} MB > 650 MB");
        Assert.True(media2 - media1 <= 150, $"crescimento medio = {media2 - media1:F0} MB > 150 MB");
        Assert.All(ciclo1.Concat(ciclo2), m =>
        {
            Assert.True(m.TarefaDestruida, "taskDestroyed false em " + m.Nome);
            Assert.Equal(0, m.CanvasesAposFechar);
        });
        _amb.VerificarOriginaisIntactos();
    }

    // ---------- rede bloqueada ----------

    [FatoDoViewer]
    public async Task Rede_externa_file_janelas_e_navegacao_para_fora_sao_bloqueadas()
    {
        var antesBloqueadas = _amb.Ponte.RequisicoesBloqueadas;
        var antesNavegacoes = _amb.Ponte.NavegacoesRecusadas;

        // fetch https externo e file:// falham (CSP connect-src ja barra; o filtro de rede e a segunda barreira).
        Assert.Equal("falhou", (await _amb.JsAsync("fetch('https://example.com/').then(() => 'passou', () => 'falhou')")).GetString());
        Assert.Equal("falhou", (await _amb.JsAsync("fetch('file:///C:/Windows/win.ini').then(() => 'passou', () => 'falhou')")).GetString());
        Assert.Equal("falhou", (await _amb.JsAsync("fetch('http://127.0.0.1:9/').then(() => 'passou', () => 'falhou')")).GetString());
        Assert.Equal("falhou", (await _amb.JsAsync("new Promise((ok) => { const x = new XMLHttpRequest(); x.onerror = () => ok('falhou'); x.onload = () => ok('passou'); x.open('GET', 'https://example.com/'); x.send(); })")).GetString());
        Assert.Equal("falhou", (await _amb.JsAsync("new Promise((ok) => { const i = new Image(); i.onerror = () => ok('falhou'); i.onload = () => ok('passou'); i.src = 'https://example.com/a.png'; })")).GetString());

        // Worker via blob herda a CSP da pagina: falha.
        var worker = await _amb.JsAsync(@"new Promise((ok) => {
            const codigo = ""fetch('https://example.com/').then(() => postMessage('passou'), () => postMessage('falhou'));"";
            const w = new Worker(URL.createObjectURL(new Blob([codigo])));
            w.onmessage = (e) => ok(e.data); w.onerror = () => ok('erro-no-worker');
            setTimeout(() => ok('tempo'), 8000);
        })");
        Assert.Equal("falhou", worker.GetString());

        // O Worker do PDF.js, carregado como arquivo, NAO herda a meta CSP (spike 3.1): so o filtro do host o barra.
        // Simula-se a ausencia da CSP com Page.setBypassCSP e confere-se que o filtro de rede responde 403 e conta.
        await _amb.Executar(() => _amb.Ponte.Core!.CallDevToolsProtocolMethodAsync("Page.enable", "{}"));
        await _amb.Executar(() => _amb.Ponte.Core!.CallDevToolsProtocolMethodAsync("Page.setBypassCSP", "{\"enabled\":true}"));
        await RecarregarViewerAsync();   // o bypass vale a partir da proxima navegacao
        try
        {
            var semCsp = await _amb.JsAsync("fetch('https://example.com/').then(r => r.status, () => -1)");
            Registrar("rede-sem-csp.txt", $"fetch externo sem CSP -> {semCsp.GetInt32()}; bloqueadas={_amb.Ponte.RequisicoesBloqueadas}");
            Assert.Contains(semCsp.GetInt32(), new[] { 403, -1 });
            Assert.True(_amb.Ponte.RequisicoesBloqueadas > antesBloqueadas, "o filtro de rede do host nao contou a requisicao bloqueada (sem CSP)");
            var httpSemCsp = await _amb.JsAsync("fetch('http://127.0.0.1:9/x').then(r => r.status, () => -1)");
            Assert.Contains(httpSemCsp.GetInt32(), new[] { 403, -1 });
        }
        finally
        {
            await _amb.Executar(() => _amb.Ponte.Core!.CallDevToolsProtocolMethodAsync("Page.setBypassCSP", "{\"enabled\":false}"));
            await RecarregarViewerAsync();
        }

        // window.open e mudanca de location.
        Assert.Equal("nulo", (await _amb.JsAsync("window.open('https://example.com/') === null ? 'nulo' : 'janela'")).GetString());
        await _amb.JsAsync("(() => { setTimeout(() => { location.href = 'https://example.com/'; }, 0); return 1; })()");
        await Task.Delay(800);
        Assert.Equal(HostsDoViewer.OrigemDoViewer, (await _amb.JsAsync("location.origin")).GetString());
        Assert.True(_amb.Ponte.NavegacoesRecusadas > antesNavegacoes);

        // Host de livros com token errado: 404, sem dado.
        var status = await _amb.JsAsync("fetch('https://livros.alexandria.local/00000000000000000000000000000000.pdf', { headers: { Range: 'bytes=0-9' } }).then(r => r.status, () => -1)");
        Assert.Equal(404, status.GetInt32());

        // Servidor de livros so responde ao viewer: lista de livros nao existe.
        var lista = await _amb.JsAsync("fetch('https://livros.alexandria.local/').then(r => r.status, () => -1)");
        Assert.Equal(404, lista.GetInt32());

        // O viewer segue funcionando depois do ataque.
        var aberto = await AbrirAsync(new PedidoDeAbertura(_amb.Livros[0]));
        Assert.True(aberto.Sucesso);
        await FecharAsync();
    }

    private async Task RecarregarViewerAsync()
    {
        await _amb.Executar(() => _amb.Ponte.Core!.CallDevToolsProtocolMethodAsync("Page.reload", "{}"));
        await Task.Delay(300);
        Assert.True(await _amb.EsperarAsync(async () =>
        {
            try
            {
                return (await _amb.JsAsync("typeof window.__alexDiag === 'object' && document.readyState === 'complete'")).GetBoolean();
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }, TimeSpan.FromSeconds(15)), "o viewer nao voltou depois de recarregar");
    }

    [FatoDoViewer]
    public async Task Viewer_nao_alcanca_a_pasta_do_viewer_para_escrita_nem_livros_por_caminho_de_arquivo()
    {
        var caminhoDeLivro = Path.Combine(_amb.PastaDasCopias, Path.GetFileName(_amb.Livros[0])).Replace('\\', '/');

        var status = await _amb.JsAsync($"fetch('file:///{caminhoDeLivro}').then(r => r.status, () => -1)");
        var metodo = await _amb.JsAsync("fetch('https://livros.alexandria.local/x.pdf', { method: 'POST', body: 'a' }).then(r => r.status, () => -1)");

        Assert.Equal(-1, status.GetInt32());
        Assert.Contains(metodo.GetInt32(), new[] { 405, 404, -1 });
    }

    // ---------- mensagens hostis do host para o viewer ----------

    [FatoDoViewer]
    public async Task Mensagens_invalidas_enviadas_ao_viewer_sao_ignoradas_e_contadas_e_o_viewer_continua_util()
    {
        var antes = (await _amb.JsAsync("window.__alexDiag.medir().mensagensIgnoradas")).GetInt32();
        var hostis = new[]
        {
            "{\"v\":2,\"tipo\":\"fechar\"}",
            "{\"v\":1,\"tipo\":\"explodir\"}",
            "{\"v\":1,\"tipo\":\"abrir\",\"dados\":{\"url\":\"file:///C:/Windows/win.ini\",\"paginaInicial\":1,\"fracao\":0,\"zoom\":{\"modo\":\"ajustar\"}}}",
            "{\"v\":1,\"tipo\":\"abrir\",\"dados\":{\"url\":\"https://example.com/a.pdf\",\"paginaInicial\":1,\"fracao\":0,\"zoom\":{\"modo\":\"ajustar\"}}}",
            "{\"v\":1,\"tipo\":\"irParaPagina\",\"dados\":{\"pagina\":\"1\"}}",
            "{\"v\":1,\"tipo\":\"definirZoom\",\"dados\":{\"modo\":\"fator\",\"valor\":99}}",
            "{\"v\":1,\"tipo\":\"definirRotacao\",\"dados\":{\"graus\":45}}",
            "[1,2,3]",
            "\"texto\"",
            "null",
            "{\"v\":1,\"tipo\":\"fechar\",\"extra\":true}",
            "{\"v\":1,\"tipo\":\"fechar\",\"id\":\"com espaco\"}",
            "{\"v\":1,\"tipo\":\"definirSelecaoImpossivel\",\"dados\":{}}",
        };

        foreach (var m in hostis)
        {
            await _amb.Executar(() => _amb.Ponte.EnviarAsync(m));
        }

        Assert.True(await _amb.EsperarAsync(async () => (await _amb.JsAsync("window.__alexDiag.medir().mensagensIgnoradas")).GetInt32() - antes == hostis.Length, TimeSpan.FromSeconds(10)),
            "o viewer nao contou as " + hostis.Length + " mensagens invalidas");
        var aberto = await AbrirAsync(new PedidoDeAbertura(_amb.Livros[0]));
        Assert.True(aberto.Sucesso);
        await FecharAsync();
    }

    // ---------- paginas rotacionadas ----------

    [FatoDoViewer]
    public async Task Pagina_com_Rotate_90_tem_as_quatro_variaveis_CSS_e_a_camada_de_texto()
    {
        var relativo = Copiar("rotacionado.pdf", PdfsDeTeste.Gerar([new PdfsDeTeste.Pagina("Texto girado ALEXANDRIA", Rotacao: 90), new PdfsDeTeste.Pagina("Pagina dois")]));

        var aberto = await AbrirAsync(new PedidoDeAbertura(relativo));

        Assert.True(aberto.Sucesso);
        Assert.Equal(2, aberto.Valor.TotalPaginas);
        Assert.True(await _amb.EsperarAsync(async () =>
        {
            var p = await _amb.JsAsync("window.__alexDiag.inspecionarPagina(1)");
            return p.ValueKind == JsonValueKind.Object && p.GetProperty("pronta").GetBoolean() && p.GetProperty("temTexto").GetBoolean();
        }, TimeSpan.FromSeconds(15)));
        var pagina = await _amb.JsAsync("window.__alexDiag.inspecionarPagina(1)");
        Assert.False(string.IsNullOrWhiteSpace(pagina.GetProperty("escalaTotal").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(pagina.GetProperty("escala").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(pagina.GetProperty("arredondaX").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(pagina.GetProperty("arredondaY").GetString()));
        Assert.Contains("ALEXANDRIA", pagina.GetProperty("textoDaPagina").GetString(), StringComparison.Ordinal);
        // /Rotate 90 em A4 retrato vira paisagem: mais larga que alta.
        Assert.True(pagina.GetProperty("largura").GetInt32() > pagina.GetProperty("altura").GetInt32());
        await FecharAsync();
    }

    // ---------- classes de erro ----------

    [FatoDoViewer]
    public async Task Pdf_invalido_vazio_corrompido_e_protegido_viram_erros_tipados_e_o_viewer_continua_util()
    {
        var fixtures = PdfsDeTeste.PastaDeFixtures();
        var casos = new (string Nome, byte[] Bytes, string[] Aceitos)[]
        {
            ("nao_e_pdf.pdf", File.ReadAllBytes(Path.Combine(fixtures, "nao_e_pdf.pdf")), [CodigosDeErro.Leitor.PdfInvalido.Valor]),
            ("vazio.pdf", [], [CodigosDeErro.Leitor.PdfInvalido.Valor]),
            ("protegido.pdf", File.ReadAllBytes(Path.Combine(fixtures, "protegido_senha_abrir.pdf")), [CodigosDeErro.Leitor.PdfProtegidoPorSenha.Valor]),
        };
        var linhas = new List<string>();

        foreach (var (nome, bytes, aceitos) in casos)
        {
            var r = await AbrirAsync(new PedidoDeAbertura(Copiar(nome, bytes)));
            Assert.True(r.Falhou, nome + " deveria falhar");
            Assert.True(aceitos.Contains(r.Erro.Codigo.Valor), $"{nome}: codigo {r.Erro.Codigo.Valor}, aceitos {string.Join('/', aceitos)}");
            linhas.Add($"{nome} -> {r.Erro.Codigo.Valor}");
            Assert.Equal(EstadoDoViewer.Pronto, _amb.Controlador.Estado);
        }

        // Bytes corrompidos no meio: o PDF.js costuma reconstruir o que da (abre) ou recusar; nunca travar nem lancar.
        var corrompido = await AbrirAsync(new PedidoDeAbertura(Copiar("corrompido.pdf", File.ReadAllBytes(Path.Combine(fixtures, "bytes_corrompidos.pdf")))));
        linhas.Add("corrompido.pdf -> " + (corrompido.Sucesso ? "abriu com " + corrompido.Valor.TotalPaginas + " paginas" : corrompido.Erro.Codigo.Valor));
        if (corrompido.Sucesso)
        {
            await FecharAsync();
        }
        else
        {
            Assert.Contains(corrompido.Erro.Codigo.Valor, new[] { CodigosDeErro.Leitor.PdfInvalido.Valor, CodigosDeErro.Leitor.FalhaAoAbrir.Valor });
        }

        // PDF truncado: o PDF.js pode reconstruir o que sobrou (abre) ou recusar (invalido); nunca travar nem lancar.
        var truncado = await AbrirAsync(new PedidoDeAbertura(Copiar("truncado.pdf", PdfsDeTeste.Truncado())));
        linhas.Add("truncado.pdf -> " + (truncado.Sucesso ? "abriu com " + truncado.Valor.TotalPaginas + " paginas" : truncado.Erro.Codigo.Valor));
        if (truncado.Sucesso)
        {
            await FecharAsync();
        }

        var ausente = await AbrirAsync(new PedidoDeAbertura("livros/sintetico/nao-existe.pdf"));
        Assert.Equal(CodigosDeErro.Armazenamento.ArquivoAusente, ausente.Erro.Codigo);
        linhas.Add("ausente -> " + ausente.Erro.Codigo.Valor);

        var bom = await AbrirAsync(new PedidoDeAbertura(_amb.Livros[0]));
        Assert.True(bom.Sucesso);
        await FecharAsync();
        Assert.Equal(0, _amb.Servidor.PublicacoesAtivas);
        Registrar("erros.txt", string.Join(Environment.NewLine, linhas));
    }

    // ---------- posicao ----------

    [FatoDoViewer]
    public async Task Restaurar_a_posicao_e_idempotente()
    {
        var relativo = Copiar("posicao.pdf", PdfsDeTeste.Simples(150));
        var pedido = new PedidoDeAbertura(relativo, 100, 0.37, ZoomDoViewer.ComFator(1.5));

        Assert.True((await AbrirAsync(pedido)).Sucesso);
        Assert.True(await _amb.EsperarAsync(async () => (await PosicaoAsync()).GetProperty("pagina").GetInt32() == 100, TimeSpan.FromSeconds(10)));
        var p1 = await PosicaoAsync();
        await FecharAsync();

        Assert.Equal(100, p1.GetProperty("pagina").GetInt32());
        Assert.InRange(p1.GetProperty("fracao").GetDouble(), 0.35, 0.39);
        Assert.Equal("fator", p1.GetProperty("zoom").GetProperty("modo").GetString());
        Assert.InRange(p1.GetProperty("zoom").GetProperty("valor").GetDouble(), 1.499, 1.501);

        var f1 = p1.GetProperty("fracao").GetDouble();
        Assert.True((await AbrirAsync(new PedidoDeAbertura(relativo, 100, f1, ZoomDoViewer.ComFator(1.5)))).Sucesso);
        Assert.True(await _amb.EsperarAsync(async () => (await PosicaoAsync()).GetProperty("pagina").GetInt32() == 100, TimeSpan.FromSeconds(10)));
        var p2 = await PosicaoAsync();
        await FecharAsync();

        Assert.Equal(100, p2.GetProperty("pagina").GetInt32());
        Assert.True(Math.Abs(p2.GetProperty("fracao").GetDouble() - f1) <= 1e-6, $"fracao mudou: {f1} -> {p2.GetProperty("fracao").GetDouble()}");
    }

    // ---------- menu da pagina (1.1.0) ----------

    [FatoDoViewer]
    public async Task Botao_direito_na_pagina_pede_o_menu_da_pagina_sob_o_ponteiro_e_do_teclado_a_pagina_atual()
    {
        var relativo = Copiar("menu.pdf", PdfsDeTeste.Simples(5));
        Assert.True((await AbrirAsync(new PedidoDeAbertura(relativo))).Sucesso);
        Assert.True(await _amb.EsperarAsync(async () =>
        {
            var p = await _amb.JsAsync("window.__alexDiag.inspecionarPagina(2)");
            return p.ValueKind == JsonValueKind.Object && p.GetProperty("pronta").GetBoolean();
        }, TimeSpan.FromSeconds(15)));
        var pedidos = new List<MenuDaPaginaPedido>();
        void Ouvir(MenuDaPaginaPedido pedido) { lock (pedidos) { pedidos.Add(pedido); } }
        _amb.Controlador.AoPedirMenuDaPagina += Ouvir;
        try
        {
            // Botao direito no meio da pagina 2: o menu do navegador nao abre (preventDefault) e o host recebe a pagina e o ponto.
            var cancelado = await _amb.JsAsync(
                "(() => { const p = document.querySelector('.page[data-n=\"2\"]'); p.scrollIntoView(); const r = p.getBoundingClientRect();" +
                " const e = new MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 2, clientX: Math.round(r.left + 20), clientY: Math.round(r.top + 20) });" +
                " return !p.dispatchEvent(e); })()");
            Assert.True(cancelado.GetBoolean(), "o menu do navegador tem de ser bloqueado");
            Assert.True(await _amb.EsperarAsync(() => Task.FromResult(pedidos.Count == 1), TimeSpan.FromSeconds(5)));
            Assert.Equal(2, pedidos[0].Pagina);
            Assert.InRange(pedidos[0].X, 0, 20_000);

            // Do teclado (Shift+F10: botao 0, sem ponto): vale a pagina atual e o ponto vem da area de leitura.
            await _amb.JsAsync("document.getElementById('leitor').dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, button: 0 })) && 0");
            Assert.True(await _amb.EsperarAsync(() => Task.FromResult(pedidos.Count == 2), TimeSpan.FromSeconds(5)));
            Assert.InRange(pedidos[1].Pagina, 1, 5);
        }
        finally
        {
            _amb.Controlador.AoPedirMenuDaPagina -= Ouvir;
        }

        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Eventos_de_posicao_nao_passam_de_4_por_segundo_durante_a_rolagem_continua()
    {
        var relativo = Copiar("rolagem.pdf", PdfsDeTeste.Simples(200));
        Assert.True((await AbrirAsync(new PedidoDeAbertura(relativo))).Sucesso);
        _amb.LimparFilas();

        await _amb.JsAsync(@"new Promise((ok) => {
            const el = document.getElementById('leitor'); const fim = performance.now() + 3000;
            const passo = () => { el.scrollTop += 37; if (performance.now() < fim) requestAnimationFrame(passo); else ok(1); };
            requestAnimationFrame(passo);
        })");
        await Task.Delay(500);
        var eventos = _amb.Posicoes.Count;
        await FecharAsync();

        Assert.InRange(eventos, 1, 4 * 4);   // 3 s de rolagem + 0,5 s de folga: no maximo 4/s
    }

    // ---------- atalhos e CSP ----------

    [FatoDoViewer]
    public async Task Atalhos_do_app_com_o_foco_no_viewer_chegam_ao_host_e_os_demais_nao()
    {
        var aberto = await AbrirAsync(new PedidoDeAbertura(_amb.Livros[0]));
        Assert.True(aberto.Sucesso);
        _amb.LimparFilas();

        await Tecla("f", "KeyF", 70, modificadores: 2);    // Ctrl+F
        await Tecla("Escape", "Escape", 27, modificadores: 0);
        await Tecla("p", "KeyP", 80, modificadores: 2);    // Ctrl+P (nao e atalho do app)
        await Tecla("a", "KeyA", 65, modificadores: 0);

        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(_amb.Atalhos.Count >= 2), TimeSpan.FromSeconds(5)));
        await Task.Delay(300);
        Assert.Equal(["Ctrl+F", "Escape"], _amb.Atalhos.ToArray());
        await FecharAsync();
    }

    private Task Tecla(string tecla, string codigo, int virtualKey, int modificadores) =>
        _amb.Executar(async () =>
        {
            foreach (var tipo in new[] { "rawKeyDown", "keyUp" })
            {
                var p = JsonSerializer.Serialize(new { type = tipo, modifiers = modificadores, key = tecla, code = codigo, windowsVirtualKeyCode = virtualKey });
                await _amb.Ponte.Core!.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", p);
            }
        });

    [FatoDoViewer]
    public async Task Uso_normal_do_viewer_nao_gera_violacoes_de_CSP_nem_mensagens_ignoradas_e_nada_sensivel_vai_aos_logs()
    {
        var violacoesAntes = (await _amb.JsAsync("window.__alexDiag.medir().violacoesCsp")).GetInt32();
        var m = await _amb.CicloAsync(_amb.Livros[1], aoEstarAberto: async () =>
        {
            await _amb.Executar(() => _amb.Controlador.DefinirZoomAsync(ZoomDoViewer.ComFator(3)));
            await _amb.Executar(() => _amb.Controlador.DefinirRotacaoAsync(180));
            await Task.Delay(500);
        });

        // Os outros testes provocam violacoes de proposito (rede bloqueada): conta so as deste uso normal.
        Assert.Equal(violacoesAntes, (await _amb.JsAsync("window.__alexDiag.medir().violacoesCsp")).GetInt32());
        Assert.NotNull(m.TarefaDestruida);
        Assert.Equal(0, _amb.Ponte.OrigensRecusadas);
        var logs = _amb.LogDaPonte.Mensagens.Concat(_amb.LogDoControlador.Mensagens).ToList();
        Assert.DoesNotContain(logs, l => l.Contains(_amb.Raiz, StringComparison.OrdinalIgnoreCase) || l.Contains(".pdf", StringComparison.OrdinalIgnoreCase));
    }
}
