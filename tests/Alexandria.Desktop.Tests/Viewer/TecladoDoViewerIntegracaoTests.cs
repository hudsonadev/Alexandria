using System.Globalization;
using System.Text;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Leitor;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E3-4 com o WebView2 REAL (categoria Viewer): teclado, zoom e teto de 125% do "ajustar" nos livros da amostra (COPIAS).
/// As teclas entram pelo CDP (Input.dispatchKeyEvent), direto no renderer: provam o viewer e o protocolo, nao o roteamento de
/// teclado do Windows para o WebView2 (isso e da verificacao com o app real, parte 2).
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class TecladoDoViewerIntegracaoTests : IClassFixture<AmbienteDoViewer>
{
    private const double TetoDoAjustar = 1.25;
    private const double LarguraComPainel = 1100 - 340;     // o painel fixo (340) tira esta fatia do viewer
    private const double LarguraSemPainel = 1100;

    private readonly AmbienteDoViewer _amb;
    private readonly ITestOutputHelper _saida;

    public TecladoDoViewerIntegracaoTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _saida = saida;
    }

    // ---------- apoio ----------

    private sealed record Geometria(double Escala, string Modo, int ClientWidth, int ClientHeight, int ScrollWidth, int ScrollHeight, double ScrollTop, int PaginaLargura, int PaginaAltura);

    private sealed record Acoes(int Host, int Viewer, int Bloqueio, int Roda)
    {
        public int Total => Host + Viewer + Bloqueio + Roda;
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

    private static string F(double v, string formato = "0.00") => v.ToString(formato, CultureInfo.InvariantCulture);

    private async Task<Geometria> GeometriaAsync()
    {
        var g = await _amb.JsAsync("window.__alexDiag.geometria()");
        return new Geometria(
            g.GetProperty("escala").GetDouble(), g.GetProperty("modo").GetString()!, g.GetProperty("clientWidth").GetInt32(), g.GetProperty("clientHeight").GetInt32(),
            g.GetProperty("scrollWidth").GetInt32(), g.GetProperty("scrollHeight").GetInt32(), g.GetProperty("scrollTop").GetDouble(),
            g.GetProperty("paginaLargura").GetInt32(), g.GetProperty("paginaAltura").GetInt32());
    }

    private async Task<(int Pagina, double Fracao)> PosicaoAsync()
    {
        var p = await _amb.JsAsync("window.__alexDiag.posicao()");
        return (p.GetProperty("pagina").GetInt32(), p.GetProperty("fracao").GetDouble());
    }

    private async Task<Acoes> AcoesAsync()
    {
        var a = await _amb.JsAsync("window.__alexDiag.acoesDoTeclado()");
        return new Acoes(a.GetProperty("host").GetInt32(), a.GetProperty("viewer").GetInt32(), a.GetProperty("bloqueio").GetInt32(), a.GetProperty("roda").GetInt32());
    }

    /// <summary>Espera a rolagem e a escala pararem (a rolagem por teclado do Chromium e animada; o layout novo leva 60 ms).</summary>
    private async Task<Geometria> RolagemEstavelAsync()
    {
        var anterior = await GeometriaAsync();
        for (var i = 0; i < 60; i++)
        {
            await Task.Delay(120);
            var atual = await GeometriaAsync();
            if (Math.Abs(atual.ScrollTop - anterior.ScrollTop) < 0.5 && Math.Abs(atual.Escala - anterior.Escala) < 1e-9 && atual.ScrollHeight == anterior.ScrollHeight && atual.ClientWidth == anterior.ClientWidth)
            {
                return atual;
            }

            anterior = atual;
        }

        throw new TimeoutException("A rolagem nao estabilizou em 7 s.");
    }

    private async Task FocarAreaDeLeituraAsync() => await _amb.JsAsync("document.getElementById('leitor').focus({ preventScroll: true })");

    private string LivroDeTeste() => _amb.Livros.Where(l => _amb.PaginasEsperadas[l] is >= 100 and <= 400).OrderBy(l => l, StringComparer.Ordinal).First();

    private async Task<int> AbrirAsync(string relativo, ZoomDoViewer? zoom = null, int pagina = 1)
    {
        _amb.LimparFilas();
        var r = await _amb.Executar(() => _amb.Controlador.AbrirAsync(new PedidoDeAbertura(relativo, pagina, 0, zoom)));
        Assert.True(r.Sucesso, "Falha ao abrir " + relativo);
        Assert.NotNull(await _amb.EsperarDiagnosticoAsync(EventoDeDiagnostico.PrimeiroTexto, TimeSpan.FromSeconds(30)));
        await FocarAreaDeLeituraAsync();
        return r.Valor.TotalPaginas;
    }

    private async Task FecharAsync() => Assert.True((await _amb.Executar(() => _amb.Controlador.FecharAsync())).Sucesso);

    /// <summary>Aperta a tecla e devolve quanto cada dono agiu (e quantos atalhos chegaram ao host).</summary>
    private async Task<(Acoes Delta, int AtalhosNoHost, string[] Atalhos)> PressionarAsync(string tecla, string codigo, int vk, int modificadores = 0, string? texto = null)
    {
        var antes = await AcoesAsync();
        var atalhosAntes = _amb.Atalhos.Count;
        await _amb.TeclaAsync(tecla, codigo, vk, modificadores, texto);
        await Task.Delay(120);   // o atalho vai ao host por postMessage: da folga para chegar antes de contar
        var depois = await AcoesAsync();
        var atalhos = _amb.Atalhos.Skip(atalhosAntes).ToArray();
        return (new Acoes(depois.Host - antes.Host, depois.Viewer - antes.Viewer, depois.Bloqueio - antes.Bloqueio, depois.Roda - antes.Roda), atalhos.Length, atalhos);
    }

    // ---------- teto de 125% e barra horizontal ----------

    [FatoDoViewer]
    public async Task Ajustar_a_largura_tem_teto_de_125_por_cento_e_nunca_cria_barra_horizontal_nos_16_livros_com_e_sem_painel()
    {
        var linhas = new List<string> { "livro | pag | 1a pag pt | sem teto % | SEM painel: escala % | clientW | scrollW | innerW | COM painel: escala % | clientW | scrollW | ajustar pagina (sem painel): escala % | alturaPag | clientH" };
        Assert.Equal(16, _amb.Livros.Count);
        double maiorEscala = 0, maiorSemTeto = 0;

        foreach (var relativo in _amb.Livros)
        {
            await _amb.RedimensionarAsync(LarguraSemPainel);
            await AbrirAsync(relativo);
            var semPainel = await RolagemEstavelAsync();
            var inner = (await _amb.JsAsync("window.innerWidth")).GetInt32();
            var larguraBase = semPainel.PaginaLargura / semPainel.Escala;                 // largura da pagina 1 em pontos
            var semTeto = (semPainel.ClientWidth - 32) / larguraBase;

            await _amb.RedimensionarAsync(LarguraComPainel);
            await Task.Delay(150);
            var comPainel = await RolagemEstavelAsync();
            Assert.True(comPainel.ClientWidth < semPainel.ClientWidth, "a janela nao encolheu para simular o painel");

            await _amb.RedimensionarAsync(LarguraSemPainel);
            await Task.Delay(150);
            await RolagemEstavelAsync();
            Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirZoomAsync(ZoomDoViewer.AjustarAPagina))).Sucesso);
            Assert.True(await _amb.EsperarAsync(async () => (await GeometriaAsync()).Modo == "pagina", TimeSpan.FromSeconds(5)));
            var pagina = await RolagemEstavelAsync();

            foreach (var (rotulo, g) in new[] { ("sem painel", semPainel), ("com painel", comPainel), ("pagina inteira", pagina) })
            {
                Assert.True(g.Escala <= TetoDoAjustar + 1e-6, $"{relativo} ({rotulo}): escala {g.Escala} acima de 125%");
                Assert.True(g.ScrollWidth <= g.ClientWidth, $"{relativo} ({rotulo}): scrollWidth {g.ScrollWidth} > clientWidth {g.ClientWidth} (barra horizontal)");
            }

            Assert.True(pagina.PaginaAltura <= pagina.ClientHeight - 32 + 1, $"{relativo}: ajustar a pagina passou da altura ({pagina.PaginaAltura} > {pagina.ClientHeight - 32})");
            Assert.True(pagina.Escala <= semPainel.Escala + 1e-6, $"{relativo}: a pagina inteira nao pode ser maior que a largura");
            maiorEscala = Math.Max(maiorEscala, Math.Max(semPainel.Escala, comPainel.Escala));
            maiorSemTeto = Math.Max(maiorSemTeto, semTeto);
            linhas.Add($"{Path.GetFileName(relativo)} | {_amb.PaginasEsperadas[relativo]} | {F(larguraBase, "0")} | {F(semTeto * 100, "0")} | {F(semPainel.Escala * 100, "0.0")} | {semPainel.ClientWidth} | {semPainel.ScrollWidth} | {inner} | {F(comPainel.Escala * 100, "0.0")} | {comPainel.ClientWidth} | {comPainel.ScrollWidth} | {F(pagina.Escala * 100, "0.0")} | {pagina.PaginaAltura} | {pagina.ClientHeight}");
            await FecharAsync();
        }

        await _amb.RedimensionarAsync(LarguraSemPainel);
        linhas.Add($"maior escala efetiva com teto: {F(maiorEscala * 100, "0.0")}%; maior escala que o ajuste daria sem o teto: {F(maiorSemTeto * 100, "0")}%");
        Registrar("teclado-teto-125.txt", string.Join(Environment.NewLine, linhas));
        _amb.VerificarOriginaisIntactos();
    }

    // ---------- navegacao: teclas nativas ----------

    [FatoDoViewer]
    public async Task PageDown_PageUp_setas_Home_End_e_espaco_rolam_a_area_de_leitura_sem_acionar_o_app_nem_o_viewer()
    {
        await _amb.RedimensionarAsync(LarguraSemPainel);
        var relativo = LivroDeTeste();
        var total = await AbrirAsync(relativo);
        var g0 = await RolagemEstavelAsync();
        var linhas = new List<string> { $"livro {Path.GetFileName(relativo)} | {total} paginas | clientHeight {g0.ClientHeight} | escala {F(g0.Escala * 100, "0.0")}%", "tecla | scrollTop | pagina" };

        async Task<Geometria> Tecla(string nome, string tecla, string codigo, int vk, int mods = 0, string? texto = null)
        {
            var (delta, atalhos, _) = await PressionarAsync(tecla, codigo, vk, mods, texto);
            Assert.True(delta.Total == 0 && atalhos == 0, $"{nome}: tecla nativa nao pode ter dono do app (host {delta.Host}, viewer {delta.Viewer}, bloqueio {delta.Bloqueio}, atalhos {atalhos})");
            var g = await RolagemEstavelAsync();
            var pagina = (await PosicaoAsync()).Pagina;
            linhas.Add($"{nome} | {F(g.ScrollTop, "0")} | {pagina}");
            return g;
        }

        var g1 = await Tecla("PageDown", "PageDown", "PageDown", 34);
        Assert.InRange(g1.ScrollTop - g0.ScrollTop, g0.ClientHeight * 0.5, g0.ClientHeight);
        var g2 = await Tecla("PageDown", "PageDown", "PageDown", 34);
        Assert.InRange(g2.ScrollTop - g1.ScrollTop, g0.ClientHeight * 0.5, g0.ClientHeight);
        var g3 = await Tecla("PageUp", "PageUp", "PageUp", 33);
        Assert.InRange(g2.ScrollTop - g3.ScrollTop, g0.ClientHeight * 0.5, g0.ClientHeight);

        var g4 = await Tecla("ArrowDown", "ArrowDown", "ArrowDown", 40);
        Assert.InRange(g4.ScrollTop - g3.ScrollTop, 10, 120);
        var g5 = await Tecla("ArrowUp", "ArrowUp", "ArrowUp", 38);
        Assert.InRange(g4.ScrollTop - g5.ScrollTop, 10, 120);

        var g6 = await Tecla("Espaco", " ", "Space", 32, texto: " ");
        Assert.InRange(g6.ScrollTop - g5.ScrollTop, g0.ClientHeight * 0.5, g0.ClientHeight);
        var g7 = await Tecla("Shift+Espaco", " ", "Space", 32, mods: 8, texto: " ");
        Assert.InRange(g6.ScrollTop - g7.ScrollTop, g0.ClientHeight * 0.5, g0.ClientHeight);

        // Em "ajustar" as setas laterais nao fazem nada (nao ha rolagem horizontal e nao viram pagina).
        var gl = await Tecla("ArrowRight (ajustar)", "ArrowRight", "ArrowRight", 39);
        Assert.Equal(g7.ScrollTop, gl.ScrollTop);
        var gr = await Tecla("ArrowLeft (ajustar)", "ArrowLeft", "ArrowLeft", 37);
        Assert.Equal(g7.ScrollTop, gr.ScrollTop);

        var fim = await Tecla("End", "End", "End", 35);
        var p = await PosicaoAsync();
        Assert.True(fim.ScrollTop >= fim.ScrollHeight - fim.ClientHeight - 1, "End nao chegou ao fim da rolagem");
        Assert.True(p.Pagina >= total - 1, $"End deveria estar na ultima pagina ou na penultima (esta na {p.Pagina} de {total})");
        var inicio = await Tecla("Home", "Home", "Home", 36);
        var p1 = await PosicaoAsync();
        Assert.Equal(0, inicio.ScrollTop);
        Assert.Equal(1, p1.Pagina);

        Assert.Empty(_amb.Atalhos);
        Registrar("teclado-nativas.txt", string.Join(Environment.NewLine, linhas));
        await FecharAsync();
    }

    // ---------- navegacao: pagina a pagina ----------

    [FatoDoViewer]
    public async Task Ctrl_Alt_setas_andam_uma_pagina_e_as_setas_laterais_so_viram_pagina_no_ajuste_de_pagina_inteira()
    {
        await _amb.RedimensionarAsync(LarguraSemPainel);
        var relativo = LivroDeTeste();
        await AbrirAsync(relativo);
        await RolagemEstavelAsync();

        async Task<(int Pagina, double Fracao)> Passo(string tecla, string codigo, int vk, int mods, int paginaEsperada)
        {
            var (delta, atalhos, _) = await PressionarAsync(tecla, codigo, vk, mods);
            Assert.Equal(1, delta.Viewer);
            Assert.Equal(0, delta.Host + delta.Bloqueio + delta.Roda + atalhos);
            await RolagemEstavelAsync();
            var p = await PosicaoAsync();
            Assert.Equal(paginaEsperada, p.Pagina);
            return p;
        }

        const int CtrlAlt = 3;
        var p2 = await Passo("ArrowRight", "ArrowRight", 39, CtrlAlt, 2);
        Assert.InRange(p2.Fracao, 0, 0.02);
        await Passo("ArrowDown", "ArrowDown", 40, CtrlAlt, 3);
        await Passo("ArrowLeft", "ArrowLeft", 37, CtrlAlt, 2);
        await Passo("ArrowUp", "ArrowUp", 38, CtrlAlt, 1);
        await Passo("ArrowUp", "ArrowUp", 38, CtrlAlt, 1);   // na primeira pagina nao passa do inicio

        // No meio de uma pagina, "voltar" leva ao topo da pagina atual antes de ir para a anterior.
        await Passo("ArrowRight", "ArrowRight", 39, CtrlAlt, 2);
        await _amb.TeclaAsync("ArrowDown", "ArrowDown", 40);
        await RolagemEstavelAsync();
        var meio = await PosicaoAsync();
        Assert.True(meio.Fracao > 0.02, "a seta para baixo deveria ter rolado dentro da pagina");
        var topo = await Passo("ArrowLeft", "ArrowLeft", 37, CtrlAlt, meio.Pagina);
        Assert.InRange(topo.Fracao, 0, 0.02);

        // Em "ajustar a pagina" as setas laterais SEM modificador viram pagina (e so ali).
        Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirZoomAsync(ZoomDoViewer.AjustarAPagina))).Sucesso);
        Assert.True(await _amb.EsperarAsync(async () => (await GeometriaAsync()).Modo == "pagina", TimeSpan.FromSeconds(5)));
        await RolagemEstavelAsync();
        await FocarAreaDeLeituraAsync();
        var base1 = (await PosicaoAsync()).Pagina;
        await Passo("ArrowRight", "ArrowRight", 39, 0, base1 + 1);
        await Passo("ArrowRight", "ArrowRight", 39, 0, base1 + 2);
        await Passo("ArrowLeft", "ArrowLeft", 37, 0, base1 + 1);

        // Alt+Seta esquerda continua sendo do app (voltar), nao do viewer.
        var (d, n, a) = await PressionarAsync("ArrowLeft", "ArrowLeft", 37, 1);
        Assert.Equal((1, 0), (d.Host, d.Viewer));
        Assert.Equal(["Alt+ArrowLeft"], a);
        Assert.Equal(1, n);
        await FecharAsync();
    }

    // ---------- atalhos do app ----------

    [FatoDoViewer]
    public async Task Cada_atalho_do_app_chega_ao_host_uma_vez_e_so_ao_host()
    {
        await AbrirAsync(LivroDeTeste());
        var linhas = new List<string> { "tecla | combinacao no host | host | viewer | bloqueio | roda" };
        (string Nome, string Tecla, string Codigo, int Vk, int Mods, string Esperado)[] casos =
        [
            ("Ctrl+G", "g", "KeyG", 71, 2, "Ctrl+G"),
            ("Ctrl+0", "0", "Digit0", 48, 2, "Ctrl+0"),
            ("Ctrl+=", "=", "Equal", 187, 2, "Ctrl++"),
            ("Ctrl+Shift+= (+)", "+", "Equal", 187, 2 | 8, "Ctrl++"),
            ("Ctrl+Numpad+", "+", "NumpadAdd", 107, 2, "Ctrl++"),
            ("Ctrl+-", "-", "Minus", 189, 2, "Ctrl+-"),
            ("Ctrl+Numpad-", "-", "NumpadSubtract", 109, 2, "Ctrl+-"),
            ("Ctrl+F", "f", "KeyF", 70, 2, "Ctrl+F"),
            ("Ctrl+D", "d", "KeyD", 68, 2, "Ctrl+D"),
            ("Ctrl+H", "h", "KeyH", 72, 2, "Ctrl+H"),
            ("Ctrl+J", "j", "KeyJ", 74, 2, "Ctrl+J"),
            ("Ctrl+O", "o", "KeyO", 79, 2, "Ctrl+O"), // E3-5: com o foco no viewer a tecla so chega ao app por aqui
            ("Esc", "Escape", "Escape", 27, 0, "Escape"),
            ("Alt+Left", "ArrowLeft", "ArrowLeft", 37, 1, "Alt+ArrowLeft"),
            ("F6", "F6", "F6", 117, 0, "F6"),
            ("F9", "F9", "F9", 120, 0, "F9"),
        ];

        foreach (var c in casos)
        {
            var (delta, n, atalhos) = await PressionarAsync(c.Tecla, c.Codigo, c.Vk, c.Mods);
            Assert.Equal([c.Esperado], atalhos);
            Assert.Equal(1, n);
            Assert.Equal(new Acoes(1, 0, 0, 0), delta);
            linhas.Add($"{c.Nome} | {atalhos[0]} | {delta.Host} | {delta.Viewer} | {delta.Bloqueio} | {delta.Roda}");
        }

        Registrar("teclado-atalhos.txt", string.Join(Environment.NewLine, linhas));
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Teclas_do_navegador_ficam_bloqueadas_nada_recarrega_navega_ou_vai_ao_host()
    {
        var total = await AbrirAsync(LivroDeTeste());
        await _amb.JsAsync("window.__marca = 'viva'; window.__ks = []; document.addEventListener('keydown', (e) => window.__ks.push([e.key, e.defaultPrevented])); 0");
        var antes = await GeometriaAsync();
        var navegacoes = (await _amb.JsAsync("performance.getEntriesByType('navigation').length")).GetInt32();
        var linhas = new List<string> { "tecla | defaultPrevented | host | atalhos no host" };
        (string Nome, string Tecla, string Codigo, int Vk, int Mods)[] casos =
        [
            ("F5", "F5", "F5", 116, 0),
            ("Ctrl+F5", "F5", "F5", 116, 2),
            ("Ctrl+R", "r", "KeyR", 82, 2),
            ("Ctrl+Shift+R", "R", "KeyR", 82, 2 | 8),
            ("Ctrl+P", "p", "KeyP", 80, 2),
            ("Ctrl+U", "u", "KeyU", 85, 2),
            ("Ctrl+S", "s", "KeyS", 83, 2),
            ("Ctrl+N", "n", "KeyN", 78, 2),
            ("Ctrl+W", "w", "KeyW", 87, 2),
            ("Ctrl+L", "l", "KeyL", 76, 2),
            ("F12", "F12", "F12", 123, 0),
            ("F7", "F7", "F7", 118, 0),
            ("F3", "F3", "F3", 114, 0),
            ("Ctrl+Shift+I", "I", "KeyI", 73, 2 | 8),
            ("Ctrl+Shift+J", "J", "KeyJ", 74, 2 | 8),
        ];

        foreach (var c in casos)
        {
            var (delta, n, _) = await PressionarAsync(c.Tecla, c.Codigo, c.Vk, c.Mods);
            Assert.Equal(new Acoes(0, 0, 1, 0), delta);
            Assert.Equal(0, n);
            var ultima = (await _amb.JsAsync("JSON.stringify(window.__ks[window.__ks.length - 1])")).GetString()!;
            Assert.EndsWith(",true]", ultima);
            linhas.Add($"{c.Nome} | true | {delta.Host} | {n}");
        }

        Assert.Equal("viva", (await _amb.JsAsync("window.__marca")).GetString());
        Assert.Equal(navegacoes, (await _amb.JsAsync("performance.getEntriesByType('navigation').length")).GetInt32());
        var depois = await GeometriaAsync();
        Assert.Equal(antes.ScrollTop, depois.ScrollTop);
        Assert.Equal(total, (await _amb.JsAsync("document.querySelectorAll('.page').length")).GetInt32());
        Assert.Empty(_amb.Atalhos);

        // As configuracoes do host que desligam o resto (aceleradores, zoom do navegador) estao ativas no WebView2 em uso.
        var (aceleradores, zoomDoNavegador, devTools, menus) = await _amb.NaUi(() =>
        {
            var s = _amb.Ponte.Core!.Settings;
            return (s.AreBrowserAcceleratorKeysEnabled, s.IsZoomControlEnabled, s.AreDevToolsEnabled, s.AreDefaultContextMenusEnabled);
        });
        Assert.False(aceleradores);
        Assert.False(zoomDoNavegador);
        Assert.False(devTools);
        Assert.False(menus);
        Registrar("teclado-bloqueadas.txt", string.Join(Environment.NewLine, linhas));
        await FecharAsync();
    }

    // ---------- zoom de ponta a ponta (viewer real + LeitorViewModel real) ----------

    private sealed class AbrirDaAmostra(Livro livro, SalvarEmMemoria gravadas) : IAbrirLivroParaLeitura
    {
        public Task<Resultado<SessaoDeLeitura>> ExecutarAsync(LivroId id, CancellationToken ct) =>
            Task.FromResult(Resultado<SessaoDeLeitura>.Ok(new SessaoDeLeitura(livro, gravadas.Gravada(id), MarcasDoLivro.Vazias)));
    }

    private sealed class JanelaDeTeste(AmbienteDoViewer ambiente) : IJanelaDoLeitor
    {
        public Task<Resultado<IViewerDoLeitor>> ObterViewerAsync(CancellationToken ct) =>
            Task.FromResult(Resultado<IViewerDoLeitor>.Ok(ambiente.Controlador));
    }

    private async Task<(LeitorViewModel Vm, int Total)> LerComOLeitorAsync(string relativo)
    {
        var instante = new DateTimeOffset(2026, 11, 3, 10, 0, 0, TimeSpan.Zero);
        var id = LivroId.Novo(instante);
        var total = _amb.PaginasEsperadas[relativo];
        var livro = new Livro(id, "Livro de teste", null, null, null, null, FonteDosMetadados.NomeDoArquivo, relativo, Path.GetFileName(relativo), 1000, new HashSha256(new string('a', 64)), total, SituacaoTexto.Ok, 1, instante, null);
        var registro = new Registro();
        var salvar = new SalvarEmMemoria(registro);
        var marcadores = new MarcadoresEmMemoria(registro);
        var vm = new LeitorViewModel(new AbrirDaAmostra(livro, salvar), salvar, marcadores, marcadores, new JanelaDeTeste(_amb), new ShellFalso(registro), TimeProvider.System, NullLoggerFactory.Instance);
        _amb.LimparFilas();
        await _amb.Executar(() => vm.AbrirAsync(id));
        Assert.Equal(EstadoDoLeitor.Lendo, await _amb.NaUi(() => vm.Estado));
        Assert.NotNull(await _amb.EsperarDiagnosticoAsync(EventoDeDiagnostico.PrimeiroTexto, TimeSpan.FromSeconds(30)));
        await FocarAreaDeLeituraAsync();
        return (vm, total);
    }

    private async Task<double> ZoomDoViewerAsync() => (await _amb.JsAsync("window.__alexDiag.posicao().zoom.valor")).GetDouble();

    private async Task EsperarZoomAsync(double esperado, string motivo)
    {
        var ok = await _amb.EsperarAsync(async () => Math.Abs(await ZoomDoViewerAsync() - esperado) < 0.0006, TimeSpan.FromSeconds(8));
        Assert.True(ok, motivo + $" (esperado {esperado}, viewer {await ZoomDoViewerAsync()})");
    }

    [FatoDoViewer]
    public async Task Ctrl_mais_menos_zero_e_roda_mudam_o_zoom_pelos_passos_chegam_como_posicaoMudou_e_respeitam_50_e_400()
    {
        await _amb.RedimensionarAsync(LarguraSemPainel);
        var (vm, _) = await LerComOLeitorAsync(LivroDeTeste());
        var ajustar = await RolagemEstavelAsync();
        Assert.Equal("ajustar", ajustar.Modo);
        Assert.True(ajustar.Escala <= TetoDoAjustar + 1e-6);
        var linhas = new List<string> { $"inicio: ajustar a largura = {F(ajustar.Escala * 100, "0.0")}%" };

        async Task Passo(string nome, string tecla, string codigo, int vk, int mods, double esperado)
        {
            var antes = await AcoesAsync();
            var posicoesAntes = _amb.Posicoes.Count;
            await _amb.TeclaAsync(tecla, codigo, vk, mods);
            await EsperarZoomAsync(esperado, nome);
            // chega ao host como posicaoMudou e o ViewModel registra
            var chegou = await _amb.EsperarAsync(() => Task.FromResult(_amb.Posicoes.Skip(posicoesAntes).Any(p => p.Zoom.Modo == ModoDeZoomDoViewer.Fator && Math.Abs((p.Zoom.Valor ?? 0) - esperado) < 0.0006)), TimeSpan.FromSeconds(5));
            Assert.True(chegou, nome + ": sem posicaoMudou");
            var registrou = await _amb.EsperarAsync(async () => Math.Abs((await _amb.NaUi(() => vm.ZoomAtual.Valor) ?? 0) - esperado) < 0.0006, TimeSpan.FromSeconds(5));
            Assert.True(registrou, nome + ": ViewModel nao registrou");
            var depois = await AcoesAsync();
            Assert.Equal(1, depois.Host - antes.Host);
            Assert.Equal(0, depois.Viewer - antes.Viewer);
            linhas.Add($"{nome} -> {F(esperado * 100, "0")}%");
        }

        // De "ajustar" (escala efetiva) sobe para o primeiro passo acima dela.
        var esperado = PassosDeZoom.Proximo(ajustar.Escala)!.Value;
        await Passo("Ctrl+= (a partir do ajustar)", "=", "Equal", 187, 2, esperado);
        while (PassosDeZoom.Proximo(esperado) is { } prox)
        {
            esperado = prox;
            await Passo($"Ctrl++ ate {F(prox * 100, "0")}", "+", "Equal", 187, 2 | 8, esperado);
        }

        Assert.Equal(4.0, esperado);
        // No maximo, mais um Ctrl++ chega ao host e nao muda nada.
        var posicoes = _amb.Posicoes.Count;
        await _amb.TeclaAsync("=", "Equal", 187, 2);
        await Task.Delay(700);
        Assert.Equal(4.0, await ZoomDoViewerAsync());
        Assert.Equal(4.0, await _amb.NaUi(() => vm.ZoomAtual.Valor));
        Assert.DoesNotContain(_amb.Posicoes.Skip(posicoes), p => p.Zoom.Valor > 4.0);

        // Descida ate o minimo pelo teclado.
        while (PassosDeZoom.Anterior(esperado) is { } ant)
        {
            esperado = ant;
            await Passo($"Ctrl+- ate {F(ant * 100, "0")}", "-", "Minus", 189, 2, esperado);
        }

        Assert.Equal(0.5, esperado);
        await _amb.TeclaAsync("-", "Minus", 189, 2);
        await Task.Delay(700);
        Assert.Equal(0.5, await ZoomDoViewerAsync());

        // Ctrl+roda: um clique da roda = um passo, o mesmo do teclado (sem tratar duas vezes).
        var antesDaRoda = await AcoesAsync();
        var atalhosAntes = _amb.Atalhos.Count;
        await _amb.RodaAsync(-100, 2);                         // para cima: aproxima
        await EsperarZoomAsync(0.67, "Ctrl+roda para cima");
        var depoisDaRoda = await AcoesAsync();
        Assert.Equal(1, depoisDaRoda.Roda - antesDaRoda.Roda);
        Assert.Equal(0, depoisDaRoda.Host - antesDaRoda.Host);
        Assert.Equal(["Ctrl++"], _amb.Atalhos.Skip(atalhosAntes).ToArray());
        await Task.Delay(120);
        await _amb.RodaAsync(100, 2);                          // para baixo: afasta
        await EsperarZoomAsync(0.5, "Ctrl+roda para baixo");
        linhas.Add("Ctrl+roda -100 -> 67%; Ctrl+roda +100 -> 50% (mesmo passo do teclado)");

        // A roda SEM Ctrl rola a pagina e nao e zoom.
        var antesSemCtrl = await AcoesAsync();
        var topoAntes = (await GeometriaAsync()).ScrollTop;
        await _amb.RodaAsync(300, 0);
        await RolagemEstavelAsync();
        Assert.True((await GeometriaAsync()).ScrollTop > topoAntes);
        Assert.Equal(antesSemCtrl, await AcoesAsync());

        // O zoom do WebView2 nao agiu: a escala de pagina do navegador continua 1 (so o viewer faz o zoom).
        Assert.Equal(1.0, (await _amb.JsAsync("window.visualViewport.scale")).GetDouble(), 3);

        // Ctrl+0 volta ao ajustar a largura (com o teto de 125%).
        var posicoesAntes0 = _amb.Posicoes.Count;
        await _amb.TeclaAsync("0", "Digit0", 48, 2);
        Assert.True(await _amb.EsperarAsync(async () => (await GeometriaAsync()).Modo == "ajustar", TimeSpan.FromSeconds(8)), "Ctrl+0 nao voltou ao ajustar");
        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(_amb.Posicoes.Skip(posicoesAntes0).Any(p => p.Zoom.Modo == ModoDeZoomDoViewer.Ajustar)), TimeSpan.FromSeconds(5)), "Ctrl+0: sem posicaoMudou em modo ajustar");
        var final = await RolagemEstavelAsync();
        Assert.True(final.Escala <= TetoDoAjustar + 1e-6);
        Assert.True(final.ScrollWidth <= final.ClientWidth);
        Assert.True(await _amb.EsperarAsync(async () => await _amb.NaUi(() => vm.ZoomAtual.Modo) == ModoDeZoomDoViewer.Ajustar, TimeSpan.FromSeconds(5)));
        linhas.Add($"Ctrl+0 -> ajustar a largura = {F(final.Escala * 100, "0.0")}%");

        Registrar("teclado-zoom.txt", string.Join(Environment.NewLine, linhas));
        await _amb.Executar(() => vm.DisposeAsync().AsTask());
    }

    // ---------- Ctrl+G ----------

    [FatoDoViewer]
    public async Task Ctrl_G_chega_ao_ViewModel_uma_vez_e_a_pagina_digitada_leva_o_viewer_ou_devolve_erro_sem_mexer_nele()
    {
        var (vm, total) = await LerComOLeitorAsync(LivroDeTeste());
        var pedidos = 0;
        await _amb.NaUi(() => { vm.IrParaPaginaSolicitada += (_, _) => Interlocked.Increment(ref pedidos); return 0; });
        var inicio = await PosicaoAsync();

        var (delta, n, atalhos) = await PressionarAsync("g", "KeyG", 71, 2);
        Assert.Equal(["Ctrl+G"], atalhos);
        Assert.Equal(1, n);
        Assert.Equal(new Acoes(1, 0, 0, 0), delta);
        Assert.True(await _amb.EsperarAsync(() => Task.FromResult(Volatile.Read(ref pedidos) == 1), TimeSpan.FromSeconds(3)));
        await Task.Delay(200);
        Assert.Equal(1, Volatile.Read(ref pedidos));
        Assert.Equal(inicio.Pagina, (await PosicaoAsync()).Pagina);

        var alvo = Math.Min(40, total);
        var ok = await _amb.Executar(() => vm.IrParaPaginaDigitadaAsync(alvo.ToString(CultureInfo.InvariantCulture)));
        Assert.True(ok.Sucesso);
        Assert.True(await _amb.EsperarAsync(async () => (await PosicaoAsync()).Pagina == alvo, TimeSpan.FromSeconds(8)), "o viewer nao foi para a pagina " + alvo);
        Assert.True(await _amb.EsperarAsync(async () => await _amb.NaUi(() => vm.PaginaAtual) == alvo, TimeSpan.FromSeconds(5)));

        foreach (var texto in new[] { "0", (total + 1).ToString(CultureInfo.InvariantCulture), "abc", "", "NaN", "-3", "1.5" })
        {
            var r = await _amb.Executar(() => vm.IrParaPaginaDigitadaAsync(texto));
            Assert.True(r.Falhou, "devia recusar '" + texto + "'");
        }

        await Task.Delay(300);
        Assert.Equal(alvo, (await PosicaoAsync()).Pagina);
        await _amb.Executar(() => vm.DisposeAsync().AsTask());
    }
}
