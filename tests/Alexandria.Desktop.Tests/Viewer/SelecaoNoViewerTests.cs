using System.Globalization;
using System.Text;
using System.Text.Json;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E4-1 no viewer REAL (WebView2/PDF.js): selecao longa (1, 2, 3 e 8 paginas, camadas ausentes, mais de 500 retangulos, colapsada, sem
/// texto), limparSelecao e a regressao de rotacao 12/12 (/Rotate 0, 90, 180, 270 x 3 paginas, zoom 100% e 200%). Nada e gravado.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class SelecaoNoViewerTests : IClassFixture<AmbienteDoViewer>
{
    private readonly AmbienteDoViewer _amb;
    private readonly AjudanteDeSelecao _sel;
    private readonly ITestOutputHelper _saida;

    public SelecaoNoViewerTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _sel = new AjudanteDeSelecao(ambiente);
        _saida = saida;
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

    private async Task AbrirAsync(string relativo, int pagina = 1, ZoomDoViewer? zoom = null)
    {
        var r = await _amb.Executar(() => _amb.Controlador.AbrirAsync(new PedidoDeAbertura(relativo, pagina, 0, zoom ?? ZoomDoViewer.ComFator(1.0))));
        Assert.True(r.Sucesso, "abrir " + relativo);
        await _sel.InstalarAsync();
        await ProntaAsync(pagina);
    }

    private async Task FecharAsync() => Assert.True((await _amb.Executar(() => _amb.Controlador.FecharAsync())).Sucesso);

    private async Task ProntaAsync(int n) =>
        Assert.True(await _amb.EsperarAsync(async () => (await _amb.JsAsync($"document.querySelector('.page[data-n=\"{n}\"]')?.dataset.pronta === '1'")).GetBoolean(), TimeSpan.FromSeconds(20)), "pagina " + n + " nao ficou pronta");

    private static PaginaDeSelecao PaginaComTexto(int n) =>
        new(595, 842, 0, [.. Enumerable.Range(0, 8).Select(k => new TrechoNoPdf(72, 760 - (k * 30), 14, $"Pagina{n} linha{k} texto{n}{k} de teste"))]);

    private byte[] DozePaginas() => PdfsDeSelecao.Gerar([.. Enumerable.Range(1, 24).Select(PaginaComTexto)]);

    private Task<SelecaoDoLeitor?> ComSelecaoAsync() => _sel.EsperarAsync(s => s.TemSelecao);

    // ---------- selecao longa ----------

    [FatoDoViewer]
    public async Task Selecao_de_uma_pagina_e_completa_e_so_aparece_com_selecao_real()
    {
        await AbrirAsync(Copiar("doze.pdf", DozePaginas()), 3);
        Assert.Equal(1, await _sel.PrepararAsync(3, "Pagina3linha2texto32deteste"));
        await _sel.LimparAsync();

        await _sel.SelecionarPorRangeAsync();
        var s = await ComSelecaoAsync();

        Assert.NotNull(s);
        Assert.False(s!.Incompleta);
        Assert.True(s.PodeGravar);
        var p = Assert.Single(s.Paginas);
        Assert.Equal(3, p.Pagina);
        Assert.Equal("Pagina3 linha2 texto32 de teste", p.Citacao);
        Assert.Single(p.Retangulos);   // uma linha, varios spans: mesclados
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Duas_paginas_adjacentes_passam_um_destaque_por_pagina_e_nao_sao_incompletas()
    {
        await AbrirAsync(Copiar("doze.pdf", DozePaginas()), 3);
        await ProntaAsync(4);
        await _sel.LimparAsync();

        await _amb.JsAsync("window.__t.selecionarPaginas(3, 4)");
        var s = await ComSelecaoAsync();

        Assert.NotNull(s);
        Assert.False(s!.Incompleta);
        Assert.True(s.PodeGravar);
        Assert.Equal([3, 4], s.Paginas.Select(p => p.Pagina));
        Assert.All(s.Paginas, p => Assert.Equal(8, p.Retangulos.Count));
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Tres_paginas_sao_incompletas_e_so_as_pontas_sao_descritas()
    {
        await AbrirAsync(Copiar("doze.pdf", DozePaginas()), 4);
        await ProntaAsync(3);
        await ProntaAsync(5);
        await _sel.LimparAsync();

        await _amb.JsAsync("window.__t.selecionarPaginas(3, 5)");
        var s = await ComSelecaoAsync();

        Assert.NotNull(s);
        Assert.True(s!.Incompleta);
        Assert.False(s.PodeGravar);
        Assert.Equal([3, 5], s.Paginas.Select(p => p.Pagina));
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Oito_paginas_de_distancia_sao_incompletas_mesmo_com_a_primeira_virtualizada()
    {
        await AbrirAsync(Copiar("doze.pdf", DozePaginas()), 3);
        await _sel.LimparAsync();
        _saida.WriteLine("camadas apos abrir: " + (await _amb.JsAsync("[...document.querySelectorAll('.textLayer')].map(t => t.parentElement.dataset.n).join(',')")).GetString());
        // Ancora no inicio da pagina 3 (camada de texto viva), vai ate a 11: o virtualizador descarta a camada da 3.
        await _amb.JsAsync("(() => { const d = document.querySelector('.page[data-n=\"3\"]'); const n = d.querySelector('.textLayer span').firstChild; getSelection().setBaseAndExtent(n, 0, n, 3); return true; })()");
        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(8))).Sucesso);   // passo intermediario: o virtualizador so poda com mais de 7 camadas
        await ProntaAsync(8);
        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(11))).Sucesso);
        await ProntaAsync(11);
        // E4-4: a pagina que guarda a ponta da selecao NAO e podada (senao o Chromium reancora a selecao no que sobrou); a camada fica.
        Assert.True(await _amb.JsAsync("!!document.querySelector('.page[data-n=\"3\"] .textLayer')") is { ValueKind: System.Text.Json.JsonValueKind.True }, "a camada da pagina 3 guarda a ponta da selecao e nao pode ser podada");
        // A camada some por outro motivo: remove-a e aciona o gancho do virtualizador (o caso que este teste cobre: ponta sem camada de texto).
        await _amb.JsAsync("document.querySelector('.page[data-n=\"3\"] .textLayer').remove(); window.__alexDiag.reavaliarSelecao(); true");
        _amb.LimparFilas();
        await _amb.JsAsync("(() => { const d = document.querySelector('.page[data-n=\"3\"]'); const w = document.querySelector('.page[data-n=\"11\"] .textLayer'); const l = []; const t = document.createTreeWalker(w, NodeFilter.SHOW_TEXT); for (let x = t.nextNode(); x; x = t.nextNode()) l.push(x); getSelection().setBaseAndExtent(d, 0, l[l.length - 1], l[l.length - 1].data.length); return true; })()");

        var s = await ComSelecaoAsync();

        Assert.NotNull(s);
        Assert.True(s!.Incompleta);
        Assert.False(s.PodeGravar);
        Assert.InRange(s.Paginas.Count, 1, 2);
        Assert.Equal(11, s.Paginas[^1].Pagina);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Pagina_do_meio_sem_camada_de_texto_marca_incompleta()
    {
        await AbrirAsync(Copiar("doze.pdf", DozePaginas()), 4);
        await ProntaAsync(3);
        await ProntaAsync(5);
        await _amb.JsAsync("document.querySelector('.page[data-n=\"4\"] .textLayer').remove(); true");
        await _sel.LimparAsync();

        await _amb.JsAsync("(() => { const f = (n, ult) => { const w = document.createTreeWalker(document.querySelector('.page[data-n=\"' + n + '\"] .textLayer'), NodeFilter.SHOW_TEXT); const l = []; for (let x = w.nextNode(); x; x = w.nextNode()) l.push(x); return ult ? l[l.length - 1] : l[0]; }; const b = f(5, true); getSelection().setBaseAndExtent(f(3, false), 0, b, b.data.length); return true; })()");
        var s = await ComSelecaoAsync();

        Assert.NotNull(s);
        Assert.True(s!.Incompleta);
        Assert.False(s.PodeGravar);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Duas_paginas_com_a_segunda_sem_camada_de_texto_sao_incompletas_e_descrevem_so_a_primeira()
    {
        await AbrirAsync(Copiar("doze.pdf", DozePaginas()), 3);
        await ProntaAsync(4);
        await _amb.JsAsync("document.querySelector('.page[data-n=\"4\"] .textLayer').remove(); true");
        await _sel.LimparAsync();

        await _amb.JsAsync("(() => { const w = document.createTreeWalker(document.querySelector('.page[data-n=\"3\"] .textLayer'), NodeFilter.SHOW_TEXT); const a = w.nextNode(); const d4 = document.querySelector('.page[data-n=\"4\"]'); getSelection().setBaseAndExtent(a, 0, d4, d4.childNodes.length); return true; })()");
        var s = await ComSelecaoAsync();

        Assert.NotNull(s);
        Assert.True(s!.Incompleta);
        Assert.Equal(3, Assert.Single(s.Paginas).Pagina);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Mais_de_500_retangulos_numa_pagina_limita_a_500_e_marca_incompleta()
    {
        await AbrirAsync(Copiar("muitas-linhas.pdf", PdfsDeSelecao.Gerar([PdfsDeSelecao.ComMuitasLinhas(600, 4.8, 4)])), 1);
        await _sel.LimparAsync();

        await _amb.JsAsync("window.__t.selecionarPaginas(1, 1)");
        var s = await ComSelecaoAsync();

        Assert.NotNull(s);
        Assert.True(s!.Incompleta);
        Assert.False(s.PodeGravar);
        Assert.Equal(500, Assert.Single(s.Paginas).Retangulos.Count);
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Selecao_colapsada_e_limpar_selecao_avisam_que_nao_ha_selecao()
    {
        await AbrirAsync(Copiar("doze.pdf", DozePaginas()), 3);
        Assert.Equal(1, await _sel.PrepararAsync(3, "Pagina3linha2texto32deteste"));
        await _sel.LimparAsync();
        await _sel.SelecionarPorRangeAsync();
        Assert.NotNull(await ComSelecaoAsync());

        // Colapsar (clicar sem arrastar): evento sem selecao.
        _amb.LimparFilas();
        await _amb.JsAsync("getSelection().collapseToStart(); true");
        var vazia = await _sel.EsperarAsync(s => !s.TemSelecao);
        Assert.NotNull(vazia);
        Assert.Equal(SelecaoDoLeitor.Vazia, vazia);

        // Comando limparSelecao do host.
        await _sel.SelecionarPorRangeAsync();
        Assert.NotNull(await ComSelecaoAsync());
        _amb.LimparFilas();
        Assert.True((await _amb.Executar(() => _amb.Controlador.LimparSelecaoAsync())).Sucesso);
        Assert.NotNull(await _sel.EsperarAsync(s => !s.TemSelecao));
        Assert.True((await _amb.JsAsync("getSelection().isCollapsed")).GetBoolean());
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Pdf_sem_texto_nunca_gera_evento_com_selecao_e_o_viewer_segue_funcionando()
    {
        await AbrirAsync(Copiar("sem-texto.pdf", PdfsDeSelecao.Gerar([new PaginaDeSelecao(595, 842, 0, []), new PaginaDeSelecao(595, 842, 0, [])])), 1);
        _amb.LimparFilas();

        await _amb.JsAsync("(() => { const p = document.querySelector('.page[data-n=\"1\"]'); getSelection().selectAllChildren(p); return true; })()");
        await Task.Delay(800);

        Assert.Empty(_amb.Selecoes);
        Assert.Equal(0, (await _amb.JsAsync("window.__alexDiag.selecao().descartadas")).GetInt32());
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Fechar_e_abrir_outro_livro_nao_deixam_selecao_para_tras_e_nada_vem_depois_do_fechar()
    {
        var relativo = Copiar("doze.pdf", DozePaginas());
        await AbrirAsync(relativo, 3);
        Assert.Equal(1, await _sel.PrepararAsync(3, "Pagina3linha2texto32deteste"));
        await _sel.SelecionarPorRangeAsync();
        Assert.NotNull(await ComSelecaoAsync());

        await FecharAsync();
        await Task.Delay(400);
        _amb.LimparFilas();
        await AbrirAsync(relativo, 3);
        await Task.Delay(400);

        Assert.True((await _amb.JsAsync("getSelection().isCollapsed")).GetBoolean());
        Assert.DoesNotContain(_amb.Selecoes, s => s.TemSelecao);
        await FecharAsync();
    }

    // ---------- regressao de rotacao 12/12 ----------

    private static readonly (string Nome, PaginaDeSelecao Pagina, string Alvo, (double X, double Y, double F, string T)[] Linhas)[] CasosBase =
    [
        ("A4 palavra", new PaginaDeSelecao(595, 842, 0, []), "marmore", [(100, 700, 24, "um marmore branco")]),
        ("Letter linha", new PaginaDeSelecao(612, 792, 0, []), "bibliotecadealexandria", [(60, 400, 18, "a biblioteca de alexandria queimou")]),
        ("A5 duas linhas", new PaginaDeSelecao(420, 595, 0, []), "primeiralinhadetextosegundalinhadotrecho", [(50, 500, 14, "primeira linha de texto"), (50, 480, 14, "segunda linha do trecho")]),
    ];

    private static byte[] FixtureDeRotacao(int graus) =>
        PdfsDeSelecao.Gerar([.. CasosBase.Select(c => c.Pagina with { Rotacao = graus, Trechos = [.. c.Linhas.Select(l => new TrechoNoPdf(l.X, l.Y, l.F, l.T))] })]);

    [FatoDoViewer]
    public async Task Rotacao_12_de_12_o_retangulo_normalizado_bate_com_o_PdfPig_em_zoom_100_e_200_e_e_o_mesmo_nos_dois()
    {
        var relatorio = new StringBuilder("rotacao | caso | zoom | metodo | linhas | iouX min | erroX max pt | erroCentroY max pt | difZoom max (normalizado)\n");
        var ok = 0;
        var falhas = new List<string>();
        foreach (var graus in new[] { 0, 90, 180, 270 })
        {
            var bytes = FixtureDeRotacao(graus);
            var relativo = Copiar($"rot{graus}.pdf", bytes);
            for (var c = 0; c < CasosBase.Length; c++)
            {
                var pagina = c + 1;
                var oraculo = OraculoDePdf.Ler(FixtureDeRotacao(0), pagina);   // gemeo sem rotacao: o espaco normalizado do DATA-MODEL
                var esperadas = OraculoDePdf.LinhasDoTrecho(oraculo, CasosBase[c].Alvo)!;
                Assert.NotNull(esperadas);
                Assert.Equal(CasosBase[c].Linhas.Length, esperadas.Count);
                // O oraculo e o desenho do gerador: a linha de base conhecida e o X conhecido (nao depende do /Rotate).
                Assert.Equal(CasosBase[c].Linhas[0].Y, esperadas[0].Base, 0.01);
                Assert.True(esperadas[0].X0 >= CasosBase[c].Linhas[0].X - 0.5, "o trecho nao pode comecar antes do X desenhado");

                var porZoom = new List<IReadOnlyList<RetanguloNormalizado>>();
                foreach (var zoom in new[] { 1.0, 2.0 })
                {
                    await AbrirAsync(relativo, pagina, ZoomDoViewer.ComFator(zoom));
                    Assert.Equal(1, await _sel.PrepararAsync(pagina, CasosBase[c].Alvo));
                    foreach (var metodo in graus == 0 || c != 1 ? new[] { "range" } : new[] { "range", "mouse" })
                    {
                        await _sel.LimparAsync();
                        if (metodo == "range")
                        {
                            await _sel.SelecionarPorRangeAsync();
                        }
                        else
                        {
                            await _sel.SelecionarPorMouseAsync(graus);
                        }

                        var s = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == CasosBase[c].Alvo);
                        var rotulo = $"rot{graus} caso{c + 1} zoom{zoom * 100:0} {metodo}";
                        if (s is null)
                        {
                            falhas.Add(rotulo + ": citacao inesperada: " + string.Join("|", _amb.Selecoes.Select(x => string.Concat(x.Paginas.Select(p => p.Citacao)))));
                            continue;
                        }

                        Assert.Equal(pagina, Assert.Single(s.Paginas).Pagina);
                        var m = Comparador.Comparar(oraculo, esperadas, s.Paginas[0].Retangulos);
                        relatorio.AppendLine($"{graus} | {c + 1} | {zoom * 100:0}% | {metodo} | {m.Linhas.Count} | {AjudanteDeSelecao.F(m.IouXMin)} | {AjudanteDeSelecao.F(m.ErroXMaxPt)} | {AjudanteDeSelecao.F(m.ErroCentroYMaxPt)} | -");
                        if (!m.Passou)
                        {
                            falhas.Add(rotulo + ": " + m.Problema);
                        }

                        if (metodo == "range")
                        {
                            porZoom.Add(s.Paginas[0].Retangulos);
                        }
                    }

                    await FecharAsync();
                }

                Assert.Equal(2, porZoom.Count);
                var dif = Comparador.DiferencaMaxima(porZoom[0], porZoom[1]);
                relatorio.AppendLine($"{graus} | {c + 1} | 100x200 | - | - | - | - | - | {AjudanteDeSelecao.F(dif)}");
                if (dif > Comparador.ToleranciaEntreZoomsNormalizada)
                {
                    falhas.Add($"rot{graus} caso{c + 1}: retangulo difere entre 100% e 200% em {dif:F4}");
                }
                else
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
            File.WriteAllText(Path.Combine(pasta, "selecao-rotacao.txt"), relatorio.ToString(), Encoding.UTF8);
        }

        Assert.True(falhas.Count == 0 && ok == 12, $"rotacao {ok}/12; falhas: " + string.Join(" || ", falhas));
    }

    [FatoDoViewer]
    public async Task CropBox_com_origem_negativa_e_Rotate_180_tambem_bate_com_o_PdfPig()
    {
        var pagina = new PaginaDeSelecao(595, 842, 180, [new TrechoNoPdf(100, 400, 20, "zebradois")], MediaBox: [-50, -50, 545, 792], CropBox: [20, 30, 500, 700]);
        var bytes = PdfsDeSelecao.Gerar([pagina]);
        var oraculo = OraculoDePdf.Ler(PdfsDeSelecao.Gerar([pagina with { Rotacao = 0 }]), 1);
        Assert.Equal(pagina.CaixaVisivel, oraculo.Caixa);
        var esperadas = OraculoDePdf.LinhasDoTrecho(oraculo, "zebradois")!;
        await AbrirAsync(Copiar("cropbox.pdf", bytes), 1, ZoomDoViewer.ComFator(1.0));
        Assert.Equal(1, await _sel.PrepararAsync(1, "zebradois"));
        await _sel.LimparAsync();

        await _sel.SelecionarPorRangeAsync();
        var s = await _sel.EsperarAsync(x => x.TemSelecao);

        Assert.NotNull(s);
        var m = Comparador.Comparar(oraculo, esperadas, s!.Paginas[0].Retangulos);
        Assert.True(m.Passou, m.Problema);
        await FecharAsync();
    }
}
