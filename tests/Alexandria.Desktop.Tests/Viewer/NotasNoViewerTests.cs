using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E4-3 no viewer REAL (WebView2/PDF.js): botao "Anotar" e Ctrl+J, pino da nota (aparece, sobrevive a descarte/zoom, alinha em /Rotate 0/90/180/270,
/// clique/Enter/Espaco emitem pinoClicado) e destaques focaveis por Tab. O host e simulado; o que se prova e o que o viewer desenha e emite.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class NotasNoViewerTests : IClassFixture<AmbienteDoViewer>, IDisposable
{
    private readonly AmbienteDoViewer _amb;
    private readonly AjudanteDeSelecao _sel;
    private readonly ITestOutputHelper _saida;
    private readonly ConcurrentQueue<AcaoDaSelecao> _acoes = new();
    private readonly ConcurrentQueue<Guid> _pinos = new();
    private readonly ConcurrentQueue<Guid> _cliques = new();
    private readonly Action<AcaoDaSelecao> _aoAcionar;
    private readonly Action<Guid> _aoPino;
    private readonly Action<Guid> _aoClicar;

    public NotasNoViewerTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _sel = new AjudanteDeSelecao(ambiente);
        _saida = saida;
        _aoAcionar = a => _acoes.Enqueue(a);
        _aoPino = id => _pinos.Enqueue(id);
        _aoClicar = id => _cliques.Enqueue(id);
        _amb.Controlador.AoAcionarSelecao += _aoAcionar;
        _amb.Controlador.AoClicarPino += _aoPino;
        _amb.Controlador.AoClicarDestaque += _aoClicar;
    }

    public void Dispose()
    {
        _amb.Controlador.AoAcionarSelecao -= _aoAcionar;
        _amb.Controlador.AoClicarPino -= _aoPino;
        _amb.Controlador.AoClicarDestaque -= _aoClicar;
    }

    private const string Js = """
        window.__n = {
          botoes() {
            const b = document.getElementById('barraSelecao');
            const vis = (e) => { const cs = getComputedStyle(e); return !e.hidden && cs.display !== 'none' && cs.visibility !== 'hidden'; };
            return { visivel: vis(b), botoes: [...b.querySelectorAll('button')].map((x) => { const r = x.getBoundingClientRect(); return { texto: x.textContent, kbd: x.querySelector('kbd')?.textContent ?? null, atalho: x.getAttribute('aria-keyshortcuts'), cx: (r.left + r.right) / 2, cy: (r.top + r.bottom) / 2, tab: x.tabIndex }; }) };
          },
          pino(id) {
            const p = document.querySelector('.pino[data-id="' + id + '"]'); if (!p) return null;
            const r = p.getBoundingClientRect(); const cs = getComputedStyle(p); const camada = p.parentElement;
            return { cx: (r.left + r.right) / 2, cy: (r.top + r.bottom) / 2, l: r.left, t: r.top, w: r.width, h: r.height, aria: p.getAttribute('aria-label'), tag: p.tagName, ev: cs.pointerEvents, evCamada: getComputedStyle(camada).pointerEvents, tab: p.tabIndex, temSvg: !!p.querySelector('svg'), html: p.innerHTML.length };
          },
          pinos() { return document.querySelectorAll('.pino').length; },
          ativo() { const a = document.activeElement; return a ? { tipo: a.dataset?.tipo ?? null, id: a.dataset?.id ?? null, focusVisible: a.matches(':focus-visible'), outline: getComputedStyle(a).outlineStyle, outlineLargura: getComputedStyle(a).outlineWidth, aria: a.getAttribute('aria-label') } : null; },
          focar(sel) { const e = document.querySelector(sel); if (!e) return false; e.focus(); return document.activeElement === e; },
          noPonto(x, y) { const e = document.elementFromPoint(x, y); return e ? (e.className || e.tagName) : null; },
        }
        """;

    private string Copiar(string nome, byte[] bytes)
    {
        var caminho = Path.Combine(_amb.Raiz, "sinteticos", nome);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        File.WriteAllBytes(caminho, bytes);
        var relativo = "livros/sintetico/" + nome;
        _amb.Armazenamento.Adicionar(relativo, caminho);
        return relativo;
    }

    private async Task AbrirAsync(string relativo, int pagina = 1, double zoom = 1.0)
    {
        var r = await _amb.Executar(() => _amb.Controlador.AbrirAsync(new PedidoDeAbertura(relativo, pagina, 0, ZoomDoViewer.ComFator(zoom))));
        Assert.True(r.Sucesso, "abrir " + relativo);
        await _sel.InstalarAsync();
        await _amb.JsAsync(Js);
        await ProntaAsync(pagina);
        _acoes.Clear();
        _pinos.Clear();
        _cliques.Clear();
    }

    private async Task FecharAsync() => Assert.True((await _amb.Executar(() => _amb.Controlador.FecharAsync())).Sucesso);

    private async Task ProntaAsync(int n) =>
        Assert.True(await _amb.EsperarAsync(async () => (await _amb.JsAsync($"document.querySelector('.page[data-n=\"{n}\"]')?.dataset.pronta === '1'")).GetBoolean(), TimeSpan.FromSeconds(20)), "pagina " + n + " nao ficou pronta");

    private static PaginaDeSelecao PaginaComTexto(int n) =>
        new(595, 842, 0, [.. Enumerable.Range(0, 8).Select(k => new TrechoNoPdf(72, 760 - (k * 30), 14, $"Pagina{n} linha{k} texto{n}{k} de teste"))]);

    private string Doze() => Copiar("doze-notas.pdf", PdfsDeSelecao.Gerar([.. Enumerable.Range(1, 24).Select(PaginaComTexto)]));

    private static DestaqueNoViewer Item(int pagina, IEnumerable<RetanguloNormalizado> rects, bool temNota, Guid? id = null) =>
        new(id ?? Guid.CreateVersion7(), pagina, [.. rects], temNota);

    private Task<Resultado> AdicionarAsync(DestaqueNoViewer d) => _amb.Executar(() => _amb.Controlador.AdicionarDestaqueAsync(d));

    private async Task<T> LerAsync<T>(string js) =>
        JsonSerializer.Deserialize<T>((await _amb.JsAsync(js)).GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    private Task<BarraDeBotoes> BotoesAsync() => LerAsync<BarraDeBotoes>("window.__n.botoes()");

    private async Task<BarraDeBotoes> EsperarBarraAsync()
    {
        BarraDeBotoes? ultima = null;
        await _amb.EsperarAsync(async () => (ultima = await BotoesAsync()).Visivel, TimeSpan.FromSeconds(6));
        return ultima!;
    }

    private async Task<Pino?> PinoAsync(Guid id) => await LerAsync<Pino?>($"window.__n.pino('{id}')");

    private async Task<Pino> EsperarPinoAsync(Guid id)
    {
        Pino? p = null;
        Assert.True(await _amb.EsperarAsync(async () => (p = await PinoAsync(id)) is not null, TimeSpan.FromSeconds(8)), "o pino nao apareceu");
        return p!;
    }

    private async Task<SelecaoDoLeitor> SelecionarPorMouseAsync(int pagina, string alvo)
    {
        Assert.Equal(1, await _sel.PrepararAsync(pagina, alvo));
        await _sel.LimparAsync();
        await _sel.SelecionarPorMouseAsync(0);
        var s = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == alvo);
        Assert.NotNull(s);
        return s!;
    }

    private async Task ClicarAsync(double x, double y)
    {
        await _amb.MouseAsync("mouseMoved", x, y);
        await _amb.MouseAsync("mousePressed", x, y, botoes: 1, cliques: 1);
        await _amb.MouseAsync("mouseReleased", x, y, botoes: 0, cliques: 1);
    }

    private async Task<bool> EsperarFilaAsync<T>(ConcurrentQueue<T> fila, int quantidade = 1) =>
        await _amb.EsperarAsync(() => Task.FromResult(fila.Count >= quantidade), TimeSpan.FromSeconds(4));

    // ---------- barra: Anotar ----------

    [FatoDoViewer]
    public async Task A_barra_tem_Destacar_Ctrl_H_e_Anotar_Ctrl_J_acessiveis_e_o_clique_real_em_Anotar_pede_acaoSelecao_anotar_sem_desfazer_a_selecao()
    {
        await AbrirAsync(Doze(), 3);
        var s = await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        var barra = await EsperarBarraAsync();

        Assert.Equal(2, barra.Botoes.Count);
        Assert.Contains("Destacar", barra.Botoes[0].Texto, StringComparison.Ordinal);
        Assert.Equal("Ctrl+H", barra.Botoes[0].Kbd);
        Assert.Contains("Anotar", barra.Botoes[1].Texto, StringComparison.Ordinal);
        Assert.Equal("Ctrl+J", barra.Botoes[1].Kbd);
        Assert.Equal("Control+J", barra.Botoes[1].Atalho);
        Assert.Equal("Control+H", barra.Botoes[0].Atalho);
        Assert.All(barra.Botoes, b => Assert.Equal(0, b.Tab));

        await ClicarAsync(barra.Botoes[1].Cx, barra.Botoes[1].Cy);

        Assert.True(await EsperarFilaAsync(_acoes), "acaoSelecao anotar nao chegou");
        var acao = Assert.Single(_acoes);
        Assert.Equal(AcaoDeSelecao.Anotar, acao.Acao);
        Assert.True(acao.Selecao.PodeGravar);
        Assert.Equal(s.Paginas[0].Retangulos, acao.Selecao.Paginas[0].Retangulos);
        Assert.True((await _amb.JsAsync("!getSelection().isCollapsed")).GetBoolean());
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Ctrl_J_chega_ao_host_como_atalho_um_dono_so_o_viewer_nao_pede_acaoSelecao_por_conta_propria()
    {
        await AbrirAsync(Doze(), 3);
        await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        await EsperarBarraAsync();
        _amb.LimparFilas();

        await _amb.TeclaAsync("j", "KeyJ", 74, 2);
        await Task.Delay(150);

        Assert.Equal(["Ctrl+J"], _amb.Atalhos.ToArray());
        Assert.Empty(_acoes);
        await FecharAsync();
    }

    // ---------- pino ----------

    [FatoDoViewer]
    public async Task Destaque_com_nota_mostra_o_pino_acessivel_so_o_pino_recebe_o_mouse_e_sem_nota_nao_ha_pino()
    {
        await AbrirAsync(Doze(), 3);
        var s = await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        var comNota = Item(3, s.Paginas[0].Retangulos, true);
        var semNota = Item(5, [new RetanguloNormalizado(0.1, 0.4, 0.5, 0.45)], false);
        await AdicionarAsync(comNota);
        await AdicionarAsync(semNota);

        var pino = await EsperarPinoAsync(comNota.Id);

        Assert.Equal("BUTTON", pino.Tag);
        Assert.Equal("Nota na página 3", pino.Aria);
        Assert.Equal("auto", pino.Ev);
        Assert.Equal("none", pino.EvCamada);
        Assert.True(pino.TemSvg);
        Assert.InRange(pino.W, 20, 24);
        Assert.InRange(pino.H, 20, 24);
        Assert.Equal(0, pino.Tab);
        Assert.Equal(1, (await _amb.JsAsync("window.__n.pinos()")).GetInt32());
        // Onde nao e o pino, o ponto cai no texto (a selecao com o mouse continua possivel).
        var faixa = await _amb.JsAsync("(() => { const s = getSelection(); const r = s.getRangeAt(0).getBoundingClientRect(); return { x: (r.left + r.right) / 2 + 40, y: (r.top + r.bottom) / 2 }; })()");
        var alvo = (await _amb.JsAsync($"window.__n.noPonto({faixa.GetProperty("x").GetDouble().ToString(CultureInfo.InvariantCulture)}, {faixa.GetProperty("y").GetDouble().ToString(CultureInfo.InvariantCulture)})")).GetString() ?? "";
        Assert.DoesNotContain("marcasLayer", alvo, StringComparison.Ordinal);
        Assert.DoesNotContain("pino", alvo, StringComparison.Ordinal);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task O_pino_sobrevive_ao_descarte_da_pagina_ao_zoom_e_a_reabertura_e_some_quando_a_nota_some()
    {
        var relativo = Doze();
        await AbrirAsync(relativo, 3);
        var s = await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        var item = Item(3, s.Paginas[0].Retangulos, true);
        await AdicionarAsync(item);
        var antes = await EsperarPinoAsync(item.Id);
        var pagina = await _amb.JsAsync("(() => { const r = document.querySelector('.page[data-n=\"3\"]').getBoundingClientRect(); return { l: r.left, t: r.top }; })()");
        var relX = antes.L - pagina.GetProperty("l").GetDouble();
        var relY = antes.T - pagina.GetProperty("t").GetDouble();

        // Como no app (o host manda limparSelecao ao gravar): sem selecao viva. Uma pagina que guarda a ponta de uma selecao NAO e descartada (E4-4).
        await _amb.JsAsync("getSelection().removeAllRanges(); true");
        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(8))).Sucesso);
        await ProntaAsync(8);
        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(20))).Sucesso);
        await ProntaAsync(20);
        Assert.True(await _amb.EsperarAsync(async () => !(await _amb.JsAsync("!!document.querySelector('.page[data-n=\"3\"] canvas')")).GetBoolean(), TimeSpan.FromSeconds(10)), "a pagina 3 deveria ter sido descartada");
        Assert.Null(await PinoAsync(item.Id));

        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(3))).Sucesso);
        await ProntaAsync(3);
        var depois = await EsperarPinoAsync(item.Id);
        var paginaDepois = await _amb.JsAsync("(() => { const r = document.querySelector('.page[data-n=\"3\"]').getBoundingClientRect(); return { l: r.left, t: r.top }; })()");
        Assert.True(Math.Abs((depois.L - paginaDepois.GetProperty("l").GetDouble()) - relX) < 1.5 && Math.Abs((depois.T - paginaDepois.GetProperty("t").GetDouble()) - relY) < 1.5, "o pino mudou de lugar na pagina recriada");

        foreach (var zoom in new[] { 2.0, 1.0 })
        {
            Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirZoomAsync(ZoomDoViewer.ComFator(zoom)))).Sucesso);
            await ProntaAsync(3);
            await Task.Delay(400);
            await EsperarPinoAsync(item.Id);
            await AssertPinoAlinhadoAsync(3, item.Id, $"zoom {zoom}");
        }

        // A nota sumiu (excluida): o host atualiza o destaque sem nota e o pino sai.
        Assert.True((await _amb.Executar(() => _amb.Controlador.AtualizarDestaqueAsync(item with { TemNota = false }))).Sucesso);
        Assert.True(await _amb.EsperarAsync(async () => await PinoAsync(item.Id) is null, TimeSpan.FromSeconds(6)), "o pino deveria ter saido");

        // Reabrir: o host manda definirDestaques de novo.
        await FecharAsync();
        await AbrirAsync(relativo, 3);
        Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirDestaquesAsync([item]))).Sucesso);
        await EsperarPinoAsync(item.Id);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Clique_real_no_pino_emite_pinoClicado_e_nao_destaqueClicado_Enter_e_Espaco_tambem()
    {
        await AbrirAsync(Doze(), 3);
        var s = await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        var item = Item(3, s.Paginas[0].Retangulos, true);
        await AdicionarAsync(item);
        var pino = await EsperarPinoAsync(item.Id);
        await _sel.LimparAsync();
        _pinos.Clear();
        _cliques.Clear();

        await ClicarAsync(pino.Cx, pino.Cy);
        Assert.True(await EsperarFilaAsync(_pinos), "pinoClicado (mouse) nao chegou");
        Assert.Equal(item.Id, Assert.Single(_pinos));
        Assert.Empty(_cliques);

        _pinos.Clear();
        Assert.True((await _amb.JsAsync("window.__n.focar('.pino')")).GetBoolean());
        await _amb.TeclaAsync("Enter", "Enter", 13, 0, "\r");
        Assert.True(await EsperarFilaAsync(_pinos), "pinoClicado (Enter) nao chegou");

        _pinos.Clear();
        await _amb.TeclaAsync(" ", "Space", 32, 0, " ");
        Assert.True(await EsperarFilaAsync(_pinos), "pinoClicado (Espaco) nao chegou");
        Assert.Equal(item.Id, _pinos.Last());
        Assert.Empty(_cliques);
        await FecharAsync();
    }

    // ---------- destaques focaveis ----------

    [FatoDoViewer]
    public async Task Destaque_e_alcancavel_por_Tab_com_anel_visivel_Enter_emite_destaqueClicado_e_as_setas_andam_entre_destaques()
    {
        await AbrirAsync(Doze(), 3);
        var s = await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        var a = Item(3, s.Paginas[0].Retangulos, false);
        var b = Item(3, [new RetanguloNormalizado(0.1, 0.5, 0.5, 0.55)], false);
        await AdicionarAsync(a);
        await AdicionarAsync(b);
        await _amb.EsperarAsync(async () => (await _amb.JsAsync("document.querySelectorAll('.hlFoco').length")).GetInt32() == 2, TimeSpan.FromSeconds(6));
        await _sel.LimparAsync();
        Assert.Equal(1, (await _amb.JsAsync("document.querySelectorAll('.hlFoco[tabindex=\"0\"]').length")).GetInt32()); // roving: so um no Tab
        Assert.True((await _amb.JsAsync("(() => { document.getElementById('areaDeLeitura')?.focus(); return true; })()")).GetBoolean());

        Ativo? ativo = null;
        for (var i = 0; i < 30 && ativo?.Tipo != "destaque"; i++)
        {
            await _amb.TeclaAsync("Tab", "Tab", 9);
            ativo = await LerAsync<Ativo>("window.__n.ativo()");
        }

        Assert.Equal("destaque", ativo!.Tipo);
        Assert.True(ativo.FocusVisible, "o destaque focado por teclado precisa de anel visivel");
        Assert.NotEqual("none", ativo.Outline);
        Assert.Equal("Destaque na página 3", ativo.Aria);

        _cliques.Clear();
        await _amb.TeclaAsync("Enter", "Enter", 13, 0, "\r");
        Assert.True(await EsperarFilaAsync(_cliques), "destaqueClicado (Enter) nao chegou");
        Assert.Equal(Guid.Parse(ativo.Id!), _cliques.Last());

        var primeiro = ativo.Id;
        await _amb.TeclaAsync("ArrowDown", "ArrowDown", 40);
        var seguinte = await LerAsync<Ativo>("window.__n.ativo()");
        Assert.Equal("destaque", seguinte.Tipo);
        Assert.NotEqual(primeiro, seguinte.Id);
        await FecharAsync();
    }

    // ---------- rotacao: alinhamento do pino ----------

    private static byte[] FixtureDeRotacao(int graus) =>
        PdfsDeSelecao.Gerar([new PaginaDeSelecao(595, 842, graus, [new TrechoNoPdf(100, 700, 24, "um marmore branco"), new TrechoNoPdf(100, 600, 24, "segundo trecho")])]);

    [FatoDoViewer]
    public async Task Rotacao_0_90_180_270_o_pino_fica_na_margem_esquerda_da_pagina_na_altura_do_trecho()
    {
        var relatorio = new StringBuilder("rotacao | pino cx (px) | pino cy (px) | topo do retangulo (px) | erro vertical (px) | dentro da pagina\n");
        var falhas = new List<string>();
        foreach (var graus in new[] { 0, 90, 180, 270 })
        {
            var relativo = Copiar($"nota-rot{graus}.pdf", FixtureDeRotacao(graus));
            await AbrirAsync(relativo, 1, 1.0);
            Assert.Equal(1, await _sel.PrepararAsync(1, "marmorebranco"));
            await _sel.LimparAsync();
            await _sel.SelecionarPorRangeAsync();
            var s = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == "marmorebranco");
            Assert.NotNull(s);
            var item = Item(1, s!.Paginas[0].Retangulos, true);
            await AdicionarAsync(item);
            var pino = await EsperarPinoAsync(item.Id);
            var erro = await ErroDoPinoAsync(1, item.Id);
            relatorio.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{graus} | {pino.Cx:F1} | {pino.Cy:F1} | {erro.TopoDoRetangulo:F1} | {erro.ErroVertical:F2} | {erro.Dentro}"));
            if (!erro.Dentro || erro.ErroVertical > 1.5)
            {
                falhas.Add($"rot{graus}: erro vertical {erro.ErroVertical:F2} px, dentro da pagina {erro.Dentro}");
            }

            await FecharAsync();
        }

        _saida.WriteLine(relatorio.ToString());
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_RESULTADOS_VIEWER");
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, "pino-rotacao.txt"), relatorio.ToString(), Encoding.UTF8);
        }

        Assert.True(falhas.Count == 0, "alinhamento do pino: " + string.Join(" || ", falhas));
    }

    private async Task AssertPinoAlinhadoAsync(int pagina, Guid id, string rotulo)
    {
        var e = await ErroDoPinoAsync(pagina, id);
        Assert.True(e.Dentro && e.ErroVertical <= 1.5, $"{rotulo}: pino fora de alinhamento ({e.ErroVertical:F2} px; dentro={e.Dentro})");
    }

    /// <summary>O centro do pino contra o centro do retangulo MAIS ALTO do destaque na tela (que e o que o viewer desenhou, ja rotacionado).</summary>
    private async Task<ErroDoPino> ErroDoPinoAsync(int pagina, Guid id)
    {
        var j = await _amb.JsAsync($$"""
            (() => {
              const m = window.__alexDiag.marcas().find((x) => x.pagina === {{pagina}}); const i = m.itens.find((x) => x.id === '{{id}}');
              const topo = i.retangulos.reduce((a, b) => (b.y < a.y ? b : a));
              const p = i.pino; const c = m.caixaDaPagina;
              const clamp = Math.max(c.y + 2 + 11, topo.y + topo.h / 2);
              return { topo: topo.y, centroDoRetangulo: topo.y + topo.h / 2, pinoCy: p.y + p.h / 2, esperado: clamp, dentro: p.x >= c.x - 0.5 && p.x + p.w <= c.x + c.w + 0.5 && p.y >= c.y - 0.5 && p.y + p.h <= c.y + c.h + 0.5 };
            })()
            """);
        return new ErroDoPino(j.GetProperty("topo").GetDouble(), Math.Abs(j.GetProperty("pinoCy").GetDouble() - j.GetProperty("esperado").GetDouble()), j.GetProperty("dentro").GetBoolean());
    }

    private sealed record ErroDoPino(double TopoDoRetangulo, double ErroVertical, bool Dentro);

    private sealed record Botao(string Texto, string? Kbd, string? Atalho, double Cx, double Cy, int Tab);

    private sealed record BarraDeBotoes(bool Visivel, List<Botao> Botoes);

    private sealed record Pino(double Cx, double Cy, double L, double T, double W, double H, string Aria, string Tag, string Ev, string EvCamada, int Tab, bool TemSvg, int Html);

    private sealed record Ativo(string? Tipo, string? Id, bool FocusVisible, string Outline, string OutlineLargura, string? Aria);
}
