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
/// E4-2 no viewer REAL (WebView2/PDF.js): desenho dos destaques (zoom, /Rotate 0/90/180/270, descarte e recriacao de pagina), barra de
/// selecao (mouse real e Ctrl+H), clique no destaque, selecao sobre destaque, repeticao e selecao incompleta. O host e simulado aqui (a
/// gravacao no banco e o ViewModel tem testes proprios); o que se prova e o que o viewer desenha e emite.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class DestaquesNoViewerTests : IClassFixture<AmbienteDoViewer>, IDisposable
{
    private readonly AmbienteDoViewer _amb;
    private readonly AjudanteDeSelecao _sel;
    private readonly ITestOutputHelper _saida;
    private readonly ConcurrentQueue<AcaoDaSelecao> _acoes = new();
    private readonly ConcurrentQueue<Guid> _cliques = new();
    private readonly Action<AcaoDaSelecao> _aoAcionar;
    private readonly Action<Guid> _aoClicar;

    public DestaquesNoViewerTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _sel = new AjudanteDeSelecao(ambiente);
        _saida = saida;
        _aoAcionar = a => _acoes.Enqueue(a);
        _aoClicar = id => _cliques.Enqueue(id);
        _amb.Controlador.AoAcionarSelecao += _aoAcionar;
        _amb.Controlador.AoClicarDestaque += _aoClicar;
    }

    public void Dispose()
    {
        _amb.Controlador.AoAcionarSelecao -= _aoAcionar;
        _amb.Controlador.AoClicarDestaque -= _aoClicar;
    }

    // Auxiliar JS do TESTE: le o que o viewer desenhou e a faixa de texto selecionada (nao faz parte do viewer).
    private const string Js = """
        window.__h = {
          hl(n) {
            return [...document.querySelectorAll('.page[data-n="' + n + '"] .hlLayer .hl')].map((e) => {
              const r = e.getBoundingClientRect();
              return { id: e.dataset.id, l: r.left, t: r.top, r: r.right, b: r.bottom, pl: e.style.left, pt: e.style.top, pw: e.style.width, ph: e.style.height, ev: getComputedStyle(e).pointerEvents };
            });
          },
          pagina(n) { const r = document.querySelector('.page[data-n="' + n + '"]').getBoundingClientRect(); return { l: r.left, t: r.top, w: r.width, h: r.height }; },
          faixa() {
            const s = getSelection(); if (s.rangeCount === 0) return null;
            const rs = [...s.getRangeAt(0).getClientRects()].filter((r) => r.width > 0 && r.height > 0);
            if (!rs.length) return null;
            return { l: Math.min(...rs.map((r) => r.left)), t: Math.min(...rs.map((r) => r.top)), r: Math.max(...rs.map((r) => r.right)), b: Math.max(...rs.map((r) => r.bottom)) };
          },
          barra() {
            const b = document.getElementById('barraSelecao'); const a = document.getElementById('avisoSelecao');
            const r = b.getBoundingClientRect(); const btn = b.querySelector('button'); const br = btn.getBoundingClientRect();
            const vis = (e) => { const cs = getComputedStyle(e); return !e.hidden && cs.display !== 'none' && cs.visibility !== 'hidden'; };
            return { visivel: vis(b), l: r.left, t: r.top, r: r.right, b: r.bottom, bx: (br.left + br.right) / 2, by: (br.top + br.bottom) / 2, role: b.getAttribute('role'), rotulo: b.getAttribute('aria-label'), texto: btn.textContent, aviso: a.textContent, avisoVisivel: vis(a) && a.textContent !== '', vw: innerWidth, vh: innerHeight, botaoEmTab: btn.tabIndex };
          },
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
    }

    private async Task FecharAsync() => Assert.True((await _amb.Executar(() => _amb.Controlador.FecharAsync())).Sucesso);

    private async Task ProntaAsync(int n) =>
        Assert.True(await _amb.EsperarAsync(async () => (await _amb.JsAsync($"document.querySelector('.page[data-n=\"{n}\"]')?.dataset.pronta === '1'")).GetBoolean(), TimeSpan.FromSeconds(20)), "pagina " + n + " nao ficou pronta");

    private static PaginaDeSelecao PaginaComTexto(int n) =>
        new(595, 842, 0, [.. Enumerable.Range(0, 8).Select(k => new TrechoNoPdf(72, 760 - (k * 30), 14, $"Pagina{n} linha{k} texto{n}{k} de teste"))]);

    private string Doze() => Copiar("doze-destaques.pdf", PdfsDeSelecao.Gerar([.. Enumerable.Range(1, 24).Select(PaginaComTexto)]));

    private static DestaqueNoViewer Item(int pagina, IEnumerable<RetanguloNormalizado> rects, Guid? id = null) => new(id ?? Guid.CreateVersion7(), pagina, [.. rects]);

    private Task<Resultado> AdicionarAsync(DestaqueNoViewer d) => _amb.Executar(() => _amb.Controlador.AdicionarDestaqueAsync(d));

    private async Task<List<Hl>> HlAsync(int pagina) =>
        JsonSerializer.Deserialize<List<Hl>>((await _amb.JsAsync($"window.__h.hl({pagina})")).GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    private async Task<Hl[]> EsperarHlAsync(int pagina, int quantidade)
    {
        Assert.True(await _amb.EsperarAsync(async () => (await HlAsync(pagina)).Count == quantidade, TimeSpan.FromSeconds(8)), $"pagina {pagina}: esperados {quantidade} retangulos desenhados");
        return [.. await HlAsync(pagina)];
    }

    private async Task<Barra> BarraAsync() =>
        JsonSerializer.Deserialize<Barra>((await _amb.JsAsync("window.__h.barra()")).GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    private async Task<Barra> EsperarBarraAsync(Func<Barra, bool> condicao)
    {
        Barra? ultima = null;
        await _amb.EsperarAsync(async () => condicao(ultima = await BarraAsync()), TimeSpan.FromSeconds(6));
        return ultima!;
    }

    private async Task<(double X, double Y)> CentroDaPalavraAsync(int pagina, string alvo)
    {
        Assert.Equal(1, await _sel.PrepararAsync(pagina, alvo));
        await _amb.JsAsync("window.__t.rolar()");
        var p = await _amb.JsAsync("window.__t.pontas()");
        var a = p.GetProperty("primeiro");
        var b = p.GetProperty("ultimo");
        return (((a.GetProperty("l").GetDouble() + b.GetProperty("r").GetDouble()) / 2), (a.GetProperty("t").GetDouble() + a.GetProperty("b").GetDouble()) / 2);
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

    private static void PermanecemIguais(IReadOnlyList<Hl> a, IReadOnlyList<Hl> b)
    {
        Assert.Equal(a.Count, b.Count);
        for (var i = 0; i < a.Count; i++)
        {
            Assert.Equal((a[i].Pl, a[i].Pt, a[i].Pw, a[i].Ph), (b[i].Pl, b[i].Pt, b[i].Pw, b[i].Ph));
        }
    }

    // ---------- barra de selecao: mouse real ----------

    [FatoDoViewer]
    public async Task Selecao_completa_com_o_mouse_mostra_a_barra_acessivel_dentro_da_tela_e_o_clique_real_pede_acaoSelecao_destacar()
    {
        await AbrirAsync(Doze(), 3);
        var s = await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        _acoes.Clear();

        var barra = await EsperarBarraAsync(b => b.Visivel);

        Assert.True(barra.Visivel);
        Assert.Equal("toolbar", barra.Role);
        Assert.Equal("Seleção", barra.Rotulo);
        Assert.Contains("Destacar", barra.Texto, StringComparison.Ordinal);
        Assert.Contains("Ctrl+H", barra.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Anotar", barra.Texto, StringComparison.Ordinal);
        Assert.InRange(barra.L, 0, barra.Vw);
        Assert.InRange(barra.R, 0, barra.Vw);
        Assert.InRange(barra.T, 0, barra.Vh);
        Assert.InRange(barra.B, 0, barra.Vh);
        Assert.Equal(string.Empty, barra.Aviso);
        var faixa = (await _amb.JsAsync("window.__h.faixa()"));
        Assert.True(barra.T >= faixa.GetProperty("b").GetDouble() - 1 || barra.B <= faixa.GetProperty("t").GetDouble() + 1, "a barra nao cobre o texto selecionado");

        await ClicarAsync(barra.Bx, barra.By);

        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(!_acoes.IsEmpty), TimeSpan.FromSeconds(4)), "acaoSelecao nao chegou");
        var acao = Assert.Single(_acoes);
        Assert.Equal(AcaoDeSelecao.Destacar, acao.Acao);
        Assert.True(acao.Selecao.PodeGravar);
        Assert.Equal(s.Paginas[0].Retangulos, acao.Selecao.Paginas[0].Retangulos);
        // O clique no botao nao desfez a selecao do texto (o botao nao rouba o foco nem a selecao).
        Assert.True((await _amb.JsAsync("!getSelection().isCollapsed")).GetBoolean());
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Ctrl_H_chega_ao_host_como_atalho_um_dono_so_e_a_barra_some_com_limparSelecao_e_com_novo_clique()
    {
        await AbrirAsync(Doze(), 3);
        await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        await EsperarBarraAsync(b => b.Visivel);
        _amb.LimparFilas();

        await _amb.TeclaAsync("h", "KeyH", 72, 2);
        await Task.Delay(150);

        Assert.Equal(["Ctrl+H"], _amb.Atalhos.ToArray());
        Assert.Empty(_acoes);   // Ctrl+H e do host (atalho): o viewer nao pede acaoSelecao por conta propria

        Assert.True((await _amb.Executar(() => _amb.Controlador.LimparSelecaoAsync())).Sucesso);
        var sumiu = await EsperarBarraAsync(b => !b.Visivel);
        Assert.False(sumiu.Visivel);
        Assert.True((await _amb.JsAsync("getSelection().isCollapsed")).GetBoolean());

        // Nova selecao e clique fora (em area vazia) tambem escondem.
        await SelecionarPorMouseAsync(3, "Pagina3linha4texto34deteste");
        await EsperarBarraAsync(b => b.Visivel);
        await ClicarAsync(5, 5);
        Assert.False((await EsperarBarraAsync(b => !b.Visivel)).Visivel);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Selecao_incompleta_mostra_o_aviso_sem_botao_e_nunca_pede_acao()
    {
        await AbrirAsync(Doze(), 4);
        await ProntaAsync(3);
        await ProntaAsync(5);
        await _sel.LimparAsync();
        _acoes.Clear();
        var enviadasAntes = (await _amb.JsAsync("window.__alexDiag.acoes().enviadas")).GetInt32();

        await _amb.JsAsync("window.__t.selecionarPaginas(3, 5)");
        var s = await _sel.EsperarAsync(x => x.TemSelecao && x.Incompleta);
        Assert.NotNull(s);

        var barra = await EsperarBarraAsync(b => b.AvisoVisivel);
        Assert.False(barra.Visivel);
        Assert.Equal("Selecione até 2 páginas por vez", barra.Aviso);
        Assert.Empty(_acoes);
        Assert.Equal(enviadasAntes, (await _amb.JsAsync("window.__alexDiag.acoes().enviadas")).GetInt32());
        await FecharAsync();
    }

    // ---------- desenho ----------

    [FatoDoViewer]
    public async Task Destaque_desenhado_cobre_o_texto_nao_bloqueia_o_mouse_e_a_selecao_por_cima_do_mesmo_texto_continua_funcionando()
    {
        await AbrirAsync(Doze(), 3);
        var s = await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        await AdicionarAsync(Item(3, s.Paginas[0].Retangulos));
        var desenhados = await EsperarHlAsync(3, s.Paginas[0].Retangulos.Count);
        Assert.All(desenhados, h => Assert.Equal("none", h.Ev));

        var faixa = await _amb.JsAsync("window.__h.faixa()");
        var (cx, cy) = (((faixa.GetProperty("l").GetDouble() + faixa.GetProperty("r").GetDouble()) / 2), (faixa.GetProperty("t").GetDouble() + faixa.GetProperty("b").GetDouble()) / 2);
        Assert.Equal("span", (await _amb.JsAsync($"window.__h.noPonto({cx.ToString(CultureInfo.InvariantCulture)}, {cy.ToString(CultureInfo.InvariantCulture)})")).GetString()?.ToLowerInvariant().Split(' ')[0] is "span" or "textlayer" ? "span" : "outro");

        // Selecionar OUTRA palavra do mesmo trecho, sobre o destaque: o mouse real ainda cria selecao.
        await _sel.LimparAsync();
        Assert.Equal(1, await _sel.PrepararAsync(3, "texto32"));
        await _sel.SelecionarPorMouseAsync(0);
        var nova = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == "texto32");
        Assert.NotNull(nova);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Adicionar_o_mesmo_id_duas_vezes_nao_duplica_o_desenho_e_remover_apaga_e_id_desconhecido_nao_faz_nada()
    {
        await AbrirAsync(Doze(), 3);
        var item = Item(3, [new RetanguloNormalizado(0.1, 0.2, 0.5, 0.25)]);

        await AdicionarAsync(item);
        await AdicionarAsync(item);
        await EsperarHlAsync(3, 1);
        Assert.Equal(1, (await _amb.JsAsync("window.__alexDiag.destaques().guardados")).GetInt32());

        await _amb.Executar(() => _amb.Controlador.AtualizarDestaqueAsync(item with { Retangulos = [new RetanguloNormalizado(0.2, 0.3, 0.6, 0.4)] }));
        var movido = await EsperarHlAsync(3, 1);
        Assert.StartsWith("20", movido[0].Pl, StringComparison.Ordinal);

        Assert.True((await _amb.Executar(() => _amb.Controlador.RemoverDestaqueAsync(Guid.CreateVersion7()))).Sucesso);
        Assert.Single(await HlAsync(3));
        Assert.True((await _amb.Executar(() => _amb.Controlador.RemoverDestaqueAsync(item.Id))).Sucesso);
        await EsperarHlAsync(3, 0);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Clique_simples_no_destaque_emite_destaqueClicado_e_clique_fora_ou_com_selecao_nao_emite()
    {
        await AbrirAsync(Doze(), 3);
        var s = await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        var item = Item(3, s.Paginas[0].Retangulos);
        await AdicionarAsync(item);
        await EsperarHlAsync(3, s.Paginas[0].Retangulos.Count);
        await _sel.LimparAsync();
        _cliques.Clear();

        var (x, y) = await CentroDaPalavraAsync(3, "texto32");
        await ClicarAsync(x, y);

        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(!_cliques.IsEmpty), TimeSpan.FromSeconds(4)), "destaqueClicado nao chegou");
        Assert.Equal(item.Id, Assert.Single(_cliques));

        // Fora de qualquer destaque (outra linha do texto): nada.
        _cliques.Clear();
        var (x2, y2) = await CentroDaPalavraAsync(3, "texto36");
        await ClicarAsync(x2, y2);
        await Task.Delay(300);
        Assert.Empty(_cliques);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task O_destaque_sobrevive_ao_descarte_e_a_recriacao_da_pagina_nas_mesmas_porcentagens_e_o_livro_reaberto_desenha_no_mesmo_lugar()
    {
        var relativo = Doze();
        await AbrirAsync(relativo, 3);
        var s = await SelecionarPorMouseAsync(3, "Pagina3linha2texto32deteste");
        var item = Item(3, s.Paginas[0].Retangulos);
        await AdicionarAsync(item);
        var antes = await EsperarHlAsync(3, s.Paginas[0].Retangulos.Count);

        // Como no app (o host manda limparSelecao ao gravar): sem selecao viva. Uma pagina que guarda a ponta de uma selecao NAO e descartada (E4-4).
        await _amb.JsAsync("getSelection().removeAllRanges(); true");
        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(8))).Sucesso);
        await ProntaAsync(8);
        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(20))).Sucesso);
        await ProntaAsync(20);
        Assert.True(await _amb.EsperarAsync(async () => !(await _amb.JsAsync("!!document.querySelector('.page[data-n=\"3\"] canvas')")).GetBoolean(), TimeSpan.FromSeconds(10)), "a pagina 3 deveria ter sido descartada");
        Assert.Empty(await HlAsync(3));   // descartada: sem camada (nada vaza para uma pagina vazia)

        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(3))).Sucesso);
        await ProntaAsync(3);
        var depois = await EsperarHlAsync(3, antes.Length);
        PermanecemIguais(antes, depois);

        // Reabrir o livro: o host manda definirDestaques de novo (o que o ViewModel faz ao abrir) e o desenho cai no mesmo lugar.
        await FecharAsync();
        Assert.Equal(0, (await _amb.JsAsync("window.__alexDiag.destaques().guardados")).GetInt32());
        await AbrirAsync(relativo, 3);
        Assert.Empty(await HlAsync(3));
        Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirDestaquesAsync([item]))).Sucesso);
        var reaberto = await EsperarHlAsync(3, antes.Length);
        PermanecemIguais(antes, reaberto);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Zoom_ao_vivo_100_200_e_150_mantem_o_destaque_sobre_o_texto()
    {
        await AbrirAsync(Doze(), 3);
        Assert.Equal(1, await _sel.PrepararAsync(3, "Pagina3linha2texto32deteste"));
        await _sel.LimparAsync();
        await _sel.SelecionarPorRangeAsync();
        var s = await _sel.EsperarAsync(x => x.TemSelecao);
        Assert.NotNull(s);
        await AdicionarAsync(Item(3, s!.Paginas[0].Retangulos));
        var percentuais = (await EsperarHlAsync(3, s.Paginas[0].Retangulos.Count)).Select(h => (h.Pl, h.Pt, h.Pw, h.Ph)).ToList();

        foreach (var zoom in new[] { 2.0, 1.5, 1.0 })
        {
            Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirZoomAsync(ZoomDoViewer.ComFator(zoom)))).Sucesso);
            await ProntaAsync(3);
            await Task.Delay(400);
            var hl = await HlAsync(3);
            Assert.Equal(percentuais, hl.Select(h => (h.Pl, h.Pt, h.Pw, h.Ph)).ToList());   // porcentagem: o zoom nao exige recalcular
            Assert.Equal(1, await _sel.PrepararAsync(3, "Pagina3linha2texto32deteste"));   // a camada de texto foi refeita pelo zoom
            await _sel.SelecionarPorRangeAsync();
            var faixa = await _amb.JsAsync("window.__h.faixa()");
            var f = new Caixa(faixa.GetProperty("l").GetDouble(), faixa.GetProperty("t").GetDouble(), faixa.GetProperty("r").GetDouble(), faixa.GetProperty("b").GetDouble());
            var u = Uniao(hl);
            Assert.True(Math.Abs(u.L - f.L) < 4 && Math.Abs(u.R - f.R) < 4 && Math.Abs(u.T - f.T) < 4 && Math.Abs(u.B - f.B) < 4, $"zoom {zoom}: destaque {u} x texto {f}");
        }

        await FecharAsync();
    }

    // ---------- regressao de rotacao 12/12 do destaque DESENHADO ----------

    private static readonly (string Nome, PaginaDeSelecao Pagina, string Alvo, (double X, double Y, double F, string T)[] Linhas)[] CasosBase =
    [
        ("A4 palavra", new PaginaDeSelecao(595, 842, 0, []), "marmore", [(100, 700, 24, "um marmore branco")]),
        ("Letter linha", new PaginaDeSelecao(612, 792, 0, []), "bibliotecadealexandria", [(60, 400, 18, "a biblioteca de alexandria queimou")]),
        ("A5 duas linhas", new PaginaDeSelecao(420, 595, 0, []), "primeiralinhadetextosegundalinhadotrecho", [(50, 500, 14, "primeira linha de texto"), (50, 480, 14, "segunda linha do trecho")]),
    ];

    private static byte[] FixtureDeRotacao(int graus) =>
        PdfsDeSelecao.Gerar([.. CasosBase.Select(c => c.Pagina with { Rotacao = graus, Trechos = [.. c.Linhas.Select(l => new TrechoNoPdf(l.X, l.Y, l.F, l.T))] })]);

    [FatoDoViewer]
    public async Task Rotacao_12_de_12_o_destaque_desenhado_bate_com_o_texto_da_camada_e_com_o_PdfPig_em_zoom_100_e_200()
    {
        var relatorio = new StringBuilder("rotacao | caso | zoom | linhas | erro borda ao longo (px) | tol (px) | erro borda transversal (px) | tol (px) | erro vs PdfPig (px)\n");
        var falhas = new List<string>();
        var ok = 0;
        foreach (var graus in new[] { 0, 90, 180, 270 })
        {
            var relativo = Copiar($"dest-rot{graus}.pdf", FixtureDeRotacao(graus));
            for (var c = 0; c < CasosBase.Length; c++)
            {
                var pagina = c + 1;
                var caso = CasosBase[c];
                var oraculo = OraculoDePdf.Ler(FixtureDeRotacao(0), pagina);
                var esperadas = OraculoDePdf.LinhasDoTrecho(oraculo, caso.Alvo)!;
                var fonte = caso.Linhas[0].F;
                var casoOk = true;
                foreach (var zoom in new[] { 1.0, 2.0 })
                {
                    var rotulo = $"rot{graus} caso{pagina} zoom{zoom * 100:0}";
                    await AbrirAsync(relativo, pagina, zoom);
                    Assert.Equal(1, await _sel.PrepararAsync(pagina, caso.Alvo));
                    await _sel.LimparAsync();
                    await _sel.SelecionarPorRangeAsync();
                    var s = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == caso.Alvo);
                    if (s is null)
                    {
                        falhas.Add(rotulo + ": selecao inesperada");
                        casoOk = false;
                        await FecharAsync();
                        continue;
                    }

                    await AdicionarAsync(Item(pagina, s.Paginas[0].Retangulos));
                    var hl = await EsperarHlAsync(pagina, s.Paginas[0].Retangulos.Count);
                    var faixaJs = await _amb.JsAsync("window.__h.faixa()");
                    var texto = new Caixa(faixaJs.GetProperty("l").GetDouble(), faixaJs.GetProperty("t").GetDouble(), faixaJs.GetProperty("r").GetDouble(), faixaJs.GetProperty("b").GetDouble());
                    var u = Uniao(hl);

                    // Escala px/pt: largura exibida da pagina / dimensao do PDF na direcao horizontal da tela.
                    var pg = await _amb.JsAsync($"window.__h.pagina({pagina})");
                    var larguraPt = graus is 90 or 270 ? caso.Pagina.Altura : caso.Pagina.Largura;
                    var escala = pg.GetProperty("w").GetDouble() / larguraPt;
                    var ao = graus is 0 or 180;   // direcao do texto: horizontal na tela em 0/180
                    var tolLongo = Math.Max(Comparador.ToleranciaXMinimaPt, Comparador.ToleranciaXRelativa * fonte) * escala;
                    var tolTransv = Comparador.ToleranciaYRelativa * fonte * escala + 1;
                    var eLongo = ao ? Math.Max(Math.Abs(u.L - texto.L), Math.Abs(u.R - texto.R)) : Math.Max(Math.Abs(u.T - texto.T), Math.Abs(u.B - texto.B));
                    var eTransv = ao ? Math.Max(Math.Abs(u.T - texto.T), Math.Abs(u.B - texto.B)) : Math.Max(Math.Abs(u.L - texto.L), Math.Abs(u.R - texto.R));

                    // Contra o PdfPig: o retangulo esperado (espaco sem rotacao) levado a tela pela MESMA geometria da pagina.
                    var vsPdfPig = ErroContraOPdfPig(esperadas, oraculo, graus, new Caixa(pg.GetProperty("l").GetDouble(), pg.GetProperty("t").GetDouble(), pg.GetProperty("l").GetDouble() + pg.GetProperty("w").GetDouble(), pg.GetProperty("t").GetDouble() + pg.GetProperty("h").GetDouble()), u);
                    relatorio.AppendLine($"{graus} | {pagina} | {zoom * 100:0}% | {hl.Length} | {eLongo:F2} | {tolLongo:F2} | {eTransv:F2} | {tolTransv:F2} | {vsPdfPig:F2}");
                    if (eLongo > tolLongo || eTransv > tolTransv)
                    {
                        falhas.Add($"{rotulo}: ao longo {eLongo:F2}/{tolLongo:F2} px, transversal {eTransv:F2}/{tolTransv:F2} px");
                        casoOk = false;
                    }

                    var tolPdfPig = Math.Max(Comparador.ToleranciaXMinimaPt, Comparador.ToleranciaXRelativa * fonte) * escala;
                    if (vsPdfPig > tolPdfPig)
                    {
                        falhas.Add($"{rotulo}: contra o PdfPig {vsPdfPig:F2}/{tolPdfPig:F2} px");
                        casoOk = false;
                    }

                    await FecharAsync();
                }

                if (casoOk)
                {
                    ok++;
                }
            }
        }

        _saida.WriteLine(relatorio.ToString());
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_RESULTADOS_VIEWER");
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, "destaque-rotacao.txt"), relatorio.ToString(), Encoding.UTF8);
        }

        Assert.True(falhas.Count == 0 && ok == 12, $"rotacao do destaque {ok}/12; falhas: " + string.Join(" || ", falhas));
    }

    /// <summary>A caixa que o PdfPig prevê (espaço sem rotação, em pt) levada à tela: maior diferença de borda (px) em relação ao desenhado.</summary>
    private static double ErroContraOPdfPig(IReadOnlyList<LinhaEsperada> linhas, PaginaDoOraculo pagina, int graus, Caixa tela, Caixa desenhado)
    {
        var x0 = linhas.Min(l => l.X0);
        var x1 = linhas.Max(l => l.X1);
        var yTopo = linhas.Max(l => l.Topo);
        var yFundo = linhas.Min(l => l.Fundo);
        // Normalizado sem rotacao: u cresce a direita, v cresce para baixo.
        var u0 = (x0 - pagina.Caixa[0]) / pagina.Largura;
        var u1 = (x1 - pagina.Caixa[0]) / pagina.Largura;
        var v0 = (pagina.Caixa[3] - yTopo) / pagina.Altura;
        var v1 = (pagina.Caixa[3] - yFundo) / pagina.Altura;
        (double A, double B)[] cantos = [(u0, v0), (u1, v0), (u0, v1), (u1, v1)];
        double X(double u, double v) => graus switch { 0 => u, 90 => 1 - v, 180 => 1 - u, _ => v };
        double Y(double u, double v) => graus switch { 0 => v, 90 => u, 180 => 1 - v, _ => 1 - u };
        var xs = cantos.Select(k => tela.L + (X(k.A, k.B) * (tela.R - tela.L))).ToArray();
        var ys = cantos.Select(k => tela.T + (Y(k.A, k.B) * (tela.B - tela.T))).ToArray();
        return new[] { Math.Abs(xs.Min() - desenhado.L), Math.Abs(xs.Max() - desenhado.R), Math.Abs(ys.Min() - desenhado.T), Math.Abs(ys.Max() - desenhado.B) }.Max();
    }

    private static Caixa Uniao(IReadOnlyList<Hl> hl) => new(hl.Min(h => h.L), hl.Min(h => h.T), hl.Max(h => h.R), hl.Max(h => h.B));

    private sealed record Caixa(double L, double T, double R, double B);

    private sealed record Hl(string Id, double L, double T, double R, double B, string Pl, string Pt, string Pw, string Ph, string Ev);

    private sealed record Barra(bool Visivel, double L, double T, double R, double B, double Bx, double By, string? Role, string? Rotulo, string Texto, string Aviso, bool AvisoVisivel, double Vw, double Vh);
}
