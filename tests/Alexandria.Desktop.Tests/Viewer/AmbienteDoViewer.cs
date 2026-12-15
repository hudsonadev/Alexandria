using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Alexandria.Application.Extracao;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Infrastructure.Extracao;
using Microsoft.Web.WebView2.Wpf;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>Resultado de um ciclo abrir, esperar o primeiro texto e fechar de um livro (uma linha da tabela do relatorio).</summary>
internal sealed record MedidaDeLivro(
    string Nome, double TamanhoMb, int PaginasEsperadas, int PaginasNoViewer, double MsHostAtePrimeiroTexto, double MsViewerAtePrimeiroTexto,
    double VarianciaPrimeiraPagina, int CanvasesComLivroAberto, double? HeapJsMb, double MemoriaPrivadaMb, bool? TarefaDestruida, int? CanvasesAposFechar);

/// <summary>
/// Ambiente real dos testes de integracao do viewer: raiz de dados temporaria (ALEXANDRIA_RAIZ_DE_DADOS), copias dos
/// livros, uma janela de teste minima com o WebView2 do produto numa thread STA propria, o controlador e utilitarios
/// (JS via CDP, memoria dos processos do WebView2). Nunca usa a janela principal do app nem o %LocalAppData% real.
/// </summary>
public sealed class AmbienteDoViewer : IAsyncLifetime
{
    private const string VariavelDaRaiz = "ALEXANDRIA_RAIZ_DE_DADOS";
    private const string VariavelDeArgumentos = "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS";

    private readonly ConcurrentQueue<(Diagnostico Diag, long Ticks)> _diagnosticos = new();
    private readonly ConcurrentQueue<PosicaoMudou> _posicoes = new();
    private readonly ConcurrentQueue<string> _atalhos = new();
    private readonly ConcurrentQueue<SelecaoDoLeitor> _selecoes = new();
    private readonly ConcurrentQueue<(SelecaoDoLeitor Selecao, long Ticks)> _selecoesComTempo = new();
    private readonly List<string> _livrosOrdenados = [];
    private string? _raizAnterior;
    private string? _argumentosAnteriores;
    private Thread? _thread;
    private Window? _janela;
    private ServidorDeLivrosVirtuais? _servidor;
    private int[] _pidsDoWebView = [];

    internal Dispatcher Ui { get; private set; } = null!;

    internal string Raiz { get; private set; } = string.Empty;

    internal string PastaDasCopias { get; private set; } = string.Empty;

    internal string PastaDosOriginais { get; private set; } = string.Empty;

    internal IReadOnlyDictionary<string, string> HashDosOriginais { get; private set; } = new Dictionary<string, string>();

    internal IReadOnlyDictionary<string, int> PaginasEsperadas { get; private set; } = new Dictionary<string, int>();

    internal IReadOnlyList<string> Livros => _livrosOrdenados;

    internal PonteWebView2 Ponte { get; private set; } = null!;

    internal ControladorDoViewer Controlador { get; private set; } = null!;

    internal ArmazenamentoFalsoDoLeitor Armazenamento { get; } = new();

    internal LogCapturado<PonteWebView2> LogDaPonte { get; } = new();

    internal LogCapturado<ControladorDoViewer> LogDoControlador { get; } = new();

    internal ServidorDeLivrosVirtuais Servidor => _servidor!;

    internal IReadOnlyCollection<(Diagnostico Diag, long Ticks)> Diagnosticos => _diagnosticos;

    internal IReadOnlyCollection<PosicaoMudou> Posicoes => _posicoes;

    internal IReadOnlyCollection<string> Atalhos => _atalhos;

    /// <summary>Selecoes que o controlador entregou (E4-1), em ordem.</summary>
    internal IReadOnlyCollection<SelecaoDoLeitor> Selecoes => _selecoes;

    /// <summary>As mesmas selecoes com o instante (Stopwatch.GetTimestamp) em que o host as recebeu (E4-4: tempos).</summary>
    internal IReadOnlyCollection<(SelecaoDoLeitor Selecao, long Ticks)> SelecoesComTempo => _selecoesComTempo;

    public async Task InitializeAsync()
    {
        Raiz = Path.Combine(Path.GetTempPath(), "alexandria-tests", "viewer-" + Guid.NewGuid().ToString("N"));
        PastaDasCopias = Path.Combine(Raiz, "copias");
        Directory.CreateDirectory(PastaDasCopias);
        _raizAnterior = Environment.GetEnvironmentVariable(VariavelDaRaiz);
        Environment.SetEnvironmentVariable(VariavelDaRaiz, Raiz);
        _argumentosAnteriores = Environment.GetEnvironmentVariable(VariavelDeArgumentos);
        // Em teste a janela pode ficar atras de outras: sem isto o Chromium pausa a renderizacao de janela "ocluida".
        Environment.SetEnvironmentVariable(VariavelDeArgumentos, JanelasDeTeste.ArgumentosDoWebView2DeTeste);   // so os testes: janela fora da tela nao pode pausar a renderizacao

        PrepararLivros();
        await CalcularPaginasEsperadasAsync();
        await IniciarJanelaAsync();
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (Controlador is not null)
            {
                await Ui.InvokeAsync(async () => await Controlador.DisposeAsync()).Task.Unwrap();
            }

            if (Ui is not null)
            {
                await Ui.InvokeAsync(() => _janela?.Close());
                Ui.BeginInvokeShutdown(DispatcherPriority.Normal);
            }

            _thread?.Join(TimeSpan.FromSeconds(10));
            await AguardarFimDosProcessosAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable(VariavelDaRaiz, _raizAnterior);
            Environment.SetEnvironmentVariable(VariavelDeArgumentos, _argumentosAnteriores);
            TentarApagar(Raiz);
        }
    }

    // ---------- livros ----------

    private void PrepararLivros()
    {
        PastaDosOriginais = LocalizarLivros();
        var manifesto = JsonDocument.Parse(File.ReadAllText(Path.Combine(RaizDoRepositorio(), "tests", "fixtures", "amostra-manifesto.json")));
        var esperado = manifesto.RootElement.GetProperty("arquivos").EnumerateArray()
            .ToDictionary(a => a.GetProperty("nome").GetString()!, a => a.GetProperty("sha256").GetString()!, StringComparer.OrdinalIgnoreCase);
        HashDosOriginais = esperado;
        VerificarOriginaisIntactos();

        foreach (var nome in esperado.Keys.Order(StringComparer.OrdinalIgnoreCase))
        {
            File.Copy(Path.Combine(PastaDosOriginais, nome), Path.Combine(PastaDasCopias, nome));
            var relativo = "livros/" + nome;
            Armazenamento.Adicionar(relativo, Path.Combine(PastaDasCopias, nome));
            _livrosOrdenados.Add(relativo);
        }
    }

    internal void VerificarOriginaisIntactos()
    {
        foreach (var (nome, hash) in HashDosOriginais)
        {
            using var s = File.OpenRead(Path.Combine(PastaDosOriginais, nome));
            Assert.Equal(hash, Convert.ToHexStringLower(SHA256.HashData(s)));
        }
    }

    private static string LocalizarLivros()
    {
        var variavel = Environment.GetEnvironmentVariable("ALEXANDRIA_AMOSTRA");
        if (!string.IsNullOrWhiteSpace(variavel))
        {
            return variavel;
        }

        return Path.Combine(RaizDoRepositorio(), "livros");
    }

    private static string RaizDoRepositorio()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Alexandria.sln")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Alexandria.sln nao encontrada acima de " + AppContext.BaseDirectory);
    }

    private async Task CalcularPaginasEsperadasAsync()
    {
        var exe = LocalizarExtrator();
        var extrator = new ExtratorEmProcessoSeparado(new OpcoesDoExtrator(exe));
        var mapa = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var relativo in _livrosOrdenados)
        {
            var r = await extrator.InspecionarAsync(Path.Combine(PastaDasCopias, Path.GetFileName(relativo)), CancellationToken.None);
            Assert.True(r.Sucesso, "O extrator nao inspecionou " + relativo + ": " + (r.Falhou ? r.Erro.Codigo.Valor : string.Empty));
            mapa[relativo] = r.Valor.TotalPaginas;
        }

        PaginasEsperadas = mapa;
    }

    private static string LocalizarExtrator()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var bin = Path.Combine(dir.FullName, "src", "Alexandria.Desktop", "bin");
            if (Directory.Exists(bin))
            {
                var achado = Directory.EnumerateFiles(bin, "Alexandria.Extractor.exe", SearchOption.AllDirectories)
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if (achado is not null)
                {
                    return achado;
                }
            }
        }

        throw new FileNotFoundException("Alexandria.Extractor.exe nao encontrado: compile o Desktop antes (dotnet build).");
    }

    // ---------- janela de teste ----------

    private Task IniciarJanelaAsync()
    {
        var pronto = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() =>
        {
            try
            {
                Ui = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Ui));
                var controle = new WebView2();
                _janela = new Window
                {
                    Title = "Teste do viewer (nao e a janela do produto)",
                    Width = 1100,
                    Height = 850,
                    WindowStyle = WindowStyle.ToolWindow,
                    Content = controle,
                };
                JanelasDeTeste.Mostrar(_janela);
                _servidor = new ServidorDeLivrosVirtuais();
                var opcoes = new OpcoesDoWebView2(OpcoesDoWebView2.PastaPadraoDoViewer(), OpcoesDoWebView2.PastaDoPerfilNaRaiz(Raiz), Diagnostico: true);
                Ponte = new PonteWebView2(controle, _servidor, opcoes, LogDaPonte);
                Controlador = new ControladorDoViewer(Ponte, Armazenamento, _servidor, LogDoControlador);
                Controlador.AoReceberDiagnostico += d => _diagnosticos.Enqueue((d, Stopwatch.GetTimestamp()));
                Controlador.AoMudarPosicao += p => _posicoes.Enqueue(p);
                Controlador.AoPressionarAtalho += a => _atalhos.Enqueue(a);
                Controlador.AoMudarSelecao += s => { _selecoes.Enqueue(s); _selecoesComTempo.Enqueue((s, Stopwatch.GetTimestamp())); };
                pronto.SetResult();
                Dispatcher.Run();
            }
            catch (Exception ex)
            {
                pronto.TrySetException(ex);
            }
        })
        { IsBackground = true, Name = "viewer-teste-ui" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        return pronto.Task.ContinueWith(async _ =>
        {
            var r = await Executar(() => Controlador.IniciarAsync());
            Assert.True(r.Sucesso, "O viewer nao iniciou: " + (r.Falhou ? r.Erro.Codigo.Valor : string.Empty));
            _pidsDoWebView = await Executar(() => Task.FromResult(Ponte.Core!.Environment.GetProcessInfos().Select(p => p.ProcessId).ToArray()));
        }, TaskScheduler.Default).Unwrap();
    }

    internal Task<T> Executar<T>(Func<Task<T>> acao) => Ui.InvokeAsync(acao).Task.Unwrap();

    internal Task Executar(Func<Task> acao) => Ui.InvokeAsync(acao).Task.Unwrap();

    internal Task<T> NaUi<T>(Func<T> acao) => Ui.InvokeAsync(acao).Task;

    // ---------- utilitarios ----------

    /// <summary>Avalia JS na pagina do viewer (CDP Runtime.evaluate, aguardando promessas) e devolve o valor.</summary>
    internal async Task<JsonElement> JsAsync(string expressao)
    {
        var parametros = JsonSerializer.Serialize(new { expression = expressao, awaitPromise = true, returnByValue = true });
        var json = await Executar(() => Ponte.Core!.CallDevToolsProtocolMethodAsync("Runtime.evaluate", parametros));
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("exceptionDetails", out var ex))
        {
            throw new InvalidOperationException("JS lancou: " + ex.GetProperty("text").GetString() + " | " + ex.ToString()[..Math.Min(300, ex.ToString().Length)]);
        }

        return doc.RootElement.GetProperty("result").TryGetProperty("value", out var v) ? v.Clone() : default;
    }

    /// <summary>
    /// Tecla pelo CDP (Input.dispatchKeyEvent) direto no renderer. <paramref name="modificadores"/>: Alt=1, Ctrl=2, Meta=4, Shift=8.
    /// Com <paramref name="texto"/> (Espaco) o evento e keyDown com caractere; sem ele, rawKeyDown.
    /// </summary>
    internal Task TeclaAsync(string tecla, string codigo, int teclaVirtual, int modificadores = 0, string? texto = null) =>
        Executar(async () =>
        {
            foreach (var tipo in new[] { texto is null ? "rawKeyDown" : "keyDown", "keyUp" })
            {
                var campos = new Dictionary<string, object>
                {
                    ["type"] = tipo,
                    ["modifiers"] = modificadores,
                    ["key"] = tecla,
                    ["code"] = codigo,
                    ["windowsVirtualKeyCode"] = teclaVirtual,
                };
                if (tipo != "keyUp" && texto is not null)
                {
                    campos["text"] = texto;
                }

                var p = JsonSerializer.Serialize(campos);
                await Ponte.Core!.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", p);
            }
        });

    /// <summary>Um passo da roda do mouse sobre a area de leitura (CDP Input.dispatchMouseEvent mouseWheel).</summary>
    internal Task RodaAsync(double deltaY, int modificadores = 0) =>
        Executar(async () =>
        {
            var p = JsonSerializer.Serialize(new { type = "mouseWheel", x = 400, y = 300, deltaX = 0, deltaY, modifiers = modificadores });
            await Ponte.Core!.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", p);
        });

    /// <summary>Muda a largura da janela de teste (a do WebView2 acompanha): imita o painel fixo de 340 px abrindo ou fechando.</summary>
    internal Task<bool> JanelaTopmostAsync() => NaUi(() => _janela!.Topmost);

    internal Task RedimensionarAsync(double largura) => NaUi(() => { _janela!.Width = largura; return 0; });

    internal async Task<bool> EsperarAsync(Func<Task<bool>> condicao, TimeSpan limite, int passoMs = 25)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < limite)
        {
            if (await condicao())
            {
                return true;
            }

            await Task.Delay(passoMs);
        }

        return await condicao();
    }

    /// <summary>Soma da memoria privada (Private Bytes) dos processos do WebView2 deste ambiente, em MB.</summary>
    internal async Task<double> MemoriaPrivadaMbAsync()
    {
        var pids = await Executar(() => Task.FromResult(Ponte.Core!.Environment.GetProcessInfos().Select(p => p.ProcessId).ToArray()));
        long total = 0;
        foreach (var pid in pids.Distinct())
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                total += p.PrivateMemorySize64;
            }
            catch (ArgumentException)
            {
                // terminou entre a listagem e a leitura
            }
        }

        return total / 1048576.0;
    }

    internal void LimparFilas()
    {
        _diagnosticos.Clear();
        _posicoes.Clear();
        _atalhos.Clear();
        _selecoes.Clear();
        _selecoesComTempo.Clear();
    }

    /// <summary>Um passo da roda com o botao esquerdo PRESSIONADO (rolar no meio de um arraste), CDP mouseWheel com buttons=1.</summary>
    internal Task RodaComBotaoAsync(double x, double y, double deltaY) =>
        Executar(async () =>
        {
            var p = JsonSerializer.Serialize(new { type = "mouseWheel", x, y, deltaX = 0, deltaY, buttons = 1 });
            await Ponte.Core!.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", p);
        });

    /// <summary>Clique com modificadores (Shift = 8) pelo CDP: pressiona e solta no ponto, com <paramref name="cliques"/> de contagem.</summary>
    internal async Task CliqueAsync(double x, double y, int modificadores = 0, int cliques = 1)
    {
        await Executar(async () =>
        {
            foreach (var tipo in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
            {
                var p = JsonSerializer.Serialize(new { type = tipo, x, y, button = tipo == "mouseMoved" ? "none" : "left", buttons = tipo == "mousePressed" ? 1 : 0, clickCount = tipo == "mouseMoved" ? 0 : cliques, modifiers = modificadores });
                await Ponte.Core!.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", p);
            }
        });
    }

    /// <summary>Evento de mouse pelo CDP (Input.dispatchMouseEvent), em pixels CSS do viewer. <paramref name="botoes"/>: bitmask dos botoes pressionados (esquerdo = 1).</summary>
    internal Task MouseAsync(string tipo, double x, double y, int botoes = 0, int cliques = 0) =>
        Executar(async () =>
        {
            var p = JsonSerializer.Serialize(new { type = tipo, x, y, button = botoes == 0 && tipo != "mouseReleased" ? "none" : "left", buttons = botoes, clickCount = cliques });
            await Ponte.Core!.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", p);
        });

    internal async Task<(Diagnostico Diag, long Ticks)?> EsperarDiagnosticoAsync(EventoDeDiagnostico evento, TimeSpan limite)
    {
        (Diagnostico, long)? achado = null;
        await EsperarAsync(() =>
        {
            foreach (var d in _diagnosticos)
            {
                if (d.Diag.Evento == evento)
                {
                    achado = d;
                    return Task.FromResult(true);
                }
            }

            return Task.FromResult(false);
        }, limite);
        return achado;
    }

    /// <summary>Abre, espera o primeiro texto, mede e fecha. <paramref name="destruir"/>=false e o controle do vazamento.</summary>
    internal async Task<MedidaDeLivro> CicloAsync(string relativo, bool destruir = true, Func<Task>? aoEstarAberto = null)
    {
        LimparFilas();
        var inicio = Stopwatch.GetTimestamp();
        var aberto = await Executar(() => Controlador.AbrirAsync(new PedidoDeAbertura(relativo)));
        Assert.True(aberto.Sucesso, "Falha ao abrir " + relativo + ": " + (aberto.Falhou ? aberto.Erro.Codigo.Valor : string.Empty));
        var texto = await EsperarDiagnosticoAsync(EventoDeDiagnostico.PrimeiroTexto, TimeSpan.FromSeconds(30));
        Assert.True(texto is not null, "Sem primeiro texto em 30 s: " + relativo);
        if (aoEstarAberto is not null)
        {
            await aoEstarAberto();
        }

        var nome = Path.GetFileName(relativo);
        var tamanhoMb = new FileInfo(Path.Combine(PastaDasCopias, nome)).Length / 1048576.0;
        if (destruir)
        {
            var fechado = await Executar(() => Controlador.FecharAsync());
            Assert.True(fechado.Sucesso);
        }
        else
        {
            await JsAsync("window.__alexDiag.fecharSemDestroy()");
            var fechado = await Executar(() => Controlador.FecharAsync());
            Assert.True(fechado.Sucesso);
        }

        await Task.Delay(300);
        var fechamento = _diagnosticos.Select(d => d.Diag).FirstOrDefault(d => d.Evento == EventoDeDiagnostico.Fechamento);
        return new MedidaDeLivro(
            nome, tamanhoMb, PaginasEsperadas[relativo], aberto.Valor.TotalPaginas,
            (texto!.Value.Ticks - inicio) * 1000.0 / Stopwatch.Frequency, texto.Value.Diag.Milissegundos ?? double.NaN,
            texto.Value.Diag.VarianciaDaPrimeiraPagina ?? double.NaN, texto.Value.Diag.Canvases ?? -1, texto.Value.Diag.HeapJsEmMb,
            await MemoriaPrivadaMbAsync(), fechamento?.TarefaDestruida, fechamento?.Canvases);
    }

    // ---------- fim limpo ----------

    private async Task AguardarFimDosProcessosAsync()
    {
        var limite = Stopwatch.StartNew();
        while (limite.Elapsed < TimeSpan.FromSeconds(20))
        {
            if (_pidsDoWebView.All(pid => !EstaVivoComoWebView(pid)))
            {
                return;
            }

            await Task.Delay(250);
        }

        // Ultimo recurso do teste: nao deixar processo de teste para tras.
        foreach (var pid in _pidsDoWebView.Where(EstaVivoComoWebView))
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                p.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // ja terminou
            }
        }

        throw new InvalidOperationException("Processos do WebView2 do teste nao terminaram sozinhos em 20 s (foram encerrados a forca).");
    }

    private static bool EstaVivoComoWebView(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited && p.ProcessName.Contains("webview2", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void TentarApagar(string pasta)
    {
        for (var i = 0; i < 5; i++)
        {
            try
            {
                if (Directory.Exists(pasta))
                {
                    Directory.Delete(pasta, recursive: true);
                }

                return;
            }
            catch (IOException)
            {
                Thread.Sleep(300);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(300);
            }
        }
    }
}
