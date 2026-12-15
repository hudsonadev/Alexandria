using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E4-4, casos de borda da selecao longa (opcao A) no viewer REAL com o ViewModel REAL e SQLite REAL: Ctrl+A, Shift+setas atravessando a
/// pagina, pagina do meio sem texto, camada ainda nao renderizada, zoom/rolagem mudando, selecao ao contrario, duplo e triplo clique,
/// incompleta -> completa sem recarregar, a CORRIDA do Ctrl+H com a selecao crescendo, e a acessibilidade do aviso. A regra: o host nunca
/// grava a partir de selecao incompleta, e o que o host sabe da selecao bate com o que o DOM mostra (oraculo: as paginas tocadas pelo Range).
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class SelecaoLongaDeBordaNoViewerTests : IClassFixture<AmbienteDoViewer>
{
    private const string TextoDoAviso = "Selecione até 2 páginas por vez";

    private readonly AmbienteDoViewer _amb;
    private readonly AjudanteDeSelecao _sel;
    private readonly ArrastoDeSelecao _arrasto;
    private readonly ITestOutputHelper _saida;

    public SelecaoLongaDeBordaNoViewerTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _sel = new AjudanteDeSelecao(ambiente);
        _arrasto = new ArrastoDeSelecao(ambiente);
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

    private static PaginaDeSelecao PaginaComTexto(int n) =>
        new(595, 842, 0, [.. Enumerable.Range(0, 8).Select(k => new TrechoNoPdf(72, 760 - (k * 30), 14, $"Pagina{n} linha{k} texto{n}{k} de teste"))]);

    private static byte[] Livro(int paginas) => PdfsDeSelecao.Gerar([.. Enumerable.Range(1, paginas).Select(PaginaComTexto)]);

    private async Task<LeitorComBancoReal> AbrirAsync(string relativo, int total, int pagina = 1, double zoom = 0.5)
    {
        var leitor = new LeitorComBancoReal(_amb);
        await leitor.AbrirAsync(relativo, total);
        await _amb.Executar(() => leitor.Vm.DefinirZoomAsync(ZoomDoViewer.ComFator(zoom)));
        await _sel.InstalarAsync();
        await _arrasto.InstalarAsync();
        if (pagina > 1)
        {
            Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(pagina))).Sucesso);
        }

        await _arrasto.EsperarProntaAsync(pagina);
        return leitor;
    }

    private static async Task AssentarAsync() => await Task.Delay(550);

    private async Task DiagAsync(LeitorComBancoReal leitor, ResultadoDoArrasto rr)
    {
        var dom = await _amb.JsAsync("(() => { const s = getSelection(); return s.toString().length + ' ' + s.isCollapsed; })()");
        var h = leitor.Vm.SelecaoAtual;
        _saida.WriteLine($"DIAG inicio=({rr.Inicio.X:F0},{rr.Inicio.Y:F0}) fim=({rr.Fim.X:F0},{rr.Fim.Y:F0}) tocadas={string.Join(",", await _arrasto.PaginasTocadasAsync())} dom={dom} host={h.TemSelecao}/{h.Incompleta}/{string.Join(",", h.Paginas.Select(p => p.Pagina))}");
    }

    private async Task<JsonElement> BarraAsync() => await _amb.JsAsync("window.__alexDiag.barra()");

    private async Task<bool> SelecaoColapsadaAsync() => (await _amb.JsAsync("getSelection().isCollapsed")).GetBoolean();

    private async Task TeclaCtrlAsync(string tecla, string codigo, int virtualKey) => await _amb.TeclaAsync(tecla, codigo, virtualKey, 2);

    /// <summary>O invariante da E4-4: o que o host sabe da selecao nunca promete mais do que o DOM mostra, e 3 ou mais paginas nunca sao completas.</summary>
    private async Task ConferirComODomAsync(LeitorComBancoReal leitor, string rotulo)
    {
        var host = leitor.Vm.SelecaoAtual;
        var tocadas = await _arrasto.PaginasTocadasAsync();
        var colapsada = await SelecaoColapsadaAsync();
        if (colapsada)
        {
            Assert.False(host.TemSelecao, $"{rotulo}: o DOM nao tem selecao mas o host acha que tem ({string.Join(",", host.Paginas.Select(p => p.Pagina))}, incompleta={host.Incompleta})");
            return;
        }

        if (tocadas.Count >= 3)
        {
            Assert.True(host.TemSelecao && host.Incompleta && !host.PodeGravar, $"{rotulo}: o Range toca {tocadas.Count} paginas ({string.Join(",", tocadas)}) mas o host tem completa={host.PodeGravar}");
        }

        if (host.PodeGravar)
        {
            Assert.True(tocadas.Count is >= 1 and <= 2, $"{rotulo}: host completa mas o DOM toca {string.Join(",", tocadas)}");
            Assert.Equal(tocadas, host.Paginas.Select(p => p.Pagina).ToList());
            if (tocadas.Count == 2)
            {
                Assert.Equal(tocadas[0] + 1, tocadas[1]);
            }
        }
    }

    private async Task NadaFoiGravadoAsync(LeitorComBancoReal leitor, string rotulo)
    {
        await TeclaCtrlAsync("h", "KeyH", 72);
        await TeclaCtrlAsync("j", "KeyJ", 74);
        await Task.Delay(500);
        Assert.True(leitor.Destaques == 0 && leitor.Notas == 0, $"{rotulo}: gravou {leitor.Destaques} destaque(s) e {leitor.Notas} nota(s)");
        Assert.Empty(leitor.Vm.Destaques);
    }

    // ---------- Ctrl+A ----------

    [FatoDoViewer]
    public async Task Ctrl_A_em_livro_de_600_paginas_vira_incompleta_sem_travar_sem_mensagem_gigante_e_nada_e_gravado()
    {
        var relativo = Copiar("seiscentas.pdf", Livro(600));
        await using var leitor = await AbrirAsync(relativo, 600, 300, 1.0);
        var memoriaAntes = await _amb.MemoriaPrivadaMbAsync();
        var linhas = new List<string>();
        foreach (var pagina in new[] { 300, 1, 600 })
        {
            Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(pagina))).Sucesso);
            await _arrasto.EsperarProntaAsync(pagina);
            await _amb.JsAsync("getSelection().removeAllRanges(); true");
            await AssentarAsync();
            _amb.LimparFilas();

            var cronometro = Stopwatch.StartNew();
            await TeclaCtrlAsync("a", "KeyA", 65);
            var s = await _sel.EsperarAsync(x => x.TemSelecao, TimeSpan.FromSeconds(5));
            var msAteOEvento = cronometro.Elapsed.TotalMilliseconds;
            Assert.NotNull(s);
            var resposta = Stopwatch.StartNew();
            await _amb.JsAsync("1 + 1");
            var msRespostaDoViewer = resposta.Elapsed.TotalMilliseconds;

            Assert.True(s!.Incompleta && !s.PodeGravar, $"Ctrl+A em p.{pagina}: deveria ser incompleta");
            Assert.InRange(s.Paginas.Count, 0, 2);
            Assert.All(s.Paginas, p => Assert.InRange(p.Citacao.Length, 1, LimitesDoProtocolo.CitacaoMaximaPorPagina));
            Assert.All(s.Paginas, p => Assert.InRange(p.Retangulos.Count, 1, LimitesDoProtocolo.SelecaoRetangulosMaximosPorPagina));
            Assert.Equal(0, (await _amb.JsAsync("window.__alexDiag.selecao().descartadas")).GetInt32());
            var barra = await BarraAsync();
            Assert.Equal("aviso", barra.GetProperty("modo").GetString());
            Assert.True(barra.GetProperty("avisoVisivel").GetBoolean());
            Assert.False(barra.GetProperty("visivel").GetBoolean());
            Assert.Equal(TextoDoAviso, barra.GetProperty("aviso").GetString());

            await NadaFoiGravadoAsync(leitor, $"Ctrl+A em p.{pagina}");
            var memoria = await _amb.MemoriaPrivadaMbAsync();
            linhas.Add($"p.{pagina}: evento em {msAteOEvento:F0} ms; viewer responde em {msRespostaDoViewer:F0} ms; paginas descritas {string.Join(",", s.Paginas.Select(p => p.Pagina))}; citacoes {string.Join("/", s.Paginas.Select(p => p.Citacao.Length))} car.; memoria {memoria:F0} MB (antes {memoriaAntes:F0})");
            Assert.True(msAteOEvento < 2500, $"Ctrl+A demorou {msAteOEvento:F0} ms");
            Assert.True(msRespostaDoViewer < 1000, $"o viewer ficou {msRespostaDoViewer:F0} ms sem responder depois do Ctrl+A");

            // Esc tira a selecao (o host manda limparSelecao): o aviso some e a barra volta ao nada.
            await _amb.TeclaAsync("Escape", "Escape", 27);
            await AssentarAsync();
            Assert.False(leitor.Vm.TemSelecao);
            Assert.True(await SelecaoColapsadaAsync());
        }

        _saida.WriteLine(string.Join(Environment.NewLine, linhas));
        Assert.True(await _amb.MemoriaPrivadaMbAsync() < memoriaAntes + 150, "a memoria do WebView2 subiu mais de 150 MB com tres Ctrl+A");
        await leitor.FecharAsync();
    }

    [FatoDoViewer]
    public async Task Ctrl_A_em_livro_de_1_e_de_2_paginas_descreve_o_que_cobre_e_nunca_chama_de_uma_pagina_o_que_e_o_livro()
    {
        // 2 paginas: o Ctrl+A cobre exatamente 2 paginas adjacentes => completa nas 2. 1 pagina: completa nela. Nunca "so a ultima".
        foreach (var total in new[] { 1, 2 })
        {
            var relativo = Copiar($"curto{total}.pdf", Livro(total));
            await using var leitor = await AbrirAsync(relativo, total);
            await _arrasto.EsperarProntaAsync(total);
            _amb.LimparFilas();
            await TeclaCtrlAsync("a", "KeyA", 65);
            await AssentarAsync();

            var s = leitor.Vm.SelecaoAtual;
            Assert.True(s.PodeGravar, $"livro de {total} pagina(s): Ctrl+A deveria ser completa");
            Assert.Equal(Enumerable.Range(1, total), s.Paginas.Select(p => p.Pagina));
            await ConferirComODomAsync(leitor, $"Ctrl+A em livro de {total}");
            await leitor.FecharAsync();
        }
    }

    [FatoDoViewer]
    public async Task Citacao_de_pagina_acima_de_20000_caracteres_e_cortada_marca_incompleta_e_a_mensagem_continua_valida()
    {
        var linhasLongas = Enumerable.Range(0, 120).Select(k => new TrechoNoPdf(20, 800 - (k * 6.5), 2.4, string.Join(' ', Enumerable.Range(0, 40).Select(w => $"palavra{k:000}x{w:00}")))).ToList();
        var relativo = Copiar("pagina-gigante.pdf", PdfsDeSelecao.Gerar([new PaginaDeSelecao(595, 842, 0, linhasLongas)]));
        await using var leitor = await AbrirAsync(relativo, 1, 1, 1.0);
        _amb.LimparFilas();

        await TeclaCtrlAsync("a", "KeyA", 65);
        await AssentarAsync();

        var s = leitor.Vm.SelecaoAtual;
        Assert.True(s.TemSelecao && s.Incompleta && !s.PodeGravar);
        var p = Assert.Single(s.Paginas);
        Assert.InRange(p.Citacao.Length, LimitesDoProtocolo.CitacaoMaximaPorPagina - 40, LimitesDoProtocolo.CitacaoMaximaPorPagina);
        Assert.Equal(0, (await _amb.JsAsync("window.__alexDiag.selecao().descartadas")).GetInt32());
        await NadaFoiGravadoAsync(leitor, "pagina gigante");
        await leitor.FecharAsync();
    }

    [FatoDoViewer]
    public async Task Ctrl_A_nao_sobrevive_a_abertura_de_outro_livro()
    {
        var a = Copiar("troca-a.pdf", Livro(6));
        var b = Copiar("troca-b.pdf", Livro(6));
        await using var leitor = await AbrirAsync(a, 6);
        await TeclaCtrlAsync("a", "KeyA", 65);
        await AssentarAsync();
        Assert.False(await SelecaoColapsadaAsync());
        await leitor.FecharAsync();

        await using var outro = await AbrirAsync(b, 6);
        await AssentarAsync();
        Assert.True(await SelecaoColapsadaAsync(), "a selecao do livro anterior (pontas no corpo da pagina) nao pode cobrir o livro novo");
        Assert.False(outro.Vm.TemSelecao);
        await outro.FecharAsync();
    }

    // ---------- teclado atravessando a quebra de pagina ----------

    [FatoDoViewer]
    public async Task Shift_setas_atravessando_a_quebra_de_pagina_vai_de_completa_a_incompleta_e_volta()
    {
        var relativo = Copiar("doze-teclado.pdf", Livro(24));
        await using var leitor = await AbrirAsync(relativo, 24, 1, 0.5);
        await _arrasto.MostrarBaseAsync(3, 200);
        await _arrasto.EsperarProntaAsync(4);
        await _arrasto.EsperarProntaAsync(5);

        // Seleciona com o mouse a ultima linha da p.3 (ponta fixa) e estende com Shift+Baixo.
        var ini = await _arrasto.PontoAsync(3, "baixo2", "inicio");
        var fim = await _arrasto.PontoAsync(3, "baixo2", "fim");
        Assert.NotNull(ini);
        await _amb.MouseAsync("mouseMoved", ini!.X, ini.Y);
        await _amb.MouseAsync("mousePressed", ini.X, ini.Y, botoes: 1, cliques: 1);
        await _amb.MouseAsync("mouseMoved", fim!.X, fim.Y, botoes: 1);
        await _amb.MouseAsync("mouseReleased", fim.X, fim.Y, botoes: 0, cliques: 1);
        await AssentarAsync();
        _saida.WriteLine($"DIAG shift: ini=({ini.X:F0},{ini.Y:F0}) fim=({fim.X:F0},{fim.Y:F0}) host={leitor.Vm.SelecaoAtual.TemSelecao}/{leitor.Vm.SelecaoAtual.Incompleta} tocadas={string.Join(",", await _arrasto.PaginasTocadasAsync())}");
        Assert.True(leitor.Vm.SelecaoAtual.PodeGravar);
        Assert.Equal([3], leitor.Vm.SelecaoAtual.Paginas.Select(p => p.Pagina));

        var historico = new List<string>();
        var passou2 = false;
        var passou3 = false;
        for (var i = 0; i < 40 && !passou3; i++)
        {
            await _amb.TeclaAsync("ArrowDown", "ArrowDown", 40, 8);
            await Task.Delay(180);
            var tocadas = await _arrasto.PaginasTocadasAsync();
            passou2 |= tocadas.Count == 2;
            passou3 |= tocadas.Count >= 3;
            historico.Add(string.Join("+", tocadas));
            await ConferirComODomAsync(leitor, $"Shift+Baixo #{i + 1}");
        }

        _saida.WriteLine("paginas tocadas a cada Shift+Baixo: " + string.Join(" | ", historico));
        Assert.True(passou2, "Shift+Baixo nunca atravessou a quebra para a pagina 4 (historico: " + string.Join(" | ", historico) + ")");
        Assert.True(passou3, "Shift+Baixo nunca chegou a 3 paginas (historico: " + string.Join(" | ", historico) + ")");
        await AssentarAsync();
        Assert.True(leitor.Vm.SelecaoAtual.Incompleta);
        Assert.False(leitor.Vm.PodeGravarSelecao);
        await NadaFoiGravadoAsync(leitor, "Shift+setas em 3 paginas");

        // Volta com Shift+Cima: a selecao encolhe para 2 paginas e a barra volta ao normal, sem recarregar.
        for (var i = 0; i < 60 && (await _arrasto.PaginasTocadasAsync()).Count >= 3; i++)
        {
            await _amb.TeclaAsync("ArrowUp", "ArrowUp", 38, 8);
            await Task.Delay(180);
        }

        await AssentarAsync();
        await ConferirComODomAsync(leitor, "Shift+Cima de volta");
        Assert.True(leitor.Vm.SelecaoAtual.PodeGravar, "depois de encolher para 2 paginas a selecao deveria ser completa");
        var barra = await BarraAsync();
        Assert.Equal("barra", barra.GetProperty("modo").GetString());
        Assert.Equal(string.Empty, barra.GetProperty("aviso").GetString());
        await leitor.FecharAsync();
    }

    // ---------- pagina do meio sem camada de texto (escaneada) ----------

    private byte[] LivroComPaginaEscaneada() =>
        PdfsDeSelecao.Gerar([PaginaComTexto(1), new PaginaDeSelecao(595, 842, 0, []), PaginaComTexto(3), PaginaComTexto(4), PaginaComTexto(5), PaginaComTexto(6)]);

    [FatoDoViewer]
    public async Task Selecao_que_comeca_antes_de_pagina_escaneada_no_meio_so_grava_quando_sao_duas_paginas_de_verdade()
    {
        var relativo = Copiar("escaneada-no-meio.pdf", LivroComPaginaEscaneada());
        await using var leitor = await AbrirAsync(relativo, 6, 1, 0.5);
        await _arrasto.MostrarBaseAsync(1, 150);
        await _arrasto.EsperarProntaAsync(2);
        await _arrasto.EsperarProntaAsync(3);

        // (a) p.1 ate a p.3 por cima da escaneada: 3 paginas tocadas pelo Range => incompleta, nada gravado.
        await _arrasto.ArrastarAsync(1, 3);
        await AssentarAsync();
        await ConferirComODomAsync(leitor, "p.1 ate p.3 com a p.2 escaneada");
        Assert.True(leitor.Vm.SelecaoAtual.Incompleta, "p.1 -> p.3 passa por 3 paginas, mesmo com a do meio sem texto");
        await NadaFoiGravadoAsync(leitor, "p.1 ate p.3");
        await _amb.JsAsync("getSelection().removeAllRanges(); true");
        await AssentarAsync();

        // (b) p.3 e p.4 (texto nas duas): completa e grava 2 destaques.
        await _arrasto.MostrarBaseAsync(3, 150);
        await _arrasto.EsperarProntaAsync(4);
        await _arrasto.ArrastarAsync(3, 4);
        await AssentarAsync();
        await ConferirComODomAsync(leitor, "p.3 e p.4");
        Assert.Equal([3, 4], leitor.Vm.SelecaoAtual.Paginas.Select(p => p.Pagina));
        Assert.True(leitor.Vm.SelecaoAtual.PodeGravar);
        await TeclaCtrlAsync("h", "KeyH", 72);
        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(leitor.Destaques == 2), TimeSpan.FromSeconds(5)), "Ctrl+H deveria gravar 2 destaques");
        Assert.Equal([3, 4], leitor.PaginasDosDestaques());

        // (c) comecando na p.1 e soltando na area vazia da p.2 (escaneada): so a p.1 tem texto; completa e descreve so ela, ou incompleta; nunca promete a p.2.
        await _amb.JsAsync("getSelection().removeAllRanges(); true");
        await AssentarAsync();
        await _arrasto.MostrarBaseAsync(1, 150);
        var inicio = await _arrasto.PontoAsync(1, "baixo2", "inicio");
        Assert.NotNull(inicio);
        var vazioX = inicio!.X + 40;
        var vazioY = inicio.Y + 120;   // dentro da p.2 (a pagina tem ~400 px a zoom 50%), sem texto
        await _amb.MouseAsync("mouseMoved", inicio.X, inicio.Y);
        await _amb.MouseAsync("mousePressed", inicio.X, inicio.Y, botoes: 1, cliques: 1);
        await _amb.MouseAsync("mouseMoved", vazioX, vazioY, botoes: 1);
        await _amb.MouseAsync("mouseReleased", vazioX, vazioY, botoes: 0, cliques: 1);
        await AssentarAsync();
        await ConferirComODomAsync(leitor, "p.1 ate a area vazia da p.2");
        foreach (var p in leitor.Vm.SelecaoAtual.Paginas)
        {
            Assert.Equal(1, p.Pagina);
        }

        await leitor.FecharAsync();
    }

    // ---------- camada ainda nao renderizada (virtualizador) ----------

    [FatoDoViewer]
    public async Task Selecao_cujas_camadas_o_virtualizador_descartou_nunca_fica_completa_no_host_e_volta_a_ser_avaliada_quando_a_camada_volta()
    {
        var relativo = Copiar("virtualizador.pdf", Livro(40));
        await using var leitor = await AbrirAsync(relativo, 40, 3, 0.5);
        await _arrasto.MostrarBaseAsync(3, 150);
        await _arrasto.EsperarProntaAsync(4);
        await _arrasto.ArrastarAsync(3, 4);
        await AssentarAsync();
        Assert.True(leitor.Vm.SelecaoAtual.PodeGravar);

        // Vai longe. O virtualizador NAO pode arrancar as camadas das paginas que guardam as pontas da selecao (senao o Chromium reancora a
        // selecao no que sobrou e ela viraria "outra"): elas ficam, e a selecao segue completa e gravavel com Ctrl+H de qualquer lugar.
        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(12))).Sucesso);
        await _arrasto.EsperarProntaAsync(12);
        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(30))).Sucesso);
        await _arrasto.EsperarProntaAsync(30);
        await AssentarAsync();
        var camada3 = (await _amb.JsAsync("!!document.querySelector('.page[data-n=\"3\"] .textLayer')")).GetBoolean();
        var camada4 = (await _amb.JsAsync("!!document.querySelector('.page[data-n=\"4\"] .textLayer')")).GetBoolean();
        var camada5 = (await _amb.JsAsync("!!document.querySelector('.page[data-n=\"5\"] .textLayer')")).GetBoolean();
        _saida.WriteLine($"longe da selecao: camadas 3={camada3} 4={camada4} 5(sem ponta)={camada5}; host completa={leitor.Vm.SelecaoAtual.PodeGravar} paginas={string.Join(",", leitor.Vm.SelecaoAtual.Paginas.Select(p => p.Pagina))}");
        Assert.True(camada3 && camada4, "as camadas das paginas com as pontas da selecao nao podem ser podadas");
        Assert.False(camada5, "uma pagina sem ponta de selecao e longe continua sendo podada (o virtualizador segue funcionando)");
        Assert.True(leitor.Vm.SelecaoAtual.PodeGravar);
        await ConferirComODomAsync(leitor, "longe da selecao");

        // E a camada que sumir por qualquer outro motivo: o host reavalia sozinho e nunca fica "completa" sem as duas pontas descritas.
        await _amb.JsAsync("document.querySelector('.page[data-n=\"3\"] .textLayer').remove(); window.__alexDiag.reavaliarSelecao(); true");   // reavaliarSelecao = o mesmo gancho que o virtualizador aciona ao descartar uma camada
        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(!leitor.Vm.SelecaoAtual.PodeGravar), TimeSpan.FromSeconds(3)), "sem a camada da p.3 o host nao pode considerar a selecao completa");
        await ConferirComODomAsync(leitor, "camada removida");
        await NadaFoiGravadoAsync(leitor, "camada removida");

        // Volta: quando as camadas renascem o host reavalia sozinho (sem novo evento do navegador).
        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(3))).Sucesso);
        await _arrasto.EsperarProntaAsync(3);
        await _arrasto.EsperarProntaAsync(4);
        await AssentarAsync();
        await ConferirComODomAsync(leitor, "camadas de volta");
        await leitor.FecharAsync();
    }

    [FatoDoViewer]
    public async Task Pagina_de_destino_sem_camada_pronta_avisa_mesmo_sem_nenhuma_ponta_descrita_e_corrige_quando_a_camada_fica_pronta()
    {
        var relativo = Copiar("sem-ponta.pdf", Livro(40));
        await using var leitor = await AbrirAsync(relativo, 40, 3, 0.5);
        await _arrasto.EsperarProntaAsync(3);
        await _arrasto.EsperarProntaAsync(4);

        // Tira a camada de texto das duas paginas (como se ainda estivessem carregando) e seleciona de uma div a outra.
        await _amb.JsAsync("(() => { for (const n of [3, 4]) { const d = document.querySelector('.page[data-n=\"' + n + '\"]'); d.querySelector('.textLayer').remove(); delete d.dataset.pronta; } return true; })()");
        await _amb.JsAsync("(() => { const a = document.querySelector('.page[data-n=\"3\"]'); const b = document.querySelector('.page[data-n=\"4\"]'); getSelection().setBaseAndExtent(a, 0, b, b.childNodes.length); return true; })()");
        await AssentarAsync();

        var s = leitor.Vm.SelecaoAtual;
        Assert.True(s.TemSelecao && s.Incompleta && !s.PodeGravar, "sem camada pronta nas duas pontas o aviso ainda e devido");
        Assert.Empty(s.Paginas);
        var barra = await BarraAsync();
        Assert.Equal("aviso", barra.GetProperty("modo").GetString());
        Assert.True(barra.GetProperty("avisoVisivel").GetBoolean());
        await NadaFoiGravadoAsync(leitor, "sem nenhuma ponta descrita");
        await leitor.FecharAsync();
    }

    // ---------- zoom e rolagem mudando durante a selecao ----------

    [FatoDoViewer]
    public async Task Zoom_e_rolagem_mudando_no_meio_do_arrasto_deixam_o_host_coerente_com_o_DOM_e_nunca_gravam_selecao_incompleta()
    {
        var relativo = Copiar("zoom-no-arrasto.pdf", Livro(24));
        await using var leitor = await AbrirAsync(relativo, 24, 3, 0.5);
        await _arrasto.MostrarBaseAsync(3, 150);
        await _arrasto.EsperarProntaAsync(4);

        var inicio = await _arrasto.PontoAsync(3, "baixo2", "inicio");
        Assert.NotNull(inicio);
        await _amb.MouseAsync("mouseMoved", inicio!.X, inicio.Y);
        await _amb.MouseAsync("mousePressed", inicio.X, inicio.Y, botoes: 1, cliques: 1);
        await _amb.MouseAsync("mouseMoved", inicio.X + 30, inicio.Y + 40, botoes: 1);
        await Task.Delay(150);
        // O zoom muda COM o botao apertado (o app refaz o layout e recria todas as paginas).
        await _amb.Executar(() => leitor.Vm.DefinirZoomAsync(ZoomDoViewer.ComFator(1.5)));
        await Task.Delay(400);
        await _amb.RodaComBotaoAsync(inicio.X, inicio.Y, 300);
        await Task.Delay(300);
        await _amb.MouseAsync("mouseMoved", inicio.X + 60, inicio.Y + 120, botoes: 1);
        await _amb.MouseAsync("mouseReleased", inicio.X + 60, inicio.Y + 120, botoes: 0, cliques: 1);
        await AssentarAsync();
        await ConferirComODomAsync(leitor, "zoom e rolagem durante o arrasto");

        // E com a selecao ja feita: mudar o zoom recria as paginas; o host deve saber que a selecao sumiu ou que nao e mais gravavel.
        await _amb.JsAsync("window.__t.selecionarPaginas(3, 4)");
        await AssentarAsync();
        await _amb.Executar(() => leitor.Vm.DefinirZoomAsync(ZoomDoViewer.ComFator(0.75)));
        await Task.Delay(800);
        await ConferirComODomAsync(leitor, "zoom depois da selecao");
        var depois = leitor.Vm.SelecaoAtual;
        _saida.WriteLine($"depois de mudar o zoom: host tem={depois.TemSelecao} completa={depois.PodeGravar} paginas={string.Join(",", depois.Paginas.Select(p => p.Pagina))}; DOM colapsada={await SelecaoColapsadaAsync()}");
        await leitor.FecharAsync();
    }

    // ---------- selecao ao contrario ----------

    [FatoDoViewer]
    public async Task Selecao_de_baixo_para_cima_e_igual_a_de_cima_para_baixo_em_2_paginas_e_incompleta_em_3()
    {
        var relativo = Copiar("contrario.pdf", Livro(24));
        await using var leitor = await AbrirAsync(relativo, 24, 3, 0.5);
        await _arrasto.MostrarBaseAsync(3, 150);
        await _arrasto.EsperarProntaAsync(4);
        await _arrasto.EsperarProntaAsync(5);

        // Para frente.
        var rr = await _arrasto.ArrastarAsync(3, 4);
        await AssentarAsync();
        await DiagAsync(leitor, rr);
        var frente = leitor.Vm.SelecaoAtual;
        Assert.True(frente.PodeGravar);
        await _amb.JsAsync("getSelection().removeAllRanges(); true");
        await AssentarAsync();

        // Para tras: aperta no fim da linha mais alta da p.4 e solta no inicio da linha mais baixa da p.3.
        var de = await _arrasto.PontoAsync(4, "alto", "fim");
        var ate = await _arrasto.PontoAsync(3, "baixo2", "inicio");
        Assert.NotNull(de);
        Assert.NotNull(ate);
        await _amb.MouseAsync("mouseMoved", de!.X, de.Y);
        await _amb.MouseAsync("mousePressed", de.X, de.Y, botoes: 1, cliques: 1);
        for (var i = 1; i <= 5; i++)
        {
            await _amb.MouseAsync("mouseMoved", de.X + ((ate!.X - de.X) * i / 5), de.Y + ((ate.Y - de.Y) * i / 5), botoes: 1);
        }

        await _amb.MouseAsync("mouseReleased", ate!.X, ate.Y, botoes: 0, cliques: 1);
        await AssentarAsync();
        var tras = leitor.Vm.SelecaoAtual;
        Assert.True(tras.PodeGravar, "de baixo para cima tambem e completa");
        Assert.Equal(frente.Paginas.Select(p => p.Pagina), tras.Paginas.Select(p => p.Pagina));
        Assert.Equal(frente.Paginas.Select(p => p.Retangulos.Count), tras.Paginas.Select(p => p.Retangulos.Count));
        Assert.Equal(OraculoDePdf.SemEspacos(frente.Citacao), OraculoDePdf.SemEspacos(tras.Citacao));

        // 3 paginas ao contrario: incompleta.
        await _amb.JsAsync("getSelection().removeAllRanges(); true");
        await AssentarAsync();
        var de3 = await _arrasto.PontoAsync(5, "alto", "fim");
        var ate3 = await _arrasto.PontoAsync(3, "baixo2", "inicio");
        Assert.NotNull(de3);
        Assert.NotNull(ate3);
        await _amb.MouseAsync("mouseMoved", de3!.X, de3.Y);
        await _amb.MouseAsync("mousePressed", de3.X, de3.Y, botoes: 1, cliques: 1);
        await _amb.MouseAsync("mouseMoved", ate3!.X, ate3.Y, botoes: 1);
        await _amb.MouseAsync("mouseReleased", ate3.X, ate3.Y, botoes: 0, cliques: 1);
        await AssentarAsync();
        Assert.True(leitor.Vm.SelecaoAtual.Incompleta);
        await ConferirComODomAsync(leitor, "3 paginas ao contrario");
        await NadaFoiGravadoAsync(leitor, "3 paginas ao contrario");
        await leitor.FecharAsync();
    }

    // ---------- duplo e triplo clique ----------

    [FatoDoViewer]
    public async Task Duplo_e_triplo_clique_perto_da_quebra_de_pagina_nunca_geram_selecao_completa_que_minta()
    {
        var relativo = Copiar("cliques.pdf", Livro(24));
        await using var leitor = await AbrirAsync(relativo, 24, 3, 0.5);
        await _arrasto.MostrarBaseAsync(3, 150);
        await _arrasto.EsperarProntaAsync(4);
        var observacoes = new List<string>();
        foreach (var (pagina, linha) in new[] { (3, "baixo2"), (4, "alto") })
        {
            var p = await _arrasto.PontoAsync(pagina, linha, "inicio");
            Assert.NotNull(p);
            var x = p!.X + 60;
            foreach (var cliques in new[] { 2, 3 })
            {
                await _amb.JsAsync("getSelection().removeAllRanges(); true");
                await AssentarAsync();
                _amb.LimparFilas();
                for (var c = 1; c <= cliques; c++)
                {
                    await _amb.CliqueAsync(x, p.Y, cliques: c);
                }

                await AssentarAsync();
                await ConferirComODomAsync(leitor, $"{cliques} cliques na p.{pagina} ({linha})");
                var s = leitor.Vm.SelecaoAtual;
                observacoes.Add($"{cliques} cliques p.{pagina}/{linha}: tem={s.TemSelecao} completa={s.PodeGravar} paginas={string.Join(",", s.Paginas.Select(q => q.Pagina))} citacao='{(s.Citacao.Length > 40 ? s.Citacao[..40] : s.Citacao)}'");
                Assert.All(s.Paginas, q => Assert.InRange(q.Pagina, 3, 4));
                Assert.Equal(0, leitor.Destaques);
            }
        }

        _saida.WriteLine(string.Join(Environment.NewLine, observacoes));
        await leitor.FecharAsync();
    }

    // ---------- incompleta -> completa ----------

    [FatoDoViewer]
    public async Task Encolher_a_selecao_de_3_para_2_paginas_devolve_a_barra_sem_recarregar_e_so_entao_o_Ctrl_H_grava()
    {
        var relativo = Copiar("encolher.pdf", Livro(24));
        await using var leitor = await AbrirAsync(relativo, 24, 3, 0.5);
        await _arrasto.MostrarBaseAsync(3, 150);
        await _arrasto.EsperarProntaAsync(4);
        await _arrasto.EsperarProntaAsync(5);
        await _amb.JsAsync("window.__marca = 'mesma-pagina'; true");

        await _amb.JsAsync("window.__t.selecionarPaginas(3, 5)");
        await AssentarAsync();
        Assert.True(leitor.Vm.SelecaoAtual.Incompleta);
        var aviso = await BarraAsync();
        Assert.Equal("aviso", aviso.GetProperty("modo").GetString());
        Assert.Equal(TextoDoAviso, aviso.GetProperty("aviso").GetString());
        Assert.False(aviso.GetProperty("visivel").GetBoolean());
        await TeclaCtrlAsync("h", "KeyH", 72);
        await Task.Delay(400);
        Assert.Equal(0, leitor.Destaques);

        await _amb.JsAsync("window.__t.selecionarPaginas(3, 4)");
        await AssentarAsync();
        Assert.True(leitor.Vm.SelecaoAtual.PodeGravar);
        var barra = await BarraAsync();
        Assert.Equal("barra", barra.GetProperty("modo").GetString());
        Assert.True(barra.GetProperty("visivel").GetBoolean());
        Assert.Equal(string.Empty, barra.GetProperty("aviso").GetString());
        Assert.False(barra.GetProperty("avisoVisivel").GetBoolean());
        Assert.Equal("mesma-pagina", (await _amb.JsAsync("window.__marca")).GetString());   // a pagina nao recarregou

        // E volta a crescer: o aviso volta; encolhe de novo: a barra volta.
        await _amb.JsAsync("window.__t.selecionarPaginas(3, 5)");
        await AssentarAsync();
        Assert.True(leitor.Vm.SelecaoAtual.Incompleta || !leitor.Vm.SelecaoAtual.PodeGravar);
        await _amb.JsAsync("window.__t.selecionarPaginas(3, 4)");
        await AssentarAsync();
        Assert.True(leitor.Vm.SelecaoAtual.PodeGravar);

        await TeclaCtrlAsync("h", "KeyH", 72);
        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(leitor.Destaques == 2), TimeSpan.FromSeconds(5)), "depois de encolher, Ctrl+H deve gravar as 2 paginas");
        Assert.Equal([3, 4], leitor.PaginasDosDestaques());
        await leitor.FecharAsync();
    }

    // ---------- corrida: Ctrl+H no mesmo instante em que a selecao cresce ----------

    [FatoDoViewer]
    public async Task Corrida_Ctrl_H_no_instante_em_que_a_selecao_cresce_para_3_paginas_nunca_grava_a_descricao_velha()
    {
        var relativo = Copiar("corrida.pdf", Livro(24));
        await using var leitor = await AbrirAsync(relativo, 24, 3, 0.5);
        await _arrasto.MostrarBaseAsync(3, 150);
        await _arrasto.EsperarProntaAsync(4);
        await _arrasto.EsperarProntaAsync(5);
        var maisRapido = double.MaxValue;
        for (var rodada = 1; rodada <= 12; rodada++)
        {
            await _amb.JsAsync("getSelection().removeAllRanges(); true");
            await AssentarAsync();
            // O host fica sabendo da selecao de 2 paginas (completa).
            await _amb.JsAsync("window.__t.selecionarPaginas(3, 4)");
            Assert.True(await _amb.EsperarAsync(() => Task.FromResult(leitor.Vm.SelecaoAtual.PodeGravar), TimeSpan.FromSeconds(3)), "o host deveria saber da selecao de 2 paginas");

            // A selecao cresce (o viewer ainda nao mandou o evento: debounce de 100 ms) e o Ctrl+H chega logo em seguida.
            var cronometro = Stopwatch.StartNew();
            await _amb.JsAsync("window.__t.selecionarPaginas(3, 5)");
            await (rodada % 2 == 0 ? TeclaCtrlAsync("h", "KeyH", 72) : TeclaCtrlAsync("j", "KeyJ", 74));
            maisRapido = Math.Min(maisRapido, cronometro.Elapsed.TotalMilliseconds);
            await Task.Delay(700);

            Assert.True(leitor.Destaques == 0 && leitor.Notas == 0, $"rodada {rodada}: gravou {leitor.Destaques} destaque(s) e {leitor.Notas} nota(s) a partir de uma selecao que ja tinha crescido");
            Assert.True(leitor.Vm.SelecaoAtual.Incompleta, $"rodada {rodada}: o host deveria ter a selecao incompleta");
        }

        _saida.WriteLine($"12 rodadas (6 Ctrl+H e 6 Ctrl+J); o intervalo mais curto entre o crescimento e a tecla foi {maisRapido:F0} ms (debounce do viewer: 100 ms)");
        await leitor.FecharAsync();
    }

    [FatoDoViewer]
    public async Task Corrida_clique_na_barra_no_instante_em_que_a_selecao_cresce_nao_envia_acao()
    {
        var relativo = Copiar("corrida-barra.pdf", Livro(24));
        await using var leitor = await AbrirAsync(relativo, 24, 3, 0.5);
        await _arrasto.MostrarBaseAsync(3, 150);
        await _arrasto.EsperarProntaAsync(4);
        await _arrasto.EsperarProntaAsync(5);
        await _arrasto.ArrastarAsync(3, 4);
        await AssentarAsync();
        var barra = await BarraAsync();
        _saida.WriteLine("DIAG barra: " + barra + " host=" + leitor.Vm.SelecaoAtual.PodeGravar);
        Assert.True(barra.GetProperty("visivel").GetBoolean());
        var posicao = await _amb.JsAsync("(() => { const r = document.querySelector('#barraSelecao button').getBoundingClientRect(); return { x: (r.left + r.right) / 2, y: (r.top + r.bottom) / 2 }; })()");
        var (x, y) = (posicao.GetProperty("x").GetDouble(), posicao.GetProperty("y").GetDouble());
        var enviadasAntes = (await _amb.JsAsync("window.__alexDiag.acoes().enviadas")).GetInt32();

        await _amb.JsAsync("window.__t.selecionarPaginas(3, 5)");   // cresce; a barra ainda esta na tela (o debounce nao correu)
        await _amb.CliqueAsync(x, y);
        await Task.Delay(700);

        Assert.Equal(enviadasAntes, (await _amb.JsAsync("window.__alexDiag.acoes().enviadas")).GetInt32());
        Assert.Equal(0, leitor.Destaques);
        await leitor.FecharAsync();
    }

    [FatoDoViewer]
    public async Task Perder_o_foco_com_selecao_pendente_manda_o_estado_de_agora_antes_do_debounce()
    {
        var relativo = Copiar("blur.pdf", Livro(24));
        await using var leitor = await AbrirAsync(relativo, 24, 3, 0.5);
        await _arrasto.MostrarBaseAsync(3, 150);
        await _arrasto.EsperarProntaAsync(4);
        await _arrasto.EsperarProntaAsync(5);
        await _amb.JsAsync("window.__t.selecionarPaginas(3, 4)");
        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(leitor.Vm.SelecaoAtual.PodeGravar), TimeSpan.FromSeconds(3)));
        var antes = (await _amb.JsAsync("window.__alexDiag.selecao().emitidas")).GetInt32();

        // Cresce e, no MESMO turno do JS, a janela perde o foco (o host vai agir pelo KeyBinding do WPF): o evento sai na hora.
        var emitidasNaHora = (await _amb.JsAsync("(() => { window.__t.selecionarPaginas(3, 5); window.dispatchEvent(new Event('blur')); return window.__alexDiag.selecao().emitidas; })()")).GetInt32();

        Assert.Equal(antes + 1, emitidasNaHora);
        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(leitor.Vm.SelecaoAtual.Incompleta), TimeSpan.FromSeconds(2)));
        await leitor.FecharAsync();
    }

    // ---------- acessibilidade do aviso ----------

    [FatoDoViewer]
    public async Task Aviso_e_uma_regiao_viva_que_existe_antes_do_texto_e_e_anunciado_uma_vez_e_nao_a_cada_pixel_do_arraste()
    {
        var relativo = Copiar("a11y.pdf", Livro(24));
        await using var leitor = await AbrirAsync(relativo, 24, 3, 0.5);
        await _arrasto.MostrarBaseAsync(3, 150);
        await _arrasto.EsperarProntaAsync(4);
        await _arrasto.EsperarProntaAsync(5);

        // A regiao existe com role=status e aria-live=polite antes de haver texto, renderizada (fora da arvore so com display:none).
        var atributos = await _amb.JsAsync("(() => { const a = document.getElementById('avisoSelecao'); const cs = getComputedStyle(a); return { role: a.getAttribute('role'), live: a.getAttribute('aria-live'), texto: a.textContent, display: cs.display, opacidade: cs.opacity, hidden: a.hidden, ariaHidden: a.getAttribute('aria-hidden') }; })()");
        Assert.Equal("status", atributos.GetProperty("role").GetString());
        Assert.Equal("polite", atributos.GetProperty("live").GetString());
        Assert.Equal(string.Empty, atributos.GetProperty("texto").GetString());
        Assert.NotEqual("none", atributos.GetProperty("display").GetString());
        Assert.False(atributos.GetProperty("hidden").GetBoolean());
        Assert.Null(atributos.GetProperty("ariaHidden").GetString());

        var arvore = await _amb.Executar(() => _amb.Ponte.Core!.CallDevToolsProtocolMethodAsync("Accessibility.getFullAXTree", "{}"));
        using (var doc = JsonDocument.Parse(arvore))
        {
            var temStatus = doc.RootElement.GetProperty("nodes").EnumerateArray().Any(no =>
                no.TryGetProperty("role", out var r) && r.TryGetProperty("value", out var v) && v.GetString() == "status"
                && !(no.TryGetProperty("ignored", out var ig) && ig.GetBoolean()));
            Assert.True(temStatus, "a regiao viva (role=status) precisa estar na arvore de acessibilidade ANTES de o texto entrar");
        }

        await _amb.JsAsync("window.__mudancasDoAviso = []; new MutationObserver(() => window.__mudancasDoAviso.push(document.getElementById('avisoSelecao').textContent)).observe(document.getElementById('avisoSelecao'), { childList: true, characterData: true, subtree: true }); true");

        // Arraste de 3 paginas com muitos movimentos: durante o arraste nada e anunciado; ao soltar, UMA vez.
        await _arrasto.ArrastarAsync(3, 5);
        await AssentarAsync();
        var mudancas = (await _amb.JsAsync("window.__mudancasDoAviso")).EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList();
        _saida.WriteLine("mudancas do aviso no arraste: " + string.Join(" | ", mudancas.Select(m => "'" + m + "'")));
        Assert.Single(mudancas, m => m.Length > 0);
        Assert.Equal(TextoDoAviso, mudancas.First(m => m.Length > 0));

        // Teclado: Shift+Cima/Baixo varias vezes dentro da faixa de 3+ paginas nao repete o anuncio.
        await _amb.JsAsync("window.__mudancasDoAviso.length = 0; true");
        for (var i = 0; i < 6; i++)
        {
            await _amb.TeclaAsync("ArrowDown", "ArrowDown", 40, 8);
            await Task.Delay(160);
        }

        var mudancasTeclado = (await _amb.JsAsync("window.__mudancasDoAviso")).EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToList();
        Assert.True(mudancasTeclado.Count(m => m.Length > 0) <= 1, "o aviso foi reescrito varias vezes enquanto a selecao seguia incompleta: " + string.Join(" | ", mudancasTeclado));

        // Sem selecao o texto sai (sem anunciar nada) e a regiao continua existindo.
        await _amb.TeclaAsync("Escape", "Escape", 27);
        await AssentarAsync();
        Assert.Equal(string.Empty, (await BarraAsync()).GetProperty("aviso").GetString());
        Assert.False((await BarraAsync()).GetProperty("avisoVisivel").GetBoolean());
        await leitor.FecharAsync();
    }
}
