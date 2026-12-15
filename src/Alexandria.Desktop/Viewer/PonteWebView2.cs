using System.Runtime.InteropServices;
using System.Text;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Alexandria.Desktop.Viewer;

/// <summary>
/// Liga um controle <see cref="WebView2"/> (padrao, janela nativa, sem CompositionControl: DEC-026) ao protocolo do
/// viewer. Configura o que a ARCHITECTURE 3.3 e 3.10 pedem: host virtual somente leitura para o viewer, host de livros
/// atendido por <see cref="ServidorDeLivrosVirtuais"/>, navegacao so dentro da origem do viewer, rede externa bloqueada
/// (a CSP da pagina nao vale para o Worker do PDF.js: o filtro de rede e obrigatorio, spike E3-S1 3.1), sem menus,
/// teclas do navegador, DevTools, downloads, permissoes nem objetos de host. Quem criou o controle e dono dele.
/// </summary>
public sealed class PonteWebView2 : IPonteDoViewer
{
    private readonly WebView2 _controle;
    private readonly ServidorDeLivrosVirtuais _servidor;
    private readonly OpcoesDoWebView2 _opcoes;
    private readonly ILogger<PonteWebView2> _log;
    private CoreWebView2? _core;
    private int _requisicoesBloqueadas;
    private int _origensRecusadas;

    public PonteWebView2(WebView2 controle, ServidorDeLivrosVirtuais servidor, OpcoesDoWebView2 opcoes, ILogger<PonteWebView2> log)
    {
        _controle = controle ?? throw new ArgumentNullException(nameof(controle));
        _servidor = servidor ?? throw new ArgumentNullException(nameof(servidor));
        _opcoes = opcoes ?? throw new ArgumentNullException(nameof(opcoes));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public event Action<string>? MensagemRecebida;

    public event Action<string>? ProcessoFalhou;

    /// <summary>Navegacoes e janelas novas recusadas, para teste e diagnostico.</summary>
    public int NavegacoesRecusadas { get; private set; }

    /// <summary>Requisicoes de rede a hosts nao autorizados que foram respondidas com 403.</summary>
    public int RequisicoesBloqueadas => Volatile.Read(ref _requisicoesBloqueadas);

    /// <summary>Mensagens do viewer com origem diferente da esperada (descartadas).</summary>
    public int OrigensRecusadas => Volatile.Read(ref _origensRecusadas);

    /// <summary>O WebView2 depois de iniciado (para os testes de integracao; o produto nao usa).</summary>
    internal CoreWebView2? Core => _core;

    public async Task<Resultado> IniciarAsync(CancellationToken ct)
    {
        if (!File.Exists(Path.Combine(_opcoes.PastaDoViewer, "index.html")))
        {
            _log.LogError("Os arquivos do viewer nao estao na pasta esperada.");
            return Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerIndisponivel));
        }

        try
        {
            var ambiente = await AmbienteDoWebView2.ObterAsync(_opcoes.PastaDoPerfil).ConfigureAwait(true);
            ct.ThrowIfCancellationRequested();
            await _controle.EnsureCoreWebView2Async(ambiente).ConfigureAwait(true);
            _core = _controle.CoreWebView2;
            Configurar(_core);
            await NavegarAsync(_core, ct).ConfigureAwait(true);
            return Resultado.Ok();
        }
        catch (Exception ex) when (ex is COMException or WebView2RuntimeNotFoundException or InvalidOperationException
                                       or ArgumentException or IOException or UnauthorizedAccessException)
        {
            // O texto da excecao pode ter caminho de pasta: so o tipo vai para o log.
            _log.LogError("O WebView2 nao iniciou: {Tipo}", ex.GetType().Name);
            return Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerIndisponivel));
        }
    }

    public Task EnviarAsync(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (_core is null)
        {
            throw new InvalidOperationException("O viewer ainda nao foi iniciado.");
        }

        if (Encoding.UTF8.GetByteCount(json) > LimitesDoProtocolo.TamanhoMaximoDaMensagemEmBytes)
        {
            throw new ArgumentException("Mensagem maior que o limite do protocolo.", nameof(json));
        }

        if (_controle.Dispatcher.CheckAccess())
        {
            _core.PostWebMessageAsJson(json);
            return Task.CompletedTask;
        }

        return _controle.Dispatcher.InvokeAsync(() => _core.PostWebMessageAsJson(json)).Task;
    }

    public ValueTask DisposeAsync()
    {
        if (_core is not null)
        {
            _core.WebMessageReceived -= AoReceberMensagem;
            _core.ProcessFailed -= AoFalharOProcesso;
            _core.WebResourceRequested -= AoPedirRecurso;
            _core.NavigationStarting -= AoIniciarNavegacao;
            _core.FrameNavigationStarting -= AoIniciarNavegacao;
            _core.NewWindowRequested -= AoPedirJanela;
            _core.PermissionRequested -= AoPedirPermissao;
            _core.DownloadStarting -= AoIniciarDownload;
            try
            {
                _core.ClearVirtualHostNameToFolderMapping(HostsDoViewer.NomeDoViewer);
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or ObjectDisposedException)
            {
                // O controle ja foi descartado pelo dono.
            }

            _core = null;
        }

        return ValueTask.CompletedTask;
    }

    private void Configurar(CoreWebView2 core)
    {
        var s = core.Settings;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.AreDefaultContextMenusEnabled = false;
        s.AreDevToolsEnabled = _opcoes.FerramentasDeDesenvolvimento;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.AreHostObjectsAllowed = false;
        s.IsBuiltInErrorPageEnabled = false;
        s.IsPinchZoomEnabled = false;
        s.IsSwipeNavigationEnabled = false;
        s.AreDefaultScriptDialogsEnabled = false;
        s.IsWebMessageEnabled = true;

        // Somente leitura (Deny): o viewer nao alcanca a pasta por XHR de outra origem. Os livros nao usam mapeamento de pasta.
        core.SetVirtualHostNameToFolderMapping(HostsDoViewer.NomeDoViewer, _opcoes.PastaDoViewer, CoreWebView2HostResourceAccessKind.Deny);

        core.NavigationStarting += AoIniciarNavegacao;
        core.FrameNavigationStarting += AoIniciarNavegacao;
        core.NewWindowRequested += AoPedirJanela;
        core.PermissionRequested += AoPedirPermissao;
        core.DownloadStarting += AoIniciarDownload;
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += AoPedirRecurso;
        core.WebMessageReceived += AoReceberMensagem;
        core.ProcessFailed += AoFalharOProcesso;
    }

    private async Task NavegarAsync(CoreWebView2 core, CancellationToken ct)
    {
        var concluida = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Terminou(object? remetente, CoreWebView2NavigationCompletedEventArgs e) => concluida.TrySetResult(e.IsSuccess);
        core.NavigationCompleted += Terminou;
        try
        {
            core.Navigate(_opcoes.Diagnostico ? HostsDoViewer.PaginaInicial + "?diag=1" : HostsDoViewer.PaginaInicial);
            using var registro = ct.Register(() => concluida.TrySetCanceled(ct));
            if (!await concluida.Task.ConfigureAwait(true))
            {
                throw new InvalidOperationException("A pagina do viewer nao carregou.");
            }
        }
        finally
        {
            core.NavigationCompleted -= Terminou;
        }
    }

    private void AoReceberMensagem(object? remetente, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // Origem: so a pagina do viewer fala com o host (ARCHITECTURE 3.2).
        if (!e.Source.StartsWith(HostsDoViewer.OrigemDoViewer + "/", StringComparison.Ordinal))
        {
            Interlocked.Increment(ref _origensRecusadas);
            _log.LogWarning("Mensagem de origem nao autorizada descartada.");
            return;
        }

        string json;
        try
        {
            json = e.WebMessageAsJson;
        }
        catch (Exception ex) when (ex is ArgumentException or COMException or InvalidOperationException)
        {
            return;
        }

        MensagemRecebida?.Invoke(json);
    }

    private void AoIniciarNavegacao(object? remetente, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!e.Uri.StartsWith(HostsDoViewer.OrigemDoViewer + "/", StringComparison.Ordinal))
        {
            e.Cancel = true;
            NavegacoesRecusadas++;
            _log.LogWarning("Navegacao para fora do viewer recusada.");
        }
    }

    private void AoPedirJanela(object? remetente, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        NavegacoesRecusadas++;
    }

    private static void AoPedirPermissao(object? remetente, CoreWebView2PermissionRequestedEventArgs e) =>
        e.State = CoreWebView2PermissionState.Deny;

    private static void AoIniciarDownload(object? remetente, CoreWebView2DownloadStartingEventArgs e) => e.Cancel = true;

    private void AoPedirRecurso(object? remetente, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (_core is null || !Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri))
        {
            return;
        }

        if (uri.Scheme is "data" or "blob")
        {
            return;
        }

        if (uri.Scheme == Uri.UriSchemeHttps && string.Equals(uri.Host, HostsDoViewer.NomeDosLivros, StringComparison.OrdinalIgnoreCase))
        {
            var resposta = _servidor.Responder(new RequisicaoDeLivro(
                e.Request.Method, uri.AbsolutePath, Cabecalho(e.Request, "Origin"), Cabecalho(e.Request, "Range")));
            e.Response = _core.Environment.CreateWebResourceResponse(resposta.Corpo, resposta.Status, resposta.Motivo, MontarCabecalhos(resposta));
            return;
        }

        if (uri.Scheme == Uri.UriSchemeHttps && string.Equals(uri.Host, HostsDoViewer.NomeDoViewer, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Qualquer outro destino (http, https externo, file, ws...): bloqueado. So o nome do host vai ao log.
        Interlocked.Increment(ref _requisicoesBloqueadas);
        _log.LogWarning("Requisicao de rede bloqueada: esquema={Esquema}", uri.Scheme);
        e.Response = _core.Environment.CreateWebResourceResponse(null, 403, "Blocked", string.Empty);
    }

    private static string? Cabecalho(CoreWebView2WebResourceRequest pedido, string nome) =>
        pedido.Headers.Contains(nome) ? pedido.Headers.GetHeader(nome) : null;

    private static string MontarCabecalhos(RespostaDeLivro resposta) =>
        string.Join("\r\n", resposta.Cabecalhos.Select(c => c.Key + ": " + c.Value));

    private void AoFalharOProcesso(object? remetente, CoreWebView2ProcessFailedEventArgs e)
    {
        // Falhas de GPU ou utilitario o Chromium recupera sozinho; so as que derrubam a pagina inutilizam o viewer.
        if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited
            or CoreWebView2ProcessFailedKind.RenderProcessExited
            or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive
            or CoreWebView2ProcessFailedKind.FrameRenderProcessExited)
        {
            ProcessoFalhou?.Invoke(e.ProcessFailedKind.ToString());
        }
    }
}
