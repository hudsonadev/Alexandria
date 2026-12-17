using System.Collections.ObjectModel;
using System.ComponentModel;
using Alexandria.Application.Capas;
using Alexandria.Application.Catalogo;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Desktop.Servicos;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Estante;

/// <summary>Qual das telas da Estante aparece (FLUXO, secao 3).</summary>
public enum ModoDaTela
{
    /// <summary>Abrindo a biblioteca (so a marca na barra).</summary>
    Carregando,

    /// <summary>A leitura do banco falhou na primeira carga (estado nao desenhado no G3).</summary>
    ErroDeCarga,

    /// <summary>Biblioteca sem livros: area de soltar arquivos e Importar PDF (estante-vazia).</summary>
    Vazia,

    /// <summary>Grade de capas, com a faixa Continuar quando ha livro aberto; tambem a busca com resultados.</summary>
    Lista,

    /// <summary>Texto na busca e nenhum livro casou (estante-busca-vazia).</summary>
    BuscaSemResultado,
}

/// <summary>
/// ViewModel da Estante (E2-6b): lista, busca, ordenacao, importacao, edicao e remocao. Usa so os contratos de
/// Alexandria.Application.Catalogo. Todo estado e alterado na thread da interface; o que e demorado roda em segundo plano e
/// volta pelo <see cref="IDespachanteDaUi"/>. Abrir um livro so dispara <see cref="AbrirLivroSolicitado"/> (o Leitor e do E3).
/// </summary>
public sealed partial class EstanteViewModel : ObservableObject, IDisposable
{
    /// <summary>Espera entre a ultima tecla e a consulta da busca.</summary>
    public static readonly TimeSpan AtrasoDaBusca = TimeSpan.FromMilliseconds(250);

    /// <summary>"Abrindo a biblioteca…" so aparece depois disto: numa carga rapida a tela nao pisca (ESTANTE-MADEIRA.md secao 7).</summary>
    public static readonly TimeSpan AtrasoDoCarregando = TimeSpan.FromMilliseconds(300);

    private const string MensagemInesperada = "O detalhe técnico foi gravado no registro (log).";

    private readonly IConsultarEstante _consultar;
    private readonly IPrevisaoRemocao _previsao;
    private readonly IRemoverLivro _remover;
    private readonly IEditarMetadados _editar;
    private readonly IImportarLivros _importar;
    private readonly IDespachanteDaUi _ui;
    private readonly ISeletorDeArquivos _seletor;
    private readonly IExploradorDeArquivos _explorador;
    private readonly TimeProvider _relogio;
    private readonly ILogger<EstanteViewModel> _log;
    private readonly GerenteDeCapas? _capas;
    private readonly IObterCapaDoLivro? _obterCapa;
    private readonly IDefinirCapaDoLivro? _definirCapa;
    private readonly IMiniaturasDaEdicao? _miniaturas;
    private (LivroId Id, EscolhaDaCapa Escolha, bool PdfAusente, bool PdfAlterado)? _chaveDoContinuar;

    private CancellationTokenSource? _consultaCts;
    private CancellationTokenSource? _buscaCts;
    private int _versaoDaConsulta;
    private ITimer? _temporizadorDoCarregando;
    private bool _passouOAtrasoDoCarregando;
    private bool _carregou;
    private bool _liberado;

    [ObservableProperty]
    private ModoDaTela _modo = ModoDaTela.Carregando;

    [ObservableProperty]
    private FaixaContinuarViewModel? _continuar;

    [ObservableProperty]
    private string _cabecalhoDaLista = string.Empty;

    [ObservableProperty]
    private string _textoDeBusca = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RotuloDaOrdenacao))]
    private OpcaoDeOrdenacao _ordenacao = OpcaoDeOrdenacao.LidosRecentemente;

    [ObservableProperty]
    private int _totalNaBiblioteca;

    [ObservableProperty]
    private bool _emBusca;

    [ObservableProperty]
    private string _textoDaBuscaSemResultado = string.Empty;

    public EstanteViewModel(
        IConsultarEstante consultar,
        IPrevisaoRemocao previsao,
        IRemoverLivro remover,
        IEditarMetadados editar,
        IImportarLivros importar,
        IDespachanteDaUi ui,
        ISeletorDeArquivos seletor,
        IExploradorDeArquivos explorador,
        TimeProvider relogio,
        ILogger<EstanteViewModel> log,
        IServicoDeCapas? capas = null,
        IObterCapaDoLivro? obterCapa = null,
        IDefinirCapaDoLivro? definirCapa = null,
        IMiniaturasDaEdicao? miniaturas = null)
    {
        _consultar = consultar ?? throw new ArgumentNullException(nameof(consultar));
        _previsao = previsao ?? throw new ArgumentNullException(nameof(previsao));
        _remover = remover ?? throw new ArgumentNullException(nameof(remover));
        _editar = editar ?? throw new ArgumentNullException(nameof(editar));
        _importar = importar ?? throw new ArgumentNullException(nameof(importar));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _seletor = seletor ?? throw new ArgumentNullException(nameof(seletor));
        _explorador = explorador ?? throw new ArgumentNullException(nameof(explorador));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _capas = capas is null ? null : new GerenteDeCapas(capas, ui, log);
        _obterCapa = obterCapa;
        _definirCapa = definirCapa;
        _miniaturas = miniaturas;

        Avisos = new AvisosViewModel(relogio, ui);
        Dialogos = new FilaDeDialogos();
        Dialogos.PropertyChanged += AoMudarODialogo;
        IniciarAtrasoDoCarregando();
    }

    public ObservableCollection<LivroItemViewModel> Livros { get; } = [];

    public AvisosViewModel Avisos { get; }

    public FilaDeDialogos Dialogos { get; }

    /// <summary>A capa da faixa Continuar (altura 144, largura 86 a 113; desenhada 100). A faixa mostra a imagem quando ha.</summary>
    public CapaVisivel CapaDoContinuar { get; } = new(LugarDaCapa.Continuar);

    /// <summary>O gerente das capas (para os testes esperarem os pedidos); nulo sem <see cref="IServicoDeCapas"/>.</summary>
    internal GerenteDeCapas? GerenteDeCapas => _capas;

    public IReadOnlyList<OpcaoDeOrdenacao> OpcoesDeOrdenacao => OpcaoDeOrdenacao.Todas;

    public string RotuloDaOrdenacao => $"Ordenar: {Ordenacao.Rotulo}";

    /// <summary>Mensagem da tela de erro de carga (na primeira leitura do banco).</summary>
    public string MensagemDeErroDeCarga { get; private set; } = string.Empty;

    public bool MostrarCarregando => Modo == ModoDaTela.Carregando && _passouOAtrasoDoCarregando;

    public bool MostrarErroDeCarga => Modo == ModoDaTela.ErroDeCarga;

    public bool MostrarVazia => Modo == ModoDaTela.Vazia;

    public bool MostrarGrade => Modo == ModoDaTela.Lista;

    public bool MostrarBuscaSemResultado => Modo == ModoDaTela.BuscaSemResultado;

    /// <summary>Busca, ordenacao e Importar PDF aparecem na barra (na estante vazia so ficam a marca e o alvo de soltar).</summary>
    public bool MostrarControlesDaBarra => Modo is ModoDaTela.Lista or ModoDaTela.BuscaSemResultado;

    /// <summary>A faixa Continuar: so na lista sem busca e com algum livro ja aberto.</summary>
    public bool MostrarFaixaContinuar => Modo == ModoDaTela.Lista && Continuar is not null;

    public bool TemTextoDeBusca => !string.IsNullOrEmpty(TextoDeBusca);

    /// <summary>"Abrir livro" (clique ou Enter) nao tem destino ainda: o Leitor liga este evento no E3.</summary>
    public event EventHandler<LivroId>? AbrirLivroSolicitado;

    /// <summary>Ctrl+F: a tela leva o foco ao campo de busca.</summary>
    public event EventHandler? FocoNaBuscaSolicitado;

    /// <summary>Um livro citado num aviso deve ficar a vista (rolar e receber o foco).</summary>
    public event EventHandler<LivroId>? FocoNoLivroSolicitado;

    /// <summary>Leva a capa do livro a vista e o foco a ela (volta do Leitor: o foco volta ao livro que acabou de ser lido).</summary>
    internal void FocarLivro(LivroId id) => FocoNoLivroSolicitado?.Invoke(this, id);

    /// <summary>Primeira carga (abrir o app) e "Tentar de novo" da tela de erro.</summary>
    [RelayCommand]
    public async Task CarregarAsync()
    {
        if (Modo == ModoDaTela.ErroDeCarga)
        {
            Modo = ModoDaTela.Carregando; // "Tentar de novo": a tela de erro sai e o atraso de 300 ms recomeca
        }

        await ComSegurancaAsync(RecarregarAsync).ConfigureAwait(true);
    }

    [RelayCommand]
    private void FocarBusca() => FocoNaBuscaSolicitado?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void LimparBusca() => TextoDeBusca = string.Empty;

    [RelayCommand]
    private void DefinirOrdenacao(OpcaoDeOrdenacao? opcao)
    {
        if (opcao is null || opcao == Ordenacao)
        {
            return;
        }

        Ordenacao = opcao;
        _ = ComSegurancaAsync(RecarregarAsync);
    }

    [RelayCommand]
    private void AbrirContinuar()
    {
        if (Continuar is { } faixa)
        {
            AbrirLivroSolicitado?.Invoke(this, faixa.Id);
        }
    }

    [RelayCommand]
    private void AbrirLivro(LivroItemViewModel? item)
    {
        if (item is { EhLivro: true, Id: { } id })
        {
            AbrirLivroSolicitado?.Invoke(this, id);
        }
    }

    partial void OnTextoDeBuscaChanged(string value)
    {
        OnPropertyChanged(nameof(TemTextoDeBusca));
        AgendarBusca();
    }

    partial void OnModoChanged(ModoDaTela value)
    {
        if (value == ModoDaTela.Carregando)
        {
            IniciarAtrasoDoCarregando();
        }
        else
        {
            ParaAtrasoDoCarregando();
        }

        OnPropertyChanged(nameof(MostrarCarregando));
        OnPropertyChanged(nameof(MostrarErroDeCarga));
        OnPropertyChanged(nameof(MostrarVazia));
        OnPropertyChanged(nameof(MostrarGrade));
        OnPropertyChanged(nameof(MostrarBuscaSemResultado));
        OnPropertyChanged(nameof(MostrarControlesDaBarra));
        OnPropertyChanged(nameof(MostrarFaixaContinuar));
    }

    private void IniciarAtrasoDoCarregando()
    {
        ParaAtrasoDoCarregando();
        _temporizadorDoCarregando = _relogio.CreateTimer(
            _ => _ui.Postar(() =>
            {
                if (Modo != ModoDaTela.Carregando || _liberado)
                {
                    return;
                }

                _passouOAtrasoDoCarregando = true;
                OnPropertyChanged(nameof(MostrarCarregando));
            }),
            null,
            AtrasoDoCarregando,
            Timeout.InfiniteTimeSpan);
    }

    private void ParaAtrasoDoCarregando()
    {
        _temporizadorDoCarregando?.Dispose();
        _temporizadorDoCarregando = null;
        _passouOAtrasoDoCarregando = false;
    }

    partial void OnContinuarChanged(FaixaContinuarViewModel? value) => OnPropertyChanged(nameof(MostrarFaixaContinuar));

    private void AoMudarODialogo(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilaDeDialogos.TemDialogo))
        {
            ImportarCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Executa o fluxo; falha inesperada vira log e aviso, nunca uma excecao solta no Dispatcher.</summary>
    private async Task ComSegurancaAsync(Func<Task> fluxo)
    {
        try
        {
            await fluxo().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Substituido por uma consulta mais nova ou encerramento: nada a mostrar.
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Estante: erro inesperado.");
            Avisos.Publicar(new AvisoViewModel("Algo deu errado", MensagemInesperada, IconeDoAviso.Nenhum, ehErro: true, ficaAteFechar: true));
        }
    }

    private static Task<T> EmSegundoPlano<T>(Func<Task<T>> trabalho) => Task.Run(trabalho);

    // Consulta e lista ---------------------------------------------------------------------------------------------------

    /// <summary>Le o estado da biblioteca (busca e ordenacao atuais) e o aplica. A consulta mais nova vence.</summary>
    internal async Task RecarregarAsync()
    {
        var versao = Interlocked.Increment(ref _versaoDaConsulta);
        _consultaCts?.Cancel();
        var cts = _consultaCts = new CancellationTokenSource();
        var consulta = new ConsultaLivros { Texto = TextoDeBusca, Campo = Ordenacao.Campo, Direcao = Ordenacao.Direcao };

        Resultado<EstadoDaEstante> resultado;
        try
        {
            resultado = await EmSegundoPlano(() => _consultar.ExecutarAsync(consulta, cts.Token)).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Estante: a consulta da lista falhou de forma inesperada.");
            if (versao == _versaoDaConsulta)
            {
                MostrarFalhaDeLeitura();
            }

            return;
        }

        if (versao != _versaoDaConsulta)
        {
            return;
        }

        if (resultado.Falhou)
        {
            _log.LogWarning("Estante: a leitura da biblioteca falhou ({Codigo}).", resultado.Erro.Codigo.Valor);
            MostrarFalhaDeLeitura();
            return;
        }

        Aplicar(resultado.Valor);
    }

    private void MostrarFalhaDeLeitura()
    {
        if (!_carregou)
        {
            MensagemDeErroDeCarga = "Nada foi alterado.";
            OnPropertyChanged(nameof(MensagemDeErroDeCarga));
            Modo = ModoDaTela.ErroDeCarga;
            return;
        }

        Avisos.Publicar(new AvisoViewModel("Não deu para atualizar a lista", "Nada foi alterado. Tente de novo.", IconeDoAviso.Nenhum, ehErro: true, podeFechar: true));
    }

    private void Aplicar(EstadoDaEstante estado)
    {
        _carregou = true;
        TotalNaBiblioteca = estado.TotalNaBiblioteca;
        EmBusca = estado.Buscando;
        SincronizarLivros(estado.Livros);

        var agora = _relogio.GetUtcNow();
        var faixa = FaixaContinuarViewModel.De(estado.Continuar, agora, _relogio.LocalTimeZone);
        if (!Equals(Continuar, faixa))
        {
            Continuar = faixa;
        }

        PedirCapaDoContinuar(estado.Continuar);

        var texto = TextoDeBusca.Trim();
        CabecalhoDaLista = estado.Buscando
            ? estado.TotalCorrespondente == 0
                ? string.Empty
                : $"{FormatadorDeTextos.Plural(estado.TotalCorrespondente, "livro", "livros")} com “{texto}” no título ou autor"
            : FormatadorDeTextos.Plural(estado.TotalNaBiblioteca, "livro", "livros");
        TextoDaBuscaSemResultado = $"Nenhum livro com “{texto}” no título ou autor.";

        _faseDaConsulta = estado.EstanteVazia ? ModoDaTela.Vazia : estado.BuscaSemResultado ? ModoDaTela.BuscaSemResultado : ModoDaTela.Lista;
        ReaplicarPendentes();
        RecalcularModo();
    }

    private ModoDaTela _faseDaConsulta = ModoDaTela.Carregando;

    private void RecalcularModo()
    {
        // Importando numa biblioteca vazia: ja ha capas na fila, entao mostra a grade em vez do alvo de soltar.
        Modo = _faseDaConsulta == ModoDaTela.Vazia && _pendentes.Count > 0 ? ModoDaTela.Lista : _faseDaConsulta;
    }

    /// <summary>Poe a lista nova no lugar, mexendo so no que mudou: a grade mantem foco e rolagem entre recargas.</summary>
    private void SincronizarLivros(IReadOnlyList<LivroResumo> novos)
    {
        var ids = novos.Select(l => l.Id).ToHashSet();
        for (var i = Livros.Count - 1; i >= 0; i--)
        {
            if (Livros[i].Id is { } id && !ids.Contains(id))
            {
                _capas?.Esquecer(Livros[i].Capa);
                Livros.RemoveAt(i);
            }
        }

        for (var posicao = 0; posicao < novos.Count; posicao++)
        {
            var resumo = novos[posicao];
            var existente = -1;
            for (var j = posicao; j < Livros.Count; j++)
            {
                if (Livros[j].Id == resumo.Id)
                {
                    existente = j;
                    break;
                }
            }

            if (existente < 0)
            {
                var novo = NovoItem(resumo);
                Livros.Insert(posicao, novo);
                PedirCapaSeMudou(novo, resumo);
                continue;
            }

            if (existente != posicao)
            {
                Livros.Move(existente, posicao);
            }

            Livros[posicao].Atualizar(resumo);
            PedirCapaSeMudou(Livros[posicao], resumo);
        }
    }

    /// <summary>Pede a imagem da capa na primeira vez e quando muda o que a decide (escolha, PDF ausente ou alterado); titulo, autor e progresso nao refazem a imagem.</summary>
    private void PedirCapaSeMudou(LivroItemViewModel item, LivroResumo resumo)
    {
        if (_capas is not null && item.AtualizarChaveDaCapa(resumo))
        {
            _capas.Pedir(resumo.Id, item.Capa, resumo.Capa.Modo != ModoDaCapa.Desenhada);
        }
    }

    private void PedirCapaDoContinuar(LivroResumo? livro)
    {
        if (_capas is null)
        {
            return;
        }

        if (livro is null)
        {
            _chaveDoContinuar = null;
            _capas.Esquecer(CapaDoContinuar);
            CapaDoContinuar.Limpar();
            return;
        }

        var chave = (livro.Id, livro.Capa, livro.PdfAusente, livro.PdfAlterado);
        if (_chaveDoContinuar == chave)
        {
            return;
        }

        if (_chaveDoContinuar is not { } anterior || anterior.Id != livro.Id)
        {
            CapaDoContinuar.Limpar(); // outro livro: nunca a imagem do anterior enquanto a nova chega
        }

        _chaveDoContinuar = chave;
        _capas.Pedir(livro.Id, CapaDoContinuar, livro.Capa.Modo != ModoDaCapa.Desenhada);
    }

    /// <summary>
    /// A escolha da capa de um livro mudou fora da Estante (menu da pagina no Leitor): recarrega a lista, e a lista pede a imagem nova (a chave da capa mudou).
    /// </summary>
    internal void AoMudarACapa(LivroId id)
    {
        _ = id;
        _ = ComSegurancaAsync(RecarregarAsync);
    }

    private LivroItemViewModel NovoItem(LivroResumo resumo)
    {
        var item = LivroItemViewModel.DoLivro(resumo, entrouAgora: ImportacaoEmAndamento);
        item.MotivoDoBloqueio = MotivoDoBloqueioDosLivros;
        item.AoAbrir = i => AbrirLivroCommand.Execute(i);
        item.AoEditar = i => EditarLivroCommand.Execute(i);
        item.AoRemover = i => RemoverLivroCommand.Execute(i);
        return item;
    }

    // Busca ----------------------------------------------------------------------------------------------------------------

    private Task _buscaPendente = Task.CompletedTask;

    /// <summary>Termina quando a ultima busca agendada foi aplicada (ou substituida). Para testes e para a tela.</summary>
    internal Task AguardarBuscaAsync() => _buscaPendente;

    private void AgendarBusca()
    {
        _buscaCts?.Cancel();
        if (!_carregou)
        {
            return;
        }

        var cts = _buscaCts = new CancellationTokenSource();
        _buscaPendente = string.IsNullOrEmpty(TextoDeBusca)
            ? ComSegurancaAsync(RecarregarAsync)
            : BuscarDepoisDoAtrasoAsync(cts.Token);
    }

    private async Task BuscarDepoisDoAtrasoAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(AtrasoDaBusca, _relogio, ct).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await ComSegurancaAsync(RecarregarAsync).ConfigureAwait(true);
    }

    public void Dispose()
    {
        if (_liberado)
        {
            return;
        }

        _liberado = true;
        _buscaCts?.Cancel();
        _consultaCts?.Cancel();
        _importacaoCts?.Cancel();
        _capas?.Dispose();
        ParaAtrasoDoCarregando();
        Avisos.Limpar();
        Dialogos.PropertyChanged -= AoMudarODialogo;
    }
}
