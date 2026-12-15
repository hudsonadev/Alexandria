using System.Windows.Controls;
using System.Windows.Automation;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Viewer;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Wpf;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// A superficie do Leitor na janela principal (IJanelaDoLeitor): cria o <see cref="WebView2"/> (padrao, janela nativa: DEC-026),
/// a <see cref="PonteWebView2"/> e o <see cref="ControladorDoViewer"/> na primeira abertura, reaproveita-os e recria tudo se o viewer
/// ficou inutilizavel (<c>Indisponivel</c> ou <c>Descartado</c>, p.ex. o processo do WebView2 caiu). E dona do viewer: ele vive ate
/// <see cref="DescartarAsync"/>, que a janela chama DEPOIS de <see cref="LeitorViewModel.EncerrarAsync"/> no fechamento.
/// Tudo na thread da interface. O controle entra no <see cref="Anfitriao"/> (a area do viewer da <c>LeitorView</c>).
/// </summary>
public sealed class JanelaDoLeitor : IJanelaDoLeitor, IAsyncDisposable
{
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly PastasDoAplicativo _pastas;
    private readonly ILoggerFactory _fabricaDeLog;
    private readonly ILogger<JanelaDoLeitor> _log;
    private readonly SemaphoreSlim _trava = new(1, 1);
    private WebView2? _controle;
    private ControladorDoViewer? _controlador;
    private bool _descartada;

    public JanelaDoLeitor(IArmazenamentoArquivos armazenamento, PastasDoAplicativo pastas, ILoggerFactory fabricaDeLog)
    {
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
        _pastas = pastas ?? throw new ArgumentNullException(nameof(pastas));
        _fabricaDeLog = fabricaDeLog ?? throw new ArgumentNullException(nameof(fabricaDeLog));
        _log = fabricaDeLog.CreateLogger<JanelaDoLeitor>();
    }

    /// <summary>Onde o WebView2 e posto (a janela liga isto antes da primeira abertura).</summary>
    public Panel? Anfitriao { get; set; }

    /// <summary>Ha um viewer criado (mesmo ocioso). A janela so precisa esperar o descarte quando ha.</summary>
    public bool TemViewer => _controlador is not null;

    /// <summary>Quantas vezes um viewer novo foi criado (1 na vida normal; mais se o WebView2 caiu). Para testes e diagnostico.</summary>
    public int ViewersCriados { get; private set; }

    /// <summary>Opcoes extras (so testes): liga o <c>diagnostico</c> do viewer.</summary>
    internal bool Diagnostico { get; set; }

    internal ControladorDoViewer? Controlador => _controlador;

    internal WebView2? Controle => _controle;

    public async Task<Resultado<IViewerDoLeitor>> ObterViewerAsync(CancellationToken ct)
    {
        await _trava.WaitAsync(ct).ConfigureAwait(true);
        try
        {
            if (_descartada || Anfitriao is null)
            {
                return Resultado<IViewerDoLeitor>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerIndisponivel));
            }

            if (_controlador is { Estado: not (EstadoDoViewer.Indisponivel or EstadoDoViewer.Descartado) } vivo)
            {
                return Resultado<IViewerDoLeitor>.Ok(vivo);
            }

            await DescartarAtualAsync().ConfigureAwait(true);
            return await CriarAsync(Anfitriao, ct).ConfigureAwait(true);
        }
        finally
        {
            _trava.Release();
        }
    }

    /// <summary>Fecha o documento (melhor esforco, com prazo) e destroi o WebView2. Depois disto <see cref="ObterViewerAsync"/> recusa.</summary>
    public async Task DescartarAsync()
    {
        await _trava.WaitAsync().ConfigureAwait(true);
        try
        {
            _descartada = true;
            await DescartarAtualAsync().ConfigureAwait(true);
        }
        finally
        {
            _trava.Release();
        }
    }

    public ValueTask DisposeAsync() => new(DescartarAsync());

    private async Task<Resultado<IViewerDoLeitor>> CriarAsync(Panel anfitriao, CancellationToken ct)
    {
        var controle = new WebView2
        {
            // O fundo do WebView2 antes e fora da pagina: poco (#0A111D), a mesma cor do entorno da pagina do design.
            DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x0A, 0x11, 0x1D),
        };
        AutomationProperties.SetName(controle, "Página do livro");
        anfitriao.Children.Add(controle);

        var servidor = new ServidorDeLivrosVirtuais();
        var opcoes = new OpcoesDoWebView2(OpcoesDoWebView2.PastaPadraoDoViewer(), OpcoesDoWebView2.PastaDoPerfilNaRaiz(_pastas.Raiz), Diagnostico);
        var ponte = new PonteWebView2(controle, servidor, opcoes, _fabricaDeLog.CreateLogger<PonteWebView2>());
        var controlador = new ControladorDoViewer(ponte, _armazenamento, servidor, _fabricaDeLog.CreateLogger<ControladorDoViewer>());
        _controle = controle;
        _controlador = controlador;
        ViewersCriados++;

        Resultado iniciou;
        try
        {
            iniciou = await controlador.IniciarAsync(ct).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            await DescartarAtualAsync().ConfigureAwait(true);
            throw;
        }

        if (iniciou.Falhou)
        {
            _log.LogWarning("Leitor: o viewer nao iniciou ({Codigo}).", iniciou.Erro.Codigo);
            var erro = iniciou.Erro;
            await DescartarAtualAsync().ConfigureAwait(true);
            return Resultado<IViewerDoLeitor>.Falha(erro);
        }

        return Resultado<IViewerDoLeitor>.Ok(controlador);
    }

    private async Task DescartarAtualAsync()
    {
        var controlador = _controlador;
        var controle = _controle;
        _controlador = null;
        _controle = null;
        if (controlador is not null)
        {
            try
            {
                await controlador.DisposeAsync().ConfigureAwait(true);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log.LogWarning(e, "Leitor: erro ao descartar o viewer.");
            }
        }

        if (controle is not null)
        {
            Anfitriao?.Children.Remove(controle);
            try
            {
                controle.Dispose();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _log.LogWarning(e, "Leitor: erro ao descartar o WebView2.");
            }
        }
    }
}
