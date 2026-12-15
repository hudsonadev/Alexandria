using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E5-4 no viewer REAL (WebView2/PDF.js): contorno das ocorrencias da busca na camada de texto, ocorrencia atual, virtualizacao, limpeza, troca de livro,
/// pagina com milhares de ocorrencias e a garantia de que as marcas nao atrapalham selecao, Ctrl+H nem cliques. PDFs sinteticos (texto conhecido);
/// os livros reais ficam em OcorrenciasNosLivrosReaisTests.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class OcorrenciasNoViewerTests : IClassFixture<AmbienteDoViewer>, IDisposable
{
    private readonly AmbienteDoViewer _amb;
    private readonly AjudanteDeSelecao _sel;
    private readonly ITestOutputHelper _saida;
    private readonly ConcurrentQueue<OcorrenciaMarcada> _marcadas = new();
    private readonly Action<OcorrenciaMarcada> _aoMarcar;

    public OcorrenciasNoViewerTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _sel = new AjudanteDeSelecao(ambiente);
        _saida = saida;
        _aoMarcar = m => _marcadas.Enqueue(m);
        _amb.Controlador.AoMarcarOcorrencia += _aoMarcar;
    }

    public void Dispose() => _amb.Controlador.AoMarcarOcorrencia -= _aoMarcar;

    // Auxiliar JS do TESTE: le o que o viewer desenhou (nao faz parte do viewer).
    private const string Js = """
        window.__o = {
          marcas(n) {
            const camada = document.querySelector('.page[data-n="' + n + '"] .buscaLayer');
            const lista = camada ? [...camada.querySelectorAll('.bm')] : [];
            const cs = camada ? getComputedStyle(camada) : null;
            return {
              camada: !!camada, evCamada: cs ? cs.pointerEvents : null, z: cs ? cs.zIndex : null, ariaHidden: camada ? camada.getAttribute('aria-hidden') : null,
              total: lista.length, atuais: lista.filter((e) => e.classList.contains('atual')).length,
              ordensAtuais: [...new Set(lista.filter((e) => e.classList.contains('atual')).map((e) => +e.dataset.o))],
              ordens: [...new Set(lista.map((e) => +e.dataset.o))].sort((a, b) => a - b),
              ev: [...new Set(lista.map((e) => getComputedStyle(e).pointerEvents))],
              contorno: lista.length ? getComputedStyle(lista[0]).outlineStyle + ' ' + getComputedStyle(lista[0]).outlineColor : null,
              fundoAtual: lista.some((e) => e.classList.contains('atual')) ? getComputedStyle(lista.find((e) => e.classList.contains('atual'))).backgroundColor : null,
              fundoComum: lista.some((e) => !e.classList.contains('atual')) ? getComputedStyle(lista.find((e) => !e.classList.contains('atual'))).backgroundColor : null,
              caixas: lista.slice(0, 40).map((e) => { const r = e.getBoundingClientRect(); return { o: +e.dataset.o, l: r.left, t: r.top, r: r.right, b: r.bottom, atual: e.classList.contains('atual') }; }),
            };
          },
          camadas() { return [...document.querySelectorAll('.buscaLayer')].map((c) => +c.parentElement.dataset.n); },
          texto(n) { const t = document.querySelector('.page[data-n="' + n + '"] .textLayer'); return t ? t.textContent : null; },
          noPonto(x, y) { const e = document.elementFromPoint(x, y); return e ? (e.className || e.tagName) : null; },
          rolagem() { return document.getElementById('leitor').scrollTop; },
          pagina(n) { const r = document.querySelector('.page[data-n="' + n + '"]').getBoundingClientRect(); return { l: r.left, t: r.top, w: r.width, h: r.height }; },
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

    private async Task AbrirAsync(string relativo, int pagina = 1)
    {
        var r = await _amb.Executar(() => _amb.Controlador.AbrirAsync(new PedidoDeAbertura(relativo, pagina, 0, ZoomDoViewer.ComFator(1.0))));
        Assert.True(r.Sucesso, "abrir " + relativo);
        await _sel.InstalarAsync();
        await _amb.JsAsync(Js);
        await ProntaAsync(pagina);
        _marcadas.Clear();
    }

    private async Task FecharAsync() => Assert.True((await _amb.Executar(() => _amb.Controlador.FecharAsync())).Sucesso);

    private async Task ProntaAsync(int n) =>
        Assert.True(await _amb.EsperarAsync(async () => (await _amb.JsAsync($"document.querySelector('.page[data-n=\"{n}\"]')?.dataset.pronta === '1'")).GetBoolean(), TimeSpan.FromSeconds(20)), "pagina " + n + " nao ficou pronta");

    private static TrechoNoPdf Linha(int k, string texto, double x = 72) => new(x, 780 - (k * 24), 14, texto);

    private static PaginaDeSelecao Pagina(params string[] linhas) => new(595, 842, 0, [.. linhas.Select((t, k) => Linha(k, t))]);

    private Task<Resultado> DefinirAsync(string[] termos, bool prefixo = false, int? pagina = null, int ordem = 1, string? id = null) =>
        _amb.Executar(() => _amb.Controlador.DefinirOcorrenciasAsync(termos, prefixo, pagina is null ? null : new OcorrenciaAtual(pagina.Value, ordem), id));

    private Task<Resultado> LimparAsync() => _amb.Executar(() => _amb.Controlador.LimparOcorrenciasAsync());

    private async Task<Marcas> MarcasAsync(int n) =>
        JsonSerializer.Deserialize<Marcas>((await _amb.JsAsync($"window.__o.marcas({n})")).GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    private async Task<Marcas> EsperarMarcasAsync(int n, Func<Marcas, bool> condicao, string quando)
    {
        Marcas? ultima = null;
        Assert.True(await _amb.EsperarAsync(async () => condicao(ultima = await MarcasAsync(n)), TimeSpan.FromSeconds(12)), $"pagina {n}: {quando}. Ultimo estado: {JsonSerializer.Serialize(ultima)}");
        return ultima!;
    }

    private async Task<OcorrenciaMarcada> EsperarEventoAsync(string quando)
    {
        OcorrenciaMarcada? e = null;
        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(_marcadas.TryDequeue(out e)), TimeSpan.FromSeconds(15)), "ocorrenciaMarcada nao chegou: " + quando);
        return e!;
    }

    private async Task<JsonElement> DiagAsync() => await _amb.JsAsync("window.__alexDiag.ocorrencias()");

    private async Task<JsonElement> DetalhesAsync(int n) => await _amb.JsAsync($"window.__alexDiag.ocorrenciasDaPagina({n})");

    // ---------- marcacao basica ----------

    [FatoDoViewer]
    public async Task Termo_simples_contorna_todas_as_ocorrencias_e_so_a_atual_leva_o_veu_sem_dourado()
    {
        var livro = Copiar("oc-simples.pdf", PdfsDeSelecao.Gerar([Pagina("A virtude e a alma", "outra linha sem nada", "virtude de novo e virtude")]));
        await AbrirAsync(livro);

        Assert.True((await DefinirAsync(["virtude"], pagina: 1, ordem: 2, id: "busca-1")).Sucesso);

        var evento = await EsperarEventoAsync("achada");
        Assert.Equal((1, 2, true, "busca-1"), (evento.Pagina, evento.OrdemNaPagina, evento.Achada, evento.Id));
        var m = await EsperarMarcasAsync(1, x => x.Total > 0, "sem marcas");
        Assert.Equal([1, 2, 3], m.Ordens);
        Assert.Equal(1, m.Atuais);
        Assert.Equal([2], m.OrdensAtuais);
        Assert.Contains("solid", m.Contorno, StringComparison.Ordinal);
        Assert.Contains("rgb(14, 23, 38)", m.Contorno, StringComparison.Ordinal);                // azul-noite da receita
        Assert.Equal("rgba(14, 23, 38, 0.16)", m.FundoAtual);                                    // o veu so na atual
        Assert.Equal("rgba(0, 0, 0, 0)", m.FundoComum);                                          // as outras: so contorno
        Assert.DoesNotContain("217, 164, 65", m.Contorno + m.FundoAtual, StringComparison.Ordinal);   // ouro e de destaque do usuario, nunca da busca
        Assert.Equal("true", m.AriaHidden);

        // As marcas caem sobre as palavras: a caixa de cada uma toca o texto "virtude" da camada de texto.
        var tocam = (await _amb.JsAsync("""
            (() => { const out = []; const camada = document.querySelector('.page[data-n="1"] .textLayer');
              const spans = [...camada.querySelectorAll('span')].filter((s) => /virtude/.test(s.textContent));
              for (const b of document.querySelectorAll('.page[data-n="1"] .buscaLayer .bm')) { const r = b.getBoundingClientRect();
                out.push(spans.some((s) => { const q = s.getBoundingClientRect(); return r.left < q.right && r.right > q.left && r.top < q.bottom && r.bottom > q.top; })); }
              return out; })()
            """)).EnumerateArray().Select(e => e.GetBoolean()).ToArray();
        Assert.Equal(3, tocam.Length);
        Assert.All(tocam, Assert.True);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Acento_caixa_e_ligatura_nao_atrapalham_a_busca_como_no_indice()
    {
        var livro = Copiar("oc-acentos.pdf", PdfsDeSelecao.Gerar([Pagina("A ação do CORAÇÃO", "Acao sem acento e ACAO em caixa alta", "eficiente e éficiente")]));
        await AbrirAsync(livro);

        await DefinirAsync(["acao"]);
        var m = await EsperarMarcasAsync(1, x => x.Total > 0, "acao");
        Assert.Equal([1, 2, 3], m.Ordens);                                              // ação, Acao, ACAO

        await DefinirAsync(["CORAÇÃO"]);
        m = await EsperarMarcasAsync(1, x => x.Ordens.Length == 1, "coracao");
        Assert.Equal([1], m.Ordens);

        await DefinirAsync(["coracao"]);
        await EsperarMarcasAsync(1, x => x.Ordens.Length == 1, "coracao sem acento");

        await DefinirAsync(["eficiente"]);
        m = await EsperarMarcasAsync(1, x => x.Ordens.Length == 2, "acento so de um lado");
        Assert.Equal([1, 2], m.Ordens);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Frase_de_varias_palavras_e_prefixo_do_ultimo_termo_seguem_a_regra_do_indice()
    {
        var livro = Copiar("oc-frase.pdf", PdfsDeSelecao.Gerar([Pagina("a virtude moral e a virtude intelectual", "virtudes e virtuoso", "moral virtude")]));
        await AbrirAsync(livro);

        await DefinirAsync(["virtude moral"]);                                           // frase: palavras adjacentes e na ordem
        var m = await EsperarMarcasAsync(1, x => x.Total > 0, "frase");
        Assert.Equal([1], m.Ordens);

        await DefinirAsync(["virtude"], prefixo: false);
        m = await EsperarMarcasAsync(1, x => x.Total > 0, "sem prefixo");
        Assert.Equal([1, 2, 3], m.Ordens);                                               // virtude, virtude, virtude (nao "virtudes")

        await DefinirAsync(["virtude"], prefixo: true);
        m = await EsperarMarcasAsync(1, x => x.Ordens.Length == 4, "com prefixo");
        Assert.Equal([1, 2, 3, 4], m.Ordens);                                            // + virtudes (virtuoso nao comeca por "virtude")
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Palavra_de_uma_ou_duas_letras_em_busca_de_varias_palavras_nao_e_contornada()
    {
        var livro = Copiar("oc-curtas.pdf", PdfsDeSelecao.Gerar([Pagina("a virtude e a alma de a mundo", "virtude de novo")]));
        await AbrirAsync(livro);

        await DefinirAsync(["a", "virtude"]);                                            // a pagina casa (tem "a" e "virtude"), mas so "virtude" e contornada
        var m = await EsperarMarcasAsync(1, x => x.Total > 0, "varias palavras");
        Assert.Equal(2, m.Total);
        Assert.Equal(2, (await DetalhesAsync(1)).GetProperty("ocorrencias").EnumerateArray().Count(o => !o.GetProperty("curta").GetBoolean()));

        await DefinirAsync(["a"]);                                                       // sozinha, vale
        m = await EsperarMarcasAsync(1, x => x.Total == 3, "palavra curta sozinha");
        Assert.Equal([1, 2, 3], m.Ordens);

        // A curta que e a ATUAL ainda ganha o veu (R-B7: a ocorrencia que o painel mostra precisa aparecer).
        _marcadas.Clear();
        await DefinirAsync(["a", "virtude"], pagina: 1, ordem: 1);
        var e = await EsperarEventoAsync("curta atual");
        Assert.True(e.Achada);
        m = await EsperarMarcasAsync(1, x => x.Atuais == 1, "atual curta");
        Assert.Equal(1, m.Atuais);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Palavra_partida_com_hifen_no_fim_da_linha_e_achada_como_no_indice()
    {
        var livro = Copiar("oc-hifen.pdf", PdfsDeSelecao.Gerar([Pagina("o mamí-", "fero grande e o mami-fero pequeno", "outro mamífero aqui")]));
        await AbrirAsync(livro);
        _saida.WriteLine("texto da camada: " + (await _amb.JsAsync("window.__o.texto(1)")).GetString());

        await DefinirAsync(["mamifero"], pagina: 1, ordem: 1);
        var e = await EsperarEventoAsync("hifen");

        var d = await DetalhesAsync(1);
        _saida.WriteLine("ocorrencias: " + d.GetRawText());
        Assert.True(e.Achada, "mamifero partido em duas linhas deveria ser achado");
        Assert.True(d.GetProperty("ocorrencias").GetArrayLength() >= 2);
        var m = await EsperarMarcasAsync(1, x => x.Total > 0, "marcas do hifen");
        Assert.True(m.Atuais >= 1);
        await FecharAsync();
    }

    // ---------- atual, troca, virtualizacao ----------

    [FatoDoViewer]
    public async Task Trocar_a_atual_move_o_veu_e_cada_comando_responde_com_o_seu_id()
    {
        var livro = Copiar("oc-troca.pdf", PdfsDeSelecao.Gerar([Pagina("virtude virtude virtude", "e mais uma virtude")]));
        await AbrirAsync(livro);

        await DefinirAsync(["virtude"], pagina: 1, ordem: 1, id: "a1");
        Assert.Equal("a1", (await EsperarEventoAsync("primeira")).Id);
        var m = await EsperarMarcasAsync(1, x => x.Atuais == 1 && x.OrdensAtuais.SequenceEqual([1]), "atual 1");

        await DefinirAsync(["virtude"], pagina: 1, ordem: 4, id: "a2");
        var e2 = await EsperarEventoAsync("segunda");
        Assert.Equal(("a2", true, 4), (e2.Id, e2.Achada, e2.OrdemNaPagina));
        m = await EsperarMarcasAsync(1, x => x.OrdensAtuais.SequenceEqual([4]), "atual 4");
        Assert.Equal(1, m.Atuais);
        Assert.Equal([1, 2, 3, 4], m.Ordens);

        await DefinirAsync(["virtude"]);                                                 // sem atual: so contornos, nenhum veu, e nenhuma resposta
        m = await EsperarMarcasAsync(1, x => x.Atuais == 0 && x.Total > 0, "sem atual");
        await Task.Delay(200);
        Assert.Empty(_marcadas);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Ocorrencia_que_o_viewer_nao_acha_responde_achada_false_e_o_painel_segue_como_autoridade()
    {
        var livro = Copiar("oc-nao-achada.pdf", PdfsDeSelecao.Gerar([Pagina("so duas virtude aqui virtude"), Pagina("nada")]));
        await AbrirAsync(livro);

        await DefinirAsync(["virtude"], pagina: 1, ordem: 5);                            // o indice diria 5; o viewer so ve 2
        var e = await EsperarEventoAsync("ordem alem");
        Assert.False(e.Achada);
        Assert.Equal(5, e.OrdemNaPagina);
        var m = await EsperarMarcasAsync(1, x => x.Total > 0, "contornos mesmo assim");
        Assert.Equal(0, m.Atuais);                                                       // nenhum veu inventado
        Assert.Equal([1, 2], m.Ordens);

        await DefinirAsync(["virtude"], pagina: 2, ordem: 1);                            // pagina sem a palavra
        Assert.False((await EsperarEventoAsync("pagina sem a palavra")).Achada);

        await DefinirAsync(["virtude"], pagina: 99, ordem: 1);                           // pagina que o livro nao tem
        var inexistente = await EsperarEventoAsync("pagina inexistente");
        Assert.Equal((99, false), (inexistente.Pagina, inexistente.Achada));
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Pagina_virtualizada_marca_ao_renderizar_perde_a_camada_ao_ser_podada_e_volta_ao_voltar()
    {
        var paginas = Enumerable.Range(1, 30).Select(n => Pagina($"pagina {n}", "a virtude desta pagina", "e outra virtude aqui")).ToList();
        var livro = Copiar("oc-virtual.pdf", PdfsDeSelecao.Gerar(paginas));
        await AbrirAsync(livro);

        // A atual esta longe e nao desenhada: o viewer rola ate la, marca ao renderizar e so entao responde.
        await DefinirAsync(["virtude"], pagina: 25, ordem: 2, id: "longe");
        var e = await EsperarEventoAsync("pagina distante");
        Assert.Equal((25, 2, true, "longe"), (e.Pagina, e.OrdemNaPagina, e.Achada, e.Id));
        var m = await EsperarMarcasAsync(25, x => x.Total > 0, "marcas na pagina 25");
        Assert.Equal([2], m.OrdensAtuais);
        Assert.True((await _amb.JsAsync("window.__o.rolagem()")).GetDouble() > 1000, "o viewer rolou ate a pagina");

        // Visitando outras regioes o virtualizador poda a pagina 25 (descarta canvas, texto e camadas): a camada de busca vai junto, sem sobra no DOM.
        foreach (var destino in new[] { 12, 3, 28 })
        {
            await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(destino));
            await ProntaAsync(destino);
        }

        await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(1));
        await ProntaAsync(1);
        Assert.True(await _amb.EsperarAsync(async () => !(await _amb.JsAsync("window.__o.camadas()")).EnumerateArray().Select(x => x.GetInt32()).Contains(25), TimeSpan.FromSeconds(10)),
            "a pagina 25 foi podada e a camada de busca devia ter ido junto");
        Assert.True((await _amb.JsAsync("[...document.querySelectorAll('.buscaLayer')].every((c) => !!c.parentElement.querySelector('.textLayer'))")).GetBoolean(), "toda camada de busca esta numa pagina com camada de texto");

        // Voltando, a pagina renderiza de novo e as marcas voltam (a busca continua valendo).
        await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(1));
        await EsperarMarcasAsync(1, x => x.Total == 2, "marcas ao renderizar de novo");
        Assert.Equal(0, (await MarcasAsync(1)).Atuais);
        await FecharAsync();
    }

    // ---------- limpar, trocar de livro, fechar ----------

    [FatoDoViewer]
    public async Task Limpar_apaga_tudo_e_e_idempotente()
    {
        var livro = Copiar("oc-limpar.pdf", PdfsDeSelecao.Gerar([Pagina("virtude virtude"), Pagina("virtude")]));
        await AbrirAsync(livro);
        await DefinirAsync(["virtude"], pagina: 1, ordem: 1);
        await EsperarEventoAsync("antes de limpar");
        await EsperarMarcasAsync(1, x => x.Total == 2, "marcas");

        Assert.True((await LimparAsync()).Sucesso);
        await EsperarMarcasAsync(1, x => !x.Camada, "camada some");
        Assert.Empty((await _amb.JsAsync("window.__o.camadas()")).EnumerateArray());
        Assert.False((await DiagAsync()).GetProperty("ativa").GetBoolean());

        Assert.True((await LimparAsync()).Sucesso);                                      // de novo: nada acontece
        Assert.Empty((await _amb.JsAsync("window.__o.camadas()")).EnumerateArray());

        // Pagina que renderiza DEPOIS de limpar nao ganha marca.
        await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(2));
        await ProntaAsync(2);
        await Task.Delay(300);
        Assert.Empty((await _amb.JsAsync("window.__o.camadas()")).EnumerateArray());
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Trocar_de_livro_e_fechar_nao_deixam_marca_nem_busca_para_o_proximo()
    {
        var a = Copiar("oc-livro-a.pdf", PdfsDeSelecao.Gerar([Pagina("virtude aqui")]));
        var b = Copiar("oc-livro-b.pdf", PdfsDeSelecao.Gerar([Pagina("virtude ali tambem")]));
        await AbrirAsync(a);
        await DefinirAsync(["virtude"], pagina: 1, ordem: 1);
        await EsperarEventoAsync("livro A");
        await EsperarMarcasAsync(1, x => x.Total == 1, "marca no A");

        await AbrirAsync(b);                                                             // abrir outro livro limpa a busca do anterior
        await Task.Delay(400);
        Assert.False((await DiagAsync()).GetProperty("ativa").GetBoolean());
        Assert.Empty((await _amb.JsAsync("window.__o.camadas()")).EnumerateArray());
        Assert.Empty(_marcadas);

        await DefinirAsync(["virtude"]);
        await EsperarMarcasAsync(1, x => x.Total == 1, "marca no B");
        await FecharAsync();
        Assert.False((await DiagAsync()).GetProperty("ativa").GetBoolean());
        Assert.Empty((await _amb.JsAsync("window.__o.camadas()")).EnumerateArray());
    }

    [FatoDoViewer]
    public async Task Pedir_a_busca_sem_livro_aberto_e_recusado_pelo_host_e_nada_chega_ao_viewer()
    {
        var r = await DefinirAsync(["virtude"], pagina: 1);

        Assert.False(r.Sucesso);
    }

    // ---------- desempenho: pagina com milhares de ocorrencias ----------

    [FatoDoViewer]
    public async Task Pagina_com_milhares_de_ocorrencias_respeita_o_limite_de_marcas_sem_travar_e_a_atual_sempre_aparece()
    {
        const int linhas = 200, porLinha = 30;
        var texto = string.Join(' ', Enumerable.Repeat("que", porLinha));
        var pagina = new PaginaDeSelecao(595, 842, 0, [.. Enumerable.Range(0, linhas).Select(i => new TrechoNoPdf(10, 830 - (i * 4), 3, texto))]);
        var livro = Copiar("oc-milhares.pdf", PdfsDeSelecao.Gerar([pagina, Pagina("so uma que aqui")]));
        await AbrirAsync(livro);

        var relogio = Stopwatch.StartNew();
        await DefinirAsync(["que"], pagina: 1, ordem: 5500, id: "milhares");
        var e = await EsperarEventoAsync("milhares");
        var msAteResponder = relogio.Elapsed.TotalMilliseconds;
        var m = await EsperarMarcasAsync(1, x => x.Total > 0, "marcas");

        var d = await DiagAsync();
        var p1 = d.GetProperty("paginas").EnumerateArray().First(x => x.GetProperty("pagina").GetInt32() == 1);
        var limite = d.GetProperty("limite").GetInt32();
        _saida.WriteLine($"achadas={p1.GetProperty("achadas").GetInt32()} desenhadas={p1.GetProperty("desenhadas").GetInt32()} marcas={p1.GetProperty("marcas").GetInt32()} limite={limite} msDaPagina={p1.GetProperty("ms").GetDouble()} msAteResponder={msAteResponder:F0}");

        Assert.Equal(400, limite);
        Assert.Equal(linhas * porLinha, p1.GetProperty("achadas").GetInt32());
        Assert.True(e.Achada, "a atual (5500) existe e e sempre desenhada, mesmo acima do limite");
        Assert.Equal(1, m.Atuais);
        Assert.Equal([5500], m.OrdensAtuais);
        Assert.True(m.Total <= limite + 2, $"marcas demais na pagina: {m.Total}");   // limite + a atual (que pode ocupar mais de um retangulo)
        Assert.True(p1.GetProperty("ms").GetDouble() < 1500, "a pagina com 6000 ocorrencias nao pode demorar para marcar");

        // A interface nao congelou: um frame de animacao chega logo depois.
        var frame = await _amb.JsAsync("new Promise((r) => { const t = performance.now(); requestAnimationFrame(() => r(performance.now() - t)); })");
        Assert.True(frame.GetDouble() < 500, "o viewer ficou sem responder");

        // Pagina de uma ocorrencia so: instantanea e completa.
        await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(2));
        await EsperarMarcasAsync(2, x => x.Total == 1, "pagina com uma");
        var p2 = (await DiagAsync()).GetProperty("paginas").EnumerateArray().First(x => x.GetProperty("pagina").GetInt32() == 2);
        _saida.WriteLine("pagina com uma ocorrencia: " + p2.GetProperty("ms").GetDouble() + " ms");
        Assert.True(p2.GetProperty("ms").GetDouble() < 200);
        await FecharAsync();
    }

    // ---------- nao interfere com selecao, Ctrl+H e cliques ----------

    [FatoDoViewer]
    public async Task As_marcas_nao_recebem_mouse_nao_atrapalham_a_selecao_nem_o_Ctrl_H_e_ficam_entre_o_texto_e_as_marcas_do_usuario()
    {
        var livro = Copiar("oc-selecao.pdf", PdfsDeSelecao.Gerar([Pagina("A virtude e a alma", "texto para selecionar com o mouse", "outra virtude")]));
        await AbrirAsync(livro);
        await DefinirAsync(["virtude"], pagina: 1, ordem: 1);
        await EsperarEventoAsync("marcado");
        var m = await EsperarMarcasAsync(1, x => x.Total == 2, "marcas");

        // Nenhum elemento da busca recebe o mouse e a camada fica abaixo das marcas do usuario (z 2) e acima do texto.
        Assert.Equal("none", m.EvCamada);
        Assert.Equal(["none"], m.Ev);
        Assert.Equal("1", m.Z);
        var centro = m.Caixas[0];
        var noPonto = (await _amb.JsAsync($"window.__o.noPonto({(centro.L + centro.R) / 2}, {(centro.T + centro.B) / 2})")).GetString();
        Assert.DoesNotContain("bm", noPonto ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("buscaLayer", noPonto ?? string.Empty, StringComparison.Ordinal);

        // Selecao por mouse real continua dando a citacao certa, com as marcas por cima.
        Assert.Equal(1, await _sel.PrepararAsync(1, "textoparaselecionarcomomouse"));
        await _sel.LimparAsync();
        await _sel.SelecionarPorMouseAsync(0);
        var s = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == "textoparaselecionarcomomouse");
        Assert.NotNull(s);

        // Selecionar a propria palavra marcada funciona (o clique atravessa o contorno).
        Assert.Equal(1, await _sel.PrepararAsync(1, "outravirtude"));
        await _sel.LimparAsync();
        await _sel.SelecionarPorMouseAsync(0);
        Assert.NotNull(await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == "outravirtude"));

        _amb.LimparFilas();
        await _amb.TeclaAsync("h", "KeyH", 72, 2);
        await Task.Delay(150);
        Assert.Equal(["Ctrl+H"], _amb.Atalhos.ToArray());                               // o atalho chega ao host como sempre
        await FecharAsync();
    }

    private sealed record Caixa(int O, double L, double T, double R, double B, bool Atual);

    private sealed record Marcas(
        bool Camada, string? EvCamada, string? Z, string? AriaHidden, int Total, int Atuais, int[] OrdensAtuais, int[] Ordens, string[] Ev,
        string? Contorno, string? FundoAtual, string? FundoComum, Caixa[] Caixas);
}
