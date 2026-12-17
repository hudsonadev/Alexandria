using System.Collections.ObjectModel;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>Em que ponto esta o Leitor (FLUXO, secao 3: <c>leitor-abrindo</c> e <c>leitor</c>; o erro e o E3-5).</summary>
public enum EstadoDoLeitor
{
    /// <summary>Nenhum livro aberto (a Estante esta a vista).</summary>
    Ocioso,

    /// <summary>Carregando o livro e abrindo o PDF no viewer: pagina-esqueleto com <see cref="LeitorViewModel.TextoDeAbertura"/>.</summary>
    Abrindo,

    /// <summary>O documento esta aberto no viewer; a posicao e salva sozinha.</summary>
    Lendo,

    /// <summary>A abertura falhou ou o viewer caiu; veja <see cref="LeitorViewModel.Erro"/>. "Tentar de novo" e "Voltar" valem.</summary>
    Erro,

    /// <summary>Gravando a posicao e fechando o documento (instantes antes de voltar para a Estante ou de sair).</summary>
    Fechando,
}

/// <summary>
/// ViewModel do Leitor (E3-2), testavel sem janela: nenhum tipo WPF, fala com a tela por <see cref="IShell"/> e
/// <see cref="IJanelaDoLeitor"/> e com o viewer por <see cref="IViewerDoLeitor"/>.
/// <para>
/// Contrato para a tela (Demeter): chame <see cref="AbrirAsync"/> quando a Estante disparar <c>AbrirLivroSolicitado</c>;
/// ligue o botao/atalho de voltar a <see cref="VoltarCommand"/> e "Tentar de novo" a <see cref="TentarDeNovoCommand"/>;
/// no fechamento da janela chame <see cref="EncerrarAsync"/> e so depois destrua o viewer. Mostre o que o estado diz:
/// <see cref="Estado"/> (Abrindo = esqueleto com <see cref="TextoDeAbertura"/>; Lendo = viewer, <see cref="Titulo"/>,
/// <see cref="PaginaAtual"/> de <see cref="TotalPaginas"/>; Erro = <see cref="Erro"/>). Tudo roda na thread da interface (as
/// continuacoes voltam a ela); as propriedades so mudam ali.
/// </para>
/// <para>
/// Concorrencia: as operacoes (abrir, voltar, encerrar) correm uma por vez, em fila. <see cref="VoltarAsync"/> e uma nova
/// <see cref="AbrirAsync"/> cancelam uma abertura em andamento (o viewer aborta e o documento nao fica pendurado).
/// Posicoes que o viewer ainda mande depois de voltar sao descartadas.
/// </para>
/// </summary>
public sealed partial class LeitorViewModel : ObservableObject, IAsyncDisposable
{
    private readonly IAbrirLivroParaLeitura _abrir;
    private readonly ISalvarPosicao _salvar;
    private readonly IAlternarMarcador _alternar;
    private readonly IExcluirMarcador _excluir;
    private readonly IJanelaDoLeitor _janela;
    private readonly IShell _shell;
    private readonly TimeProvider _tempo;
    private readonly ILoggerFactory _fabricaDeLog;
    private readonly OpcoesDoGravadorDePosicao? _opcoesDoGravador;
    private readonly ColaboradoresDoLeitor _colaboradores;
    private readonly ILogger<LeitorViewModel> _log;

    private readonly object _trava = new();
    private readonly SemaphoreSlim _fila = new(1, 1);
    private CancellationTokenSource? _aberturaEmCurso;
    private IViewerDoLeitor? _viewer;
    private GravadorDePosicao? _gravador;
    private LivroId? _livroAtual;
    private bool _documentoNoViewer;
    private bool _descartado;

    [ObservableProperty]
    private EstadoDoLeitor _estado = EstadoDoLeitor.Ocioso;

    [ObservableProperty]
    private string? _titulo;

    [ObservableProperty]
    private string? _autor;

    /// <summary>
    /// O PDF e so imagem (digitalizado, <c>SituacaoTexto.SemCamadaDeTexto</c>): o painel nao mostra Destaques e explica por que (FLUXO
    /// <c>leitor-sem-texto</c>). Marcadores e notas de pagina continuam valendo. Preenchido na abertura (E4-3, ligacao minima da tela).
    /// </summary>
    [ObservableProperty]
    private bool _pdfSemTexto;

    [ObservableProperty]
    private string? _textoDeAbertura;

    [ObservableProperty]
    private int _totalPaginas;

    [ObservableProperty]
    private int _paginaAtual;

    [ObservableProperty]
    private ZoomDoViewer _zoomAtual = ZoomDoViewer.AjustarALargura;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MensagemDoErro), nameof(CodigoDoErro))]
    private Erro? _erro;

    /// <summary>
    /// O que a tela de erro mostra (E3-5): estado, título, corpo, botões, Detalhes. Nulo fora do estado <see cref="EstadoDoLeitor.Erro"/>.
    /// Pode ser substituída enquanto o erro está na tela (a posição gravada de "Reabrir na p. N" chega depois da queda).
    /// </summary>
    [ObservableProperty]
    private ApresentacaoDoErro? _apresentacaoDoErro;

    public LeitorViewModel(
        IAbrirLivroParaLeitura abrir,
        ISalvarPosicao salvar,
        IAlternarMarcador alternar,
        IExcluirMarcador excluir,
        IJanelaDoLeitor janela,
        IShell shell,
        TimeProvider tempo,
        ILoggerFactory fabricaDeLog,
        OpcoesDoGravadorDePosicao? opcoesDoGravador = null,
        ColaboradoresDoLeitor? colaboradores = null)
    {
        _abrir = abrir ?? throw new ArgumentNullException(nameof(abrir));
        _salvar = salvar ?? throw new ArgumentNullException(nameof(salvar));
        _alternar = alternar ?? throw new ArgumentNullException(nameof(alternar));
        _excluir = excluir ?? throw new ArgumentNullException(nameof(excluir));
        _janela = janela ?? throw new ArgumentNullException(nameof(janela));
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _tempo = tempo ?? throw new ArgumentNullException(nameof(tempo));
        _fabricaDeLog = fabricaDeLog ?? throw new ArgumentNullException(nameof(fabricaDeLog));
        _opcoesDoGravador = opcoesDoGravador;
        _colaboradores = colaboradores ?? new ColaboradoresDoLeitor();
        _log = fabricaDeLog.CreateLogger<LeitorViewModel>();
        Marcadores = new ReadOnlyObservableCollection<MarcadorDoPainel>(_marcadores);
        MarcadoresForaDoLivro = new ReadOnlyObservableCollection<MarcadorDoPainel>(_foraDoLivro);
        Resultados = new ReadOnlyObservableCollection<ResultadoDoPainel>(_resultados);
        InicializarNotas();
        if (_colaboradores.Estante is { } estante)
        {
            estante.BloqueioMudou += AoMudarOBloqueio;
        }
    }

    /// <summary>
    /// Uma tecla do app que o viewer capturou e este ViewModel nao trata (tudo menos Esc e Alt+Seta esquerda, que voltam).
    /// Ctrl+D (marcador), Ctrl++, Ctrl+-, Ctrl+0 (zoom) e Ctrl+G (<see cref="IrParaPaginaSolicitada"/>) o ViewModel trata. Ctrl+F, F9 etc. a tela ouve daqui.
    /// </summary>
    public event EventHandler<string>? AtalhoPressionado;

    /// <summary>
    /// Ordem do Esc (FLUXO 6: gaveta antes de voltar). A tela registra aqui o que o Esc que vem do viewer deve tentar ANTES de voltar
    /// (fechar a gaveta do painel); devolve <c>true</c> se tratou e entao o Leitor nao volta. Nulo = Esc volta direto.
    /// O Esc com o foco no WPF passa pelo mesmo caminho na tela (um dono por atalho).
    /// </summary>
    public Func<bool>? AntesDeVoltarPorEsc { get; set; }

    /// <summary>
    /// Texto TECNICO do erro (catalogo <c>CodigosDeErro</c>, sem caminho): so para log e teste. A tela mostra <see cref="ApresentacaoDoErro"/>,
    /// nunca esta mensagem.
    /// </summary>
    public string? MensagemDoErro => Erro?.Mensagem;

    /// <summary>Codigo estavel do erro (<c>arquivo_ausente</c>, <c>leitor_pdf_protegido_por_senha</c>, <c>viewer_caiu</c>...).</summary>
    public string? CodigoDoErro => Erro?.Codigo.Valor;

    /// <summary>O livro desta sessao (aberta, abrindo ou com erro), para a tela e para "Tentar de novo".</summary>
    public LivroId? LivroAtual
    {
        get
        {
            lock (_trava)
            {
                return _livroAtual;
            }
        }
    }

    // ---------- abrir ----------

    /// <summary>
    /// Abre o livro para leitura: mostra o Leitor, carrega livro e posicao salva, abre o PDF no viewer na pagina, fracao e zoom
    /// salvos e registra a abertura (<c>last_read_at</c>, para o Continuar). Se ja ha um livro aberto, grava a posicao dele e o fecha antes.
    /// Falhas viram <see cref="Estado"/> = <see cref="EstadoDoLeitor.Erro"/> (nao lancam). Cancelar (o token, <see cref="VoltarAsync"/>
    /// ou outra abertura) deixa o leitor ocioso, sem erro.
    /// </summary>
    public async Task AbrirAsync(LivroId id, CancellationToken ct = default)
    {
        CancellationTokenSource minha;
        lock (_trava)
        {
            ObjectDisposedException.ThrowIf(_descartado, this);
            _aberturaEmCurso?.Cancel();
            minha = _aberturaEmCurso = CancellationTokenSource.CreateLinkedTokenSource(ct);
        }

        await _fila.WaitAsync(CancellationToken.None).ConfigureAwait(true);
        try
        {
            if (minha.IsCancellationRequested)
            {
                return; // outra abertura ou o Voltar passou na frente enquanto esta esperava a vez
            }

            if (!await PodeSairSemPerderNotaAsync().ConfigureAwait(true))
            {
                return; // abrir outro livro (ou reabrir este) tambem nao descarta texto de nota que nao foi gravado, copiado nem descartado (E7-5, A-06)
            }

            await EncerrarSessaoAsync().ConfigureAwait(true);
            await AbrirNaFilaAsync(id, minha.Token).ConfigureAwait(true);
        }
        finally
        {
            lock (_trava)
            {
                if (ReferenceEquals(_aberturaEmCurso, minha))
                {
                    _aberturaEmCurso = null;
                }
            }

            minha.Dispose();
            _fila.Release();
        }
    }

    private async Task AbrirNaFilaAsync(LivroId id, CancellationToken ct)
    {
        lock (_trava)
        {
            _livroAtual = id;
        }

        Limpar();
        Estado = EstadoDoLeitor.Abrindo;
        _shell.MostrarLeitor();
        try
        {
            var sessao = await _abrir.ExecutarAsync(id, ct).ConfigureAwait(true);
            if (sessao.Falhou)
            {
                await FalharComIdentificacaoAsync(id, sessao.Erro, ct).ConfigureAwait(true);
                return;
            }

            var livro = sessao.Valor;
            AplicarMarcas(livro.Marcas);
            Titulo = livro.Livro.Titulo;
            Autor = livro.Livro.Autor;
            PdfSemTexto = livro.Livro.SituacaoTexto == SituacaoTexto.SemCamadaDeTexto;
            ConfigurarABuscaDoLivro(livro.Livro.SituacaoTexto); // E5-4: campo desabilitado com o motivo (A-07), se o livro nao tem busca
            _nomeDoArquivo = IdentificacaoDoLivro.NomeDoPdf(livro.CaminhoRelativo);
            _caminhoRelativoDoLivro = livro.CaminhoRelativo;
            _paginaGravadaNoBanco = livro.PosicaoSalva?.Pagina.Valor;
            TotalPaginas = livro.Livro.TotalPaginas;
            var ponto = livro.PontoDeAbertura;
            PaginaAtual = ponto.Pagina.Valor;
            ZoomAtual = ParaZoomDoViewer(ponto.Zoom);
            TextoDeAbertura = !livro.ReabreDeOndeParou
                ? TextosDoPainel.AbrindoDoInicio // livro nunca aberto (LEITOR-ERROS 5)
                : ponto.Pagina.Valor > 1 ? $"Abrindo na p. {ponto.Pagina.Valor}" : "Abrindo";

            var obtido = await _janela.ObterViewerAsync(ct).ConfigureAwait(true);
            if (obtido.Falhou)
            {
                Falhar(obtido.Erro);
                return;
            }

            var viewer = obtido.Valor;
            Anexar(viewer);

            // O gravador existe antes do abrir: a posicao restaurada que o viewer confirmar entra no mesmo debounce.
            var gravador = new GravadorDePosicao(_salvar, id, _tempo, _fabricaDeLog.CreateLogger<GravadorDePosicao>(), _opcoesDoGravador);
            lock (_trava)
            {
                _gravador = gravador;
            }

            _documentoNoViewer = true; // dai em diante o viewer pode ter algo aberto, ate este leitor mandar fechar
            var aberto = await viewer.AbrirAsync(new PedidoDeAbertura(livro.CaminhoRelativo, ponto.Pagina.Valor, ponto.Fracao, ParaZoomDoViewer(ponto.Zoom), Titulo: livro.Livro.Titulo), ct).ConfigureAwait(true);
            if (aberto.Falhou)
            {
                await DescartarGravadorAsync().ConfigureAwait(true);
                Falhar(aberto.Erro);
                return;
            }

            TotalPaginas = aberto.Valor.TotalPaginas;
            Estado = EstadoDoLeitor.Lendo;
            CriarGravadorDeNota(id);
            IniciarAConferenciaDoArquivo(id); // E7-5: DEPOIS de o viewer abrir o documento, em segundo plano; nunca atrasa a leitura
            if (livro.Livro.SituacaoTexto == SituacaoTexto.ExtracaoFalhou)
            {
                _ = LerACausaDaFalhaAsync(id); // a dica diz POR QUE a leitura do texto falhou; so o indice sabe
            }

            await CarregarNotasAsync(id, ct).ConfigureAwait(true);
            await CarregarDestaquesAsync(id, viewer, ct).ConfigureAwait(true);

            // A abertura conta como leitura: grava ja a posicao de partida (cria a linha de um livro novo e atualiza
            // last_read_at), para o Continuar apontar para ele mesmo que a pessoa volte sem rolar.
            gravador.Registrar(ponto);
            var gravou = await gravador.DescarregarAsync(CancellationToken.None).ConfigureAwait(true);
            if (gravou.Falhou)
            {
                _log.LogWarning("Leitor: a abertura do livro {LivroId} nao foi registrada ({Codigo}).", id, gravou.Erro.Codigo);
            }
        }
        catch (OperationCanceledException)
        {
            // Voltar ou outra abertura cancelou: o controlador do viewer ja abortou o que tinha comecado.
            await DescartarGravadorAsync().ConfigureAwait(true);
            Estado = EstadoDoLeitor.Ocioso;
        }
    }

    /// <summary>"Tentar de novo" da tela de erro: reabre o mesmo livro (da posicao ja gravada) num viewer novo se o anterior caiu.</summary>
    [RelayCommand]
    public async Task TentarDeNovoAsync()
    {
        if (LivroAtual is { } id)
        {
            await AbrirAsync(id).ConfigureAwait(true);
        }
    }

    // ---------- voltar e encerrar ----------

    /// <summary>
    /// Volta para a Estante: grava a posicao pendente, fecha o documento no viewer (destroy) e so entao chama
    /// <see cref="IShell.MostrarEstante"/>. Nunca prende a pessoa: se o banco ou o viewer falharem, o motivo vai para o log e a volta acontece.
    /// Cancela uma abertura em andamento. Vale tambem no estado de erro.
    /// </summary>
    [RelayCommand]
    public Task VoltarAsync() => VoltarSeguroAsync();

    /// <summary>
    /// O <see cref="VoltarAsync"/>, dizendo se saiu. Falso quando a saida foi RECUSADA porque uma nota tem texto que nao foi gravado, copiado nem descartado (E7-5, A-06): o aviso
    /// esta na tela e a pessoa continua no livro, mesmo que insista. Quem faz outra coisa depois de voltar (importar, restaurar) so segue se devolver verdadeiro.
    /// </summary>
    internal async Task<bool> VoltarSeguroAsync()
    {
        lock (_trava)
        {
            if (_descartado)
            {
                return false;
            }

            _aberturaEmCurso?.Cancel();
        }

        if (!await PodeSairSemPerderNotaAsync().ConfigureAwait(true))
        {
            return false;
        }

        await _fila.WaitAsync(CancellationToken.None).ConfigureAwait(true);
        try
        {
            await EncerrarSessaoAsync().ConfigureAwait(true);
            _shell.MostrarEstante();
            return true;
        }
        finally
        {
            _fila.Release();
        }
    }

    /// <summary>
    /// Para o fechamento da janela: grava a posicao pendente e fecha o documento, sem trocar de tela. Depois disto a janela pode
    /// descartar o viewer. Pode ser chamado mais de uma vez.
    /// </summary>
    public async Task EncerrarAsync()
    {
        lock (_trava)
        {
            _aberturaEmCurso?.Cancel();
        }

        await _fila.WaitAsync(CancellationToken.None).ConfigureAwait(true);
        try
        {
            await EncerrarSessaoAsync().ConfigureAwait(true);
        }
        finally
        {
            _fila.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await EncerrarAsync().ConfigureAwait(true);
        lock (_trava)
        {
            _descartado = true;
        }

        PararDeOuvirAReindexacao();
        Desanexar();
    }

    /// <summary>
    /// Ordem fixa: parar de aceitar posicoes, GRAVAR o que esta pendente, FECHAR o documento (destroy) e, com o Leitor ocioso, o
    /// chamador decide a tela. Gravar vem antes de fechar: o dado do usuario nao depende do viewer. Sem sessao nao faz nada.
    /// </summary>
    private async Task EncerrarSessaoAsync()
    {
        var viewer = _documentoNoViewer ? _viewer : null;
        if (viewer is null && Volatile.Read(ref _gravador) is null && Estado == EstadoDoLeitor.Ocioso)
        {
            return;
        }

        await EncerrarNotasAsync().ConfigureAwait(true);
        Estado = EstadoDoLeitor.Fechando;
        await DescartarGravadorAsync().ConfigureAwait(true);
        if (viewer is not null)
        {
            _documentoNoViewer = false;
            try
            {
                var fechou = await viewer.FecharAsync().ConfigureAwait(true);
                if (fechou.Falhou)
                {
                    _log.LogInformation("Leitor: o viewer nao fechou o documento ({Codigo}); a janela cria outro na proxima abertura.", fechou.Erro.Codigo);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
            {
                _log.LogWarning(e, "Leitor: erro ao fechar o documento no viewer.");
            }
        }

        Limpar();
        Estado = EstadoDoLeitor.Ocioso;
    }

    private async Task DescartarGravadorAsync()
    {
        GravadorDePosicao? gravador;
        lock (_trava)
        {
            gravador = _gravador;
            _gravador = null; // dai em diante as posicoes do viewer sao descartadas
        }

        if (gravador is null)
        {
            return;
        }

        try
        {
            var gravou = await gravador.DescarregarAsync(CancellationToken.None).ConfigureAwait(true);
            if (gravou.Falhou)
            {
                _log.LogWarning("Leitor: a posicao nao foi gravada ao sair ({Codigo}).", gravou.Erro.Codigo);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao gravar a posicao ao sair.");
        }
        finally
        {
            await gravador.DisposeAsync().ConfigureAwait(true);
        }
    }

    // ---------- comandos de navegacao (barra do leitor) ----------

    /// <summary>Vai a uma pagina (Ctrl+G, campo de pagina). Fora do estado Lendo ou com pagina invalida nao faz nada.</summary>
    public async Task IrParaPaginaAsync(int pagina, double? fracao = null)
    {
        if (Estado == EstadoDoLeitor.Lendo && _viewer is { } viewer && pagina >= 1 && pagina <= TotalPaginas)
        {
            await ComandoDoViewerAsync(viewer.IrParaPaginaAsync(pagina, fracao)).ConfigureAwait(true);
        }
    }

    /// <summary>Muda o zoom (50% a 400% ou ajustar). Fora do estado Lendo nao faz nada. Os passos do teclado passam por aqui.</summary>
    public async Task DefinirZoomAsync(ZoomDoViewer zoom)
    {
        if (Estado == EstadoDoLeitor.Lendo && _viewer is { } viewer)
        {
            _fatorPretendido = zoom.Modo == ModoDeZoomDoViewer.Fator ? zoom.Valor : null;
            var resultado = await viewer.DefinirZoomAsync(zoom).ConfigureAwait(true);
            if (resultado.Falhou)
            {
                _fatorPretendido = null; // o viewer nao aceitou: os proximos passos partem do que ele informar
                _log.LogWarning("Leitor: o viewer recusou o comando ({Codigo}).", resultado.Erro.Codigo);
            }
        }
    }

    private async Task ComandoDoViewerAsync(Task<Resultado> comando)
    {
        var resultado = await comando.ConfigureAwait(true);
        if (resultado.Falhou)
        {
            _log.LogWarning("Leitor: o viewer recusou o comando ({Codigo}).", resultado.Erro.Codigo);
        }
    }

    // ---------- eventos do viewer ----------

    private void Anexar(IViewerDoLeitor viewer)
    {
        if (ReferenceEquals(_viewer, viewer))
        {
            return;
        }

        Desanexar();
        _viewer = viewer;
        viewer.AoMudarPosicao += AoMudarPosicao;
        viewer.AoRestaurarPosicao += AoRestaurarPosicao;
        viewer.AoPressionarAtalho += AoPressionarAtalho;
        viewer.AoMudarSelecao += AoMudarSelecao;
        viewer.AoAcionarSelecao += AoAcionarSelecao;
        viewer.AoClicarDestaque += AoClicarDestaque;
        viewer.AoClicarPino += AoClicarPino;
        viewer.AoFalhar += AoFalharOViewer;
        viewer.AoMarcarOcorrencia += AoMarcarOcorrencia;
        viewer.AoPedirMenuDaPagina += AoPedirMenuDaPagina;
    }

    private void Desanexar()
    {
        if (_viewer is not { } viewer)
        {
            return;
        }

        viewer.AoMudarPosicao -= AoMudarPosicao;
        viewer.AoRestaurarPosicao -= AoRestaurarPosicao;
        viewer.AoPressionarAtalho -= AoPressionarAtalho;
        viewer.AoMudarSelecao -= AoMudarSelecao;
        viewer.AoAcionarSelecao -= AoAcionarSelecao;
        viewer.AoClicarDestaque -= AoClicarDestaque;
        viewer.AoClicarPino -= AoClicarPino;
        viewer.AoFalhar -= AoFalharOViewer;
        viewer.AoMarcarOcorrencia -= AoMarcarOcorrencia;
        viewer.AoPedirMenuDaPagina -= AoPedirMenuDaPagina;
        _viewer = null;
    }

    private void AoMudarPosicao(PosicaoMudou posicao) => RegistrarPosicao(posicao.Pagina, posicao.Fracao, posicao.Zoom);

    private void AoRestaurarPosicao(PosicaoRestaurada posicao) => RegistrarPosicao(posicao.Pagina, posicao.Fracao, posicao.Zoom);

    private void RegistrarPosicao(int pagina, double fracao, ZoomDoViewer zoom)
    {
        GravadorDePosicao? gravador;
        lock (_trava)
        {
            gravador = _gravador;
        }

        if (gravador is null || Estado is not (EstadoDoLeitor.Abrindo or EstadoDoLeitor.Lendo))
        {
            return; // depois de voltar (ou antes de abrir): descartada
        }

        PontoDeLeitura ponto;
        try
        {
            ponto = new PontoDeLeitura(new NumeroPagina(pagina), fracao, ParaModoZoom(zoom));
        }
        catch (ArgumentOutOfRangeException)
        {
            _log.LogWarning("Leitor: posicao fora da faixa recebida do viewer; descartada.");
            return;
        }

        PaginaAtual = pagina;
        ZoomAtual = zoom;
        gravador.Registrar(ponto);
    }

    private void AoPressionarAtalho(string combinacao)
    {
        if (combinacao == "Escape" && AntesDeVoltarPorEsc?.Invoke() == true)
        {
            return;
        }

        if (combinacao == "Escape" && _notas.Any(n => n.PedindoExclusao))
        {
            ManterNota(); // Esc na pergunta "Excluir esta nota?" mantem a nota
            return;
        }

        if (combinacao == "Escape" && _notas.Any(n => n.PedindoDescarte))
        {
            ManterTexto(); // Esc na pergunta "Descartar o texto que nao foi salvo?" mantem o texto
            return;
        }

        if (combinacao == "Escape" && TemSelecao)
        {
            _ = LimparSelecaoAsync(); // Esc primeiro tira a selecao (e a barra); so o proximo Esc volta
            return;
        }

        if (combinacao == "Escape" && BuscaAtiva)
        {
            LimparBusca(); // E5-4: o primeiro Esc limpa a busca (contornos, tiques, Resultados); so o seguinte volta a Estante
            return;
        }

        if (combinacao is "Escape" or "Alt+ArrowLeft")
        {
            _ = VoltarComSegurancaAsync();
            return;
        }

        if (combinacao == "Ctrl+H")
        {
            _ = DestacarSelecaoCommand.ExecuteAsync(null);
            return;
        }

        if (combinacao == "Ctrl+J")
        {
            if (PodeAnotarASelecao)
            {
                _ = AnotarComSegurancaAsync(SelecaoAtual, exigirVigente: true);
            }

            return;
        }

        if (combinacao == "Ctrl+D")
        {
            _ = AlternarMarcadorComSegurancaAsync();
            return;
        }

        if (combinacao == "Ctrl+O")
        {
            // Com o foco no viewer a tecla nao chega ao WPF (verificado no E3-5): vem pelo protocolo e faz o mesmo que o KeyBinding da tela.
            _ = AbrirSeletorDeImportacaoCommand.ExecuteAsync(null);
            return;
        }

        if (TentarAtalhoDeNavegacao(combinacao))
        {
            return;
        }

        AtalhoPressionado?.Invoke(this, combinacao);
    }

    private async Task VoltarComSegurancaAsync()
    {
        try
        {
            await VoltarAsync().ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao voltar.");
        }
    }

    private async Task AlternarMarcadorComSegurancaAsync()
    {
        try
        {
            await AlternarMarcadorAsync().ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao alternar o marcador.");
        }
    }

    /// <summary>O processo do WebView2 caiu com o livro aberto: guarda a posicao e mostra o erro (E3-5 desenha a tela; aqui so o estado).</summary>
    private void AoFalharOViewer(Erro erro)
    {
        if (Estado != EstadoDoLeitor.Lendo)
        {
            return; // durante a abertura o proprio AbrirAsync devolve a falha; nos demais estados nao ha o que mostrar
        }

        Falhar(erro);
        GravadorDePosicao? gravador;
        lock (_trava)
        {
            gravador = _gravador;
        }

        if (gravador is not null)
        {
            _ = DescarregarEmSegundoPlanoAsync(gravador);
        }
    }

    private async Task DescarregarEmSegundoPlanoAsync(GravadorDePosicao gravador)
    {
        try
        {
            var gravou = await gravador.DescarregarAsync(CancellationToken.None).ConfigureAwait(true);
            if (gravou.Falhou)
            {
                _log.LogWarning("Leitor: a posicao nao foi gravada depois da queda do viewer ({Codigo}).", gravou.Erro.Codigo);
            }

            // T-2: "Reabrir na p. N" mostra a ultima posicao GRAVADA DE FATO; se a gravacao falhou, vale a que ja estava no banco.
            if (Estado == EstadoDoLeitor.Erro && ReferenceEquals(Volatile.Read(ref _gravador), gravador))
            {
                PublicarApresentacaoDoErro();
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro ao gravar a posicao depois da queda do viewer.");
        }
    }

    // ---------- estado ----------

    private void Falhar(Erro erro)
    {
        if (erro.Codigo.Equals(CodigosDeErro.Leitor.ViewerCaiu) && LivroAtual is { } livro)
        {
            _quedasPorLivro[livro] = _quedasPorLivro.GetValueOrDefault(livro) + 1; // T-3: por livro, em memoria, zera ao fechar o app
        }

        CancelarAConferenciaDoArquivo(); // a faixa de arquivo alterado nunca convive com o erro de tela cheia
        Erro = erro;
        PublicarApresentacaoDoErro(); // antes do Estado: quem reage ao Erro ja encontra o texto pronto
        Estado = EstadoDoLeitor.Erro;
        _log.LogWarning("Leitor: a abertura terminou em erro ({Codigo}).", erro.Codigo);
    }

    private void Limpar()
    {
        CancelarAConferenciaDoArquivo();
        Erro = null;
        ApresentacaoDoErro = null;
        LimparDadosDoErro();
        Titulo = null;
        Autor = null;
        PdfSemTexto = false;
        TextoDeAbertura = null;
        TotalPaginas = 0;
        PaginaAtual = 0;
        ZoomAtual = ZoomDoViewer.AjustarALargura;
        SelecaoAtual = SelecaoDoLeitor.Vazia;
        LimparDestaques();
        LimparNotas();
        DescartarABuscaDoLivro();
        _fatorPretendido = null;
        ErroDaPaginaDigitada = null;
        LimparMarcadores();
        LimparACapa();
    }

    // ---------- conversao viewer <-> dominio ----------

    /// <summary>
    /// "Ajustar a largura" e "ajustar a pagina" gravam NULL (o DATA-MODEL so conhece "ajustar"; a UI do G3 so tem um); fator vira o fator,
    /// preso a 0,5..4,0 (o viewer arredonda e pode mandar 0,4999).
    /// </summary>
    internal static ModoZoom ParaModoZoom(ZoomDoViewer zoom) =>
        zoom is { Modo: ModoDeZoomDoViewer.Fator, Valor: { } fator } && double.IsFinite(fator)
            ? ModoZoom.ComFator(Math.Clamp(fator, ModoZoom.FatorMinimo, ModoZoom.FatorMaximo))
            : ModoZoom.Ajustar;

    internal static ZoomDoViewer ParaZoomDoViewer(ModoZoom zoom) =>
        zoom.Fator is { } fator ? ZoomDoViewer.ComFator(fator) : ZoomDoViewer.AjustarALargura;
}
