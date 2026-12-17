using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Viewer;

public enum EstadoDoViewer
{
    Novo,
    Iniciando,
    Pronto,
    Abrindo,
    Aberto,
    Fechando,
    Indisponivel,
    Descartado,
}

/// <summary>O que o leitor precisa para abrir um livro. <c>CaminhoRelativo</c> e o da biblioteca (nunca absoluto).</summary>
public sealed record PedidoDeAbertura(
    string CaminhoRelativo,
    int Pagina = 1,
    double Fracao = 0,
    ZoomDoViewer? Zoom = null,
    bool AltoContraste = false,
    string? Titulo = null);

public sealed record AberturaDoDocumento(int TotalPaginas);

public sealed record OpcoesDoControladorDoViewer
{
    public TimeSpan TempoParaFicarPronto { get; init; } = TimeSpan.FromSeconds(20);

    public TimeSpan TempoParaAbrir { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan TempoParaFechar { get; init; } = TimeSpan.FromSeconds(10);
}

/// <summary>
/// Lado host do protocolo v1 (ARCHITECTURE 3.1 a 3.4 e 3.9): handshake, abrir, comandos de navegacao, <c>fechar</c>
/// obrigatorio e eventos tipados. Um WebView2 reutilizavel: o mesmo viewer abre um livro depois do outro, e antes de
/// abrir outro, de sair do leitor ou de descartar o controlador o host manda <c>fechar</c> (libera o loadingTask).
/// Falhas esperadas voltam como <see cref="Resultado"/> com codigo do catalogo; nada aqui expoe caminho absoluto.
/// </summary>
public sealed class ControladorDoViewer : IViewerDoLeitor, IAsyncDisposable
{
    private readonly IPonteDoViewer _ponte;
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly ServidorDeLivrosVirtuais _servidor;
    private readonly OpcoesDoControladorDoViewer _opcoes;
    private readonly ILogger<ControladorDoViewer> _log;
    private readonly TimeProvider _tempo;

    private readonly object _trava = new();
    private readonly SemaphoreSlim _comandos = new(1, 1);
    private readonly Dictionary<string, TaskCompletionSource<EventoDoViewer>> _pendentes = new(StringComparer.Ordinal);
    private TaskCompletionSource<ViewerPronto>? _aguardandoPronto;
    private EstadoDoViewer _estado = EstadoDoViewer.Novo;
    private string? _urlPublicada;
    private int _sequencia;
    private int _mensagensDescartadas;

    public ControladorDoViewer(
        IPonteDoViewer ponte,
        IArmazenamentoArquivos armazenamento,
        ServidorDeLivrosVirtuais servidor,
        ILogger<ControladorDoViewer> log,
        OpcoesDoControladorDoViewer? opcoes = null,
        TimeProvider? tempo = null)
    {
        _ponte = ponte ?? throw new ArgumentNullException(nameof(ponte));
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
        _servidor = servidor ?? throw new ArgumentNullException(nameof(servidor));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _opcoes = opcoes ?? new OpcoesDoControladorDoViewer();
        _tempo = tempo ?? TimeProvider.System;
        _ponte.MensagemRecebida += AoReceberMensagem;
        _ponte.ProcessoFalhou += AoFalharOProcesso;
    }

    public EstadoDoViewer Estado
    {
        get
        {
            lock (_trava)
            {
                return _estado;
            }
        }
    }

    /// <summary>Quantas mensagens do viewer foram descartadas por violar o protocolo (so contagem, nunca conteudo).</summary>
    public int MensagensDescartadas => Volatile.Read(ref _mensagensDescartadas);

    public event Action<PosicaoMudou>? AoMudarPosicao;

    public event Action<PosicaoRestaurada>? AoRestaurarPosicao;

    public event Action<string>? AoPressionarAtalho;

    /// <summary>A selecao de texto do usuario mudou (E4-1). So chega com documento aberto; sem selecao vem <see cref="SelecaoDoLeitor.Vazia"/>.</summary>
    public event Action<SelecaoDoLeitor>? AoMudarSelecao;

    /// <summary>"Destacar" ou "Anotar" na barra de selecao do viewer (E4-2, E4-3). So chega com documento aberto, com selecao completa.</summary>
    public event Action<AcaoDaSelecao>? AoAcionarSelecao;

    /// <summary>O usuario clicou num destaque desenhado (E4-2). So chega com documento aberto.</summary>
    public event Action<Guid>? AoClicarDestaque;

    /// <summary>O usuario clicou (ou teclou Enter/Espaco) no pino de nota na margem de um destaque (E4-3). O Guid e o do DESTAQUE. So chega com documento aberto.</summary>
    public event Action<Guid>? AoClicarPino;

    /// <summary>O viewer achou (ou nao) a ocorrencia atual da busca na pagina (E5-4, R-B7). So chega com documento aberto.</summary>
    public event Action<OcorrenciaMarcada>? AoMarcarOcorrencia;

    /// <summary>O viewer pediu o menu da pagina (botao direito ou Shift+F10): <c>menuDaPagina</c>. So chega com documento aberto.</summary>
    public event Action<MenuDaPaginaPedido>? AoPedirMenuDaPagina;

    public event Action<Diagnostico>? AoReceberDiagnostico;

    /// <summary>O viewer ficou inutilizavel (processo caiu). O leitor deve recarregar (E3-5).</summary>
    public event Action<Erro>? AoFalhar;

    public async Task<Resultado> IniciarAsync(CancellationToken ct = default)
    {
        TaskCompletionSource<ViewerPronto> pronto;
        lock (_trava)
        {
            if (_estado != EstadoDoViewer.Novo)
            {
                return Falha(CodigosDeErro.Leitor.ViewerIndisponivel);
            }

            _estado = EstadoDoViewer.Iniciando;
            pronto = _aguardandoPronto = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        var iniciou = await _ponte.IniciarAsync(ct).ConfigureAwait(true);
        if (iniciou.Falhou)
        {
            Marcar(EstadoDoViewer.Indisponivel);
            _log.LogError("O viewer nao iniciou: {Codigo}", iniciou.Erro.Codigo);
            return Falha(CodigosDeErro.Leitor.ViewerIndisponivel);
        }

        ViewerPronto anuncio;
        try
        {
            anuncio = await pronto.Task.WaitAsync(_opcoes.TempoParaFicarPronto, _tempo, ct).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            Marcar(EstadoDoViewer.Indisponivel);
            return Falha(CodigosDeErro.Leitor.ViewerNaoRespondeu);
        }
        catch (ViewerCaiuException)
        {
            return Falha(CodigosDeErro.Leitor.ViewerCaiu);
        }
        catch (OperationCanceledException)
        {
            Marcar(EstadoDoViewer.Indisponivel);
            throw;
        }

        if (anuncio.Protocolo != LimitesDoProtocolo.Versao)
        {
            // Versao diferente: o host aborta com mensagem clara (ARCHITECTURE 3.1, item 3).
            Marcar(EstadoDoViewer.Indisponivel);
            _log.LogError("Versao do protocolo do viewer incompativel: viewer={Viewer} host={Host}", anuncio.Protocolo, LimitesDoProtocolo.Versao);
            return Falha(CodigosDeErro.Leitor.ViewerVersaoIncompativel);
        }

        Marcar(EstadoDoViewer.Pronto);
        _log.LogInformation("Viewer pronto (protocolo {Protocolo}, PDF.js {Pdfjs})", anuncio.Protocolo, anuncio.VersaoPdfjs);
        return Resultado.Ok();
    }

    public async Task<Resultado<AberturaDoDocumento>> AbrirAsync(PedidoDeAbertura pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var zoom = pedido.Zoom ?? ZoomDoViewer.AjustarALargura;
        var motivo = ValidadorDeComandos.ValidarPagina(pedido.Pagina) ?? ValidadorDeComandos.ValidarFracao(pedido.Fracao) ?? ValidadorDeComandos.ValidarZoom(zoom);
        if (motivo is not null || string.IsNullOrWhiteSpace(pedido.CaminhoRelativo))
        {
            return Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ComandoInvalido));
        }

        await _comandos.WaitAsync(ct).ConfigureAwait(true);
        try
        {
            if (Estado is not (EstadoDoViewer.Pronto or EstadoDoViewer.Aberto))
            {
                return Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerIndisponivel));
            }

            if (Estado == EstadoDoViewer.Aberto)
            {
                var fechou = await FecharSemTravaAsync(ct).ConfigureAwait(true);
                if (fechou.Falhou)
                {
                    return Resultado<AberturaDoDocumento>.Falha(fechou.Erro);
                }
            }

            // O arquivo e resolvido pelo armazenamento (valida o caminho relativo e recusa ponto de reanalise).
            if (!_armazenamento.Existe(pedido.CaminhoRelativo))
            {
                return Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.ArquivoAusente));
            }

            var caminho = _armazenamento.ResolverCaminho(pedido.CaminhoRelativo);
            if (caminho.Falhou)
            {
                return Resultado<AberturaDoDocumento>.Falha(caminho.Erro);
            }

            var publicada = _servidor.Publicar(caminho.Valor);
            if (publicada.Falhou)
            {
                return Resultado<AberturaDoDocumento>.Falha(publicada.Erro);
            }

            return await AbrirPublicadoAsync(publicada.Valor, pedido, zoom, ct).ConfigureAwait(true);
        }
        finally
        {
            _comandos.Release();
        }
    }

    /// <summary>O título é só o nome acessível da página: sem título vazio e cortado em <see cref="LimitesDoProtocolo.TituloMaximo"/>.</summary>
    internal static string? TituloParaOProtocolo(string? titulo)
    {
        var limpo = titulo?.Trim();
        if (string.IsNullOrEmpty(limpo))
        {
            return null;
        }

        return limpo.Length <= LimitesDoProtocolo.TituloMaximo ? limpo : limpo[..(LimitesDoProtocolo.TituloMaximo - 1)] + "…";
    }

    private async Task<Resultado<AberturaDoDocumento>> AbrirPublicadoAsync(string url, PedidoDeAbertura pedido, ZoomDoViewer zoom, CancellationToken ct)
    {
        _urlPublicada = url;
        var (id, aguardando) = NovaEspera();
        Marcar(EstadoDoViewer.Abrindo);
        try
        {
            await _ponte.EnviarAsync(SerializadorDeComandos.Serializar(
                new ComandoAbrir(url, pedido.Pagina, pedido.Fracao, zoom, pedido.AltoContraste, TituloParaOProtocolo(pedido.Titulo)), id)).ConfigureAwait(true);

            var resposta = await aguardando.Task.WaitAsync(_opcoes.TempoParaAbrir, _tempo, ct).ConfigureAwait(true);
            switch (resposta)
            {
                case DocumentoAberto aberto:
                    Marcar(EstadoDoViewer.Aberto);
                    _log.LogInformation("Documento aberto no viewer ({Paginas} paginas)", aberto.TotalPaginas);
                    return Resultado<AberturaDoDocumento>.Ok(new AberturaDoDocumento(aberto.TotalPaginas));
                case ErroDeDocumento erro:
                    DescartarPublicacao();
                    Marcar(EstadoDoViewer.Pronto);
                    _log.LogWarning("O viewer nao abriu o documento: classe={Classe}", erro.Classe);
                    return Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(CodigoParaClasse(erro.Classe)));
                default:
                    throw new InvalidOperationException("Resposta inesperada ao abrir.");
            }
        }
        catch (TimeoutException)
        {
            return await AbortarAberturaAsync(CodigosDeErro.Leitor.ViewerNaoRespondeu).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            await AbortarAberturaAsync(CodigosDeErro.Leitor.ViewerNaoRespondeu).ConfigureAwait(true);
            throw;
        }
        catch (ViewerCaiuException)
        {
            return Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerCaiu));
        }
        finally
        {
            RemoverEspera(id);
        }
    }

    private async Task<Resultado<AberturaDoDocumento>> AbortarAberturaAsync(CodigoErro codigo)
    {
        // Abertura que nao terminou: tenta fechar o que o viewer possa ter comecado (sem esperar resposta longa).
        DescartarPublicacao();
        if (Estado == EstadoDoViewer.Abrindo)
        {
            try
            {
                await _ponte.EnviarAsync(SerializadorDeComandos.Serializar(new ComandoFechar())).ConfigureAwait(true);
                Marcar(EstadoDoViewer.Pronto);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Marcar(EstadoDoViewer.Indisponivel);
            }
        }

        return Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(codigo));
    }

    /// <summary>Manda <c>fechar</c> e espera <c>fechado</c>. Sem documento aberto nao faz nada. Sempre revoga a URL do livro.</summary>
    public async Task<Resultado> FecharAsync(CancellationToken ct = default)
    {
        await _comandos.WaitAsync(ct).ConfigureAwait(true);
        try
        {
            return await FecharSemTravaAsync(ct).ConfigureAwait(true);
        }
        finally
        {
            _comandos.Release();
        }
    }

    private async Task<Resultado> FecharSemTravaAsync(CancellationToken ct)
    {
        var estado = Estado;
        if (estado is EstadoDoViewer.Pronto or EstadoDoViewer.Novo or EstadoDoViewer.Descartado or EstadoDoViewer.Iniciando)
        {
            DescartarPublicacao();
            return Resultado.Ok();
        }

        if (estado == EstadoDoViewer.Indisponivel)
        {
            DescartarPublicacao();
            return Falha(CodigosDeErro.Leitor.ViewerIndisponivel);
        }

        var (id, aguardando) = NovaEspera();
        Marcar(EstadoDoViewer.Fechando);
        try
        {
            await _ponte.EnviarAsync(SerializadorDeComandos.Serializar(new ComandoFechar(), id)).ConfigureAwait(true);
            await aguardando.Task.WaitAsync(_opcoes.TempoParaFechar, _tempo, ct).ConfigureAwait(true);
            Marcar(EstadoDoViewer.Pronto);
            return Resultado.Ok();
        }
        catch (TimeoutException)
        {
            Marcar(EstadoDoViewer.Indisponivel);
            _log.LogError("O viewer nao confirmou o fechamento do documento");
            return Falha(CodigosDeErro.Leitor.ViewerNaoRespondeu);
        }
        catch (ViewerCaiuException)
        {
            return Falha(CodigosDeErro.Leitor.ViewerCaiu);
        }
        finally
        {
            RemoverEspera(id);
            DescartarPublicacao();
        }
    }

    public Task<Resultado> IrParaPaginaAsync(int pagina, double? fracao = null) =>
        EnviarComandoAsync(new ComandoIrParaPagina(pagina, fracao), exigeDocumento: true);

    public Task<Resultado> DefinirZoomAsync(ZoomDoViewer zoom) =>
        EnviarComandoAsync(new ComandoDefinirZoom(zoom), exigeDocumento: true);

    /// <summary>Manda <c>limparSelecao</c>: o viewer tira a selecao e responde com <c>selecaoMudou</c> sem selecao.</summary>
    public Task<Resultado> LimparSelecaoAsync() =>
        EnviarComandoAsync(new ComandoLimparSelecao(), exigeDocumento: true);

    public Task<Resultado> DefinirDestaquesAsync(IReadOnlyList<DestaqueNoViewer> itens) =>
        EnviarComandoAsync(new ComandoDefinirDestaques(itens), exigeDocumento: true);

    public Task<Resultado> AdicionarDestaqueAsync(DestaqueNoViewer destaque) =>
        EnviarComandoAsync(new ComandoAdicionarDestaque(destaque), exigeDocumento: true);

    public Task<Resultado> AtualizarDestaqueAsync(DestaqueNoViewer destaque) =>
        EnviarComandoAsync(new ComandoAtualizarDestaque(destaque), exigeDocumento: true);

    public Task<Resultado> RemoverDestaqueAsync(Guid id) =>
        EnviarComandoAsync(new ComandoRemoverDestaque(id), exigeDocumento: true);

    public Task<Resultado> DefinirOcorrenciasAsync(IReadOnlyList<string> termos, bool prefixoNoUltimoTermo, OcorrenciaAtual? atual = null, string? id = null) =>
        id is not null && !ValidadorDeId.Valido(id)
            ? Task.FromResult(Falha(CodigosDeErro.Leitor.ComandoInvalido))
            : EnviarComandoAsync(new ComandoDefinirOcorrencias(termos, prefixoNoUltimoTermo, atual), exigeDocumento: true, id);

    public Task<Resultado> LimparOcorrenciasAsync() =>
        EnviarComandoAsync(new ComandoLimparOcorrencias(), exigeDocumento: true);

    public Task<Resultado> DefinirRotacaoAsync(int graus) =>
        EnviarComandoAsync(new ComandoDefinirRotacao(graus), exigeDocumento: true);

    public Task<Resultado> DefinirPreferenciasAsync(bool? altoContraste, bool? reduzirMovimento) =>
        EnviarComandoAsync(new ComandoDefinirPreferencias(altoContraste, reduzirMovimento), exigeDocumento: false);

    private async Task<Resultado> EnviarComandoAsync(ComandoDoViewer comando, bool exigeDocumento, string? id = null)
    {
        if (ValidadorDeComandos.Validar(comando) is not null)
        {
            return Falha(CodigosDeErro.Leitor.ComandoInvalido);
        }

        var estado = Estado;
        if (exigeDocumento ? estado != EstadoDoViewer.Aberto : estado is not (EstadoDoViewer.Pronto or EstadoDoViewer.Aberto))
        {
            return Falha(CodigosDeErro.Leitor.ViewerIndisponivel);
        }

        await _ponte.EnviarAsync(SerializadorDeComandos.Serializar(comando, id)).ConfigureAwait(true);
        return Resultado.Ok();
    }

    public async ValueTask DisposeAsync()
    {
        if (Estado == EstadoDoViewer.Descartado)
        {
            return;
        }

        // ARCHITECTURE 3.9: fechar o documento e obrigatorio ao fechar a janela. Melhor esforco, com prazo curto.
        try
        {
            using var limite = new CancellationTokenSource(_opcoes.TempoParaFechar);
            await FecharAsync(limite.Token).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            // Descarte nao pode falhar por causa do viewer.
        }

        Marcar(EstadoDoViewer.Descartado);
        _ponte.MensagemRecebida -= AoReceberMensagem;
        _ponte.ProcessoFalhou -= AoFalharOProcesso;
        _servidor.RevogarTudo();
        FalharPendentes();
        await _ponte.DisposeAsync().ConfigureAwait(true);
    }

    private void AoReceberMensagem(string json)
    {
        var leitura = LeitorDeEventos.Ler(json);
        if (!leitura.Valida)
        {
            Interlocked.Increment(ref _mensagensDescartadas);
            // So o motivo e o tipo conhecido: nunca o conteudo (ARCHITECTURE 3.2).
            _log.LogWarning("Mensagem do viewer descartada: {Detalhe}", LeitorDeEventos.DescreverParaLog(leitura));
            return;
        }

        var evento = leitura.Evento!;
        switch (evento)
        {
            case ViewerPronto pronto:
                lock (_trava)
                {
                    _aguardandoPronto?.TrySetResult(pronto);
                }

                break;
            case DocumentoAberto or ErroDeDocumento or DocumentoFechado:
                Completar(evento);
                break;
            case PosicaoRestaurada restaurada:
                Notificar(AoRestaurarPosicao, restaurada);
                break;
            case PosicaoMudou mudou when Estado == EstadoDoViewer.Aberto:
                Notificar(AoMudarPosicao, mudou);
                break;
            case SelecaoMudou selecao when Estado == EstadoDoViewer.Aberto:
                Notificar(AoMudarSelecao, selecao.Selecao);
                break;
            case AcaoDaSelecao acao when Estado == EstadoDoViewer.Aberto:
                Notificar(AoAcionarSelecao, acao);
                break;
            case DestaqueClicado clicado when Estado == EstadoDoViewer.Aberto:
                Notificar(AoClicarDestaque, clicado.DestaqueId);
                break;
            case PinoClicado pino when Estado == EstadoDoViewer.Aberto:
                Notificar(AoClicarPino, pino.DestaqueId);
                break;
            case OcorrenciaMarcada marcada when Estado == EstadoDoViewer.Aberto:
                Notificar(AoMarcarOcorrencia, marcada);
                break;
            case MenuDaPaginaPedido menu when Estado == EstadoDoViewer.Aberto:
                Notificar(AoPedirMenuDaPagina, menu);
                break;
            case AtalhoPressionado atalho:
                Notificar(AoPressionarAtalho, atalho.Combinacao);
                break;
            case Diagnostico diagnostico:
                Notificar(AoReceberDiagnostico, diagnostico);
                break;
        }
    }

    private void AoFalharOProcesso(string tipo)
    {
        _log.LogError("O processo do WebView2 falhou: {Tipo}", tipo);
        Marcar(EstadoDoViewer.Indisponivel);
        FalharPendentes();
        Notificar(AoFalhar, CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerCaiu));
    }

    private void Completar(EventoDoViewer evento)
    {
        TaskCompletionSource<EventoDoViewer>? espera = null;
        lock (_trava)
        {
            if (evento.Id is not null)
            {
                _pendentes.TryGetValue(evento.Id, out espera);
            }
        }

        // Resposta sem espera correspondente (id de outra abertura, ou repetida) e ignorada.
        espera?.TrySetResult(evento);
    }

    private void FalharPendentes()
    {
        List<TaskCompletionSource<EventoDoViewer>> espera;
        lock (_trava)
        {
            espera = [.. _pendentes.Values];
            _aguardandoPronto?.TrySetException(new ViewerCaiuException());
        }

        foreach (var e in espera)
        {
            e.TrySetException(new ViewerCaiuException());
        }
    }

    private (string Id, TaskCompletionSource<EventoDoViewer> Espera) NovaEspera()
    {
        var espera = new TaskCompletionSource<EventoDoViewer>(TaskCreationOptions.RunContinuationsAsynchronously);
        var id = "c" + Interlocked.Increment(ref _sequencia).ToString(System.Globalization.CultureInfo.InvariantCulture);
        lock (_trava)
        {
            _pendentes[id] = espera;
        }

        return (id, espera);
    }

    private void RemoverEspera(string id)
    {
        lock (_trava)
        {
            _pendentes.Remove(id);
        }
    }

    private void DescartarPublicacao()
    {
        var url = Interlocked.Exchange(ref _urlPublicada, null);
        _servidor.Revogar(url);
    }

    private void Marcar(EstadoDoViewer novo)
    {
        lock (_trava)
        {
            // Descartado e terminal; Indisponivel so sai por um novo controlador (recarga e do E3-5).
            if (_estado != EstadoDoViewer.Descartado && !(_estado == EstadoDoViewer.Indisponivel && novo != EstadoDoViewer.Descartado))
            {
                _estado = novo;
            }
        }
    }

    private void Notificar<T>(Action<T>? manipulador, T argumento)
    {
        try
        {
            manipulador?.Invoke(argumento);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Quem assina nao pode derrubar a ponte do viewer; o defeito aparece no log (so o tipo, sem mensagem).
            _log.LogError("Excecao em quem assina um evento do viewer: {Tipo}", ex.GetType().Name);
        }
    }

    private static CodigoErro CodigoParaClasse(ClasseDeErroDoDocumento classe) => classe switch
    {
        ClasseDeErroDoDocumento.Senha => CodigosDeErro.Leitor.PdfProtegidoPorSenha,
        ClasseDeErroDoDocumento.Invalido => CodigosDeErro.Leitor.PdfInvalido,
        ClasseDeErroDoDocumento.Ausente => CodigosDeErro.Armazenamento.ArquivoAusente,
        _ => CodigosDeErro.Leitor.FalhaAoAbrir,
    };

    private static Resultado Falha(CodigoErro codigo) => Resultado.Falha(CodigosDeErro.ErroPadrao(codigo));

    private sealed class ViewerCaiuException : Exception;
}
