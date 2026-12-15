using System.Collections.ObjectModel;
using Alexandria.Application.Busca;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>Em que ponto esta a busca no livro (campo e aba Resultados). <see cref="Aguardando"/>: ha texto digitado, mas ainda sem busca (ultimo termo curto, antes do Enter).</summary>
public enum FaseDaBusca
{
    Inativa,
    Aguardando,
    ComResultados,
    SemResultado,
    ConsultaVazia,
    BancoIndisponivel,
}

/// <summary>
/// Busca no livro dentro do Leitor (E5-4 parte 2; <c>design/alexandria/busca-no-leitor/BUSCA-NO-LEITOR.md</c>, decisoes DEC-042 e DEC-043). Sem tipos WPF.
/// <para>
/// Fluxo: <see cref="TextoDaBusca"/> (o campo) muda, 250 ms depois da ultima tecla a busca corre (so se o ultimo termo tem 3 letras ou ha mais de um termo; o
/// ultimo termo vai como prefixo, tambem no Enter); cada nova busca cancela a anterior. O resultado enche <see cref="Resultados"/> (200 no maximo, DEC-042), a contagem
/// do campo, os tiques da regua e os contornos no viewer. <see cref="ConfirmarBuscaAsync"/> (Enter) vai a primeira ocorrencia a partir da pagina atual;
/// <see cref="ProximaOcorrenciaAsync"/> e <see cref="OcorrenciaAnteriorAsync"/> andam em roda. <see cref="LimparBusca"/> e o primeiro Esc. A busca nunca bloqueia a
/// interface (roda em <c>Task.Run</c>) e e descartada ao trocar de livro ou fechar.
/// </para>
/// <para>O texto e o painel sao a AUTORIDADE da contagem (R-11): o viewer so responde se achou a atual na pagina (<c>AoMarcarOcorrencia</c>); se nao achou, nada some nem pula.</para>
/// </summary>
public sealed partial class LeitorViewModel
{
    private string _textoDaBusca = string.Empty;
    private CancellationTokenSource? _buscaEmCurso;
    private long _geracaoDaBusca;
    private ITimer? _tempoDoAtraso;
    private ITimer? _tempoDoBuscando;
    private ITimer? _tempoDoAnuncio;
    private ResultadoBusca? _resultadoDaBusca;
    private string _textoDoResultado = string.Empty;
    private IReadOnlyList<int> _paginasDaBusca = [];
    private readonly ObservableCollection<ResultadoDoPainel> _resultados = [];
    private ResultadoDoPainel? _itemAtual;

    /// <summary>O id do ultimo <c>definirOcorrencias</c> com ocorrencia atual mandado ao viewer; so o <c>ocorrenciaMarcada</c> com este mesmo id vale (R1).</summary>
    private string? _idDaMarcaPedida;
    private bool _resumoPendente;
    private bool _prazoDoResumoVenceu;
    private bool _faixaDispensada;
    private bool _buscaDemorando;
    private FaseDaBusca _faseDaBusca;
    private MotivoSemBusca _motivoSemBusca;
    private CausaDoIndice _causaDoIndiceDaBusca;
    private int? _ordemAtual;
    private string? _anuncioDaBusca;
    private string? _anuncioUrgenteDaBusca;
    private Task _ultimaBusca = Task.CompletedTask;

    /// <summary>O servico que este livro esta ouvindo (so enquanto o campo esta desabilitado por "nao preparada" ou "nao deu para preparar"); nulo = nao ouve.</summary>
    private IObservarReindexacao? _reindexacaoOuvida;

    /// <summary>A fila ja chegou a refazer o indice DESTE livro: o proximo relato de outro livro (ou o fim da fila) diz que ele terminou.</summary>
    private bool _reindexandoEsteLivro;

    private long _geracaoDaReleitura;

    /// <summary>Ctrl+F (do viewer ou do <c>KeyBinding</c>): a tela leva o foco ao campo (e abre a dica se a busca esta indisponivel).</summary>
    public event EventHandler? BuscaSolicitada;

    /// <summary>Uma busca terminou e a aba Resultados deve ficar a frente (a tela escolhe a aba; a gaveta NAO abre sozinha).</summary>
    public event EventHandler? ResultadosChegaram;

    // ---------- estado exposto a tela ----------

    /// <summary>O que esta digitado no campo "Buscar neste livro" (a tela liga em duas vias). Mudar agenda a busca (250 ms); vazio sai da busca.</summary>
    public string TextoDaBusca
    {
        get => _textoDaBusca;
        set
        {
            value ??= string.Empty;
            if (value == _textoDaBusca)
            {
                return;
            }

            _textoDaBusca = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BuscaAtiva));
            AoMudarOTextoDaBusca();
        }
    }

    /// <summary>Ha texto (que nao so espacos) no campo: o primeiro Esc limpa a busca; so o seguinte volta a Estante.</summary>
    public bool BuscaAtiva => !string.IsNullOrWhiteSpace(_textoDaBusca);

    public FaseDaBusca FaseDaBusca
    {
        get => _faseDaBusca;
        private set => SetProperty(ref _faseDaBusca, value);
    }

    /// <summary>A busca passou de 300 ms: "Buscando..." no lugar da contagem (so entao; abaixo disso nao ha indicador).</summary>
    public bool BuscaDemorando
    {
        get => _buscaDemorando;
        private set => SetProperty(ref _buscaDemorando, value);
    }

    /// <summary>Por que o campo esta desabilitado (A-07). <see cref="MotivoSemBusca.Nenhum"/> = busca disponivel.</summary>
    public MotivoSemBusca MotivoSemBusca
    {
        get => _motivoSemBusca;
        private set => SetProperty(ref _motivoSemBusca, value);
    }

    /// <summary>A causa da falha de leitura (so com <see cref="MotivoSemBusca.FalhouAoPreparar"/>): escolhe a frase da dica.</summary>
    public CausaDoIndice CausaDoIndiceDaBusca
    {
        get => _causaDoIndiceDaBusca;
        private set => SetProperty(ref _causaDoIndiceDaBusca, value);
    }

    /// <summary>O "3" de "3 de 7"; nulo antes do primeiro Enter ("23 neste livro").</summary>
    public int? OrdemAtual
    {
        get => _ordemAtual;
        private set => SetProperty(ref _ordemAtual, value);
    }

    /// <summary>As linhas da aba Resultados (no maximo 200, <see cref="IBuscarNoLivro.LimiteDaListaDoLeitor"/>).</summary>
    public ReadOnlyObservableCollection<ResultadoDoPainel> Resultados { get; private set; } = null!;

    /// <summary>O resultado da ultima busca aplicada (para a tela e os testes); nulo sem busca.</summary>
    public ResultadoBusca? ResultadoDaBusca => _resultadoDaBusca;

    /// <summary>Anuncio para leitor de tela (Polite; cada atribuicao notifica, mesmo com o mesmo texto).</summary>
    public string? AnuncioDaBusca
    {
        get => _anuncioDaBusca;
        private set
        {
            _anuncioDaBusca = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Anuncio Assertive (so o banco indisponivel: "Nao deu para buscar agora").</summary>
    public string? AnuncioUrgenteDaBusca
    {
        get => _anuncioUrgenteDaBusca;
        private set
        {
            _anuncioUrgenteDaBusca = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Quando a busca em curso termina (ou ja terminou). Os testes e o Enter esperam por ela.</summary>
    public Task AguardarBuscaAsync() => _ultimaBusca;

    // ---------- campo ----------

    /// <summary>A busca pode correr agora: livro aberto, indice com texto e o caso de uso ligado.</summary>
    private bool PodeBuscar => Estado == EstadoDoLeitor.Lendo && MotivoSemBusca == MotivoSemBusca.Nenhum && _colaboradores.Busca is not null && LivroAtual is not null;

    /// <summary>O campo existe mas nao deixa digitar (focavel, somente leitura).</summary>
    public bool CampoDeBuscaSomenteLeitura => MotivoSemBusca != MotivoSemBusca.Nenhum;

    /// <summary>O texto que ocupa o campo desabilitado ("Busca ainda nao preparada"...); o placeholder quando disponivel.</summary>
    public string TextoDoCampoDeBusca => TextosDeBusca.TextoDoCampoDesabilitado(MotivoSemBusca);

    /// <summary>Os paragrafos da dica do campo desabilitado (Popup).</summary>
    public IReadOnlyList<ParagrafoDaDica> DicaDoCampoDesabilitado => TextosDeBusca.DicaDoCampoDesabilitado(MotivoSemBusca, CausaDoIndiceDaBusca);

    /// <summary>"Buscar neste livro" ou "Buscar neste livro, indisponivel".</summary>
    public string NomeDoCampoDeBusca => MotivoSemBusca == MotivoSemBusca.Nenhum ? TextosDeBusca.NomeDoCampo : TextosDeBusca.NomeDoCampoIndisponivel;

    /// <summary>"Enter: proxima. Shift+Enter: anterior. Esc: limpar" ou, desabilitado, o texto da dica.</summary>
    public string AjudaDoCampoDeBusca => MotivoSemBusca == MotivoSemBusca.Nenhum
        ? TextosDeBusca.AjudaDoCampo
        : TextosDeBusca.DicaEmTexto(MotivoSemBusca, CausaDoIndiceDaBusca);

    // ---------- contagem dentro do campo ----------

    /// <summary>Contagem curta: "23", "3 de 7", "Nenhuma ocorrencia", "Buscando...", "Falhou" ou vazio.</summary>
    public string TextoDaContagemCurta => MontarAContagem(larga: false);

    /// <summary>Contagem da barra larga (&gt;= 1200): acrescenta "neste livro" quando N &lt; 1.000.</summary>
    public string TextoDaContagemLonga => MontarAContagem(larga: true);

    public TomDaContagem TomDaContagem => BuscaDemorando || FaseDaBusca == FaseDaBusca.SemResultado
        ? TomDaContagem.Suave
        : FaseDaBusca == FaseDaBusca.BancoIndisponivel ? TomDaContagem.Erro : TomDaContagem.Normal;

    private string MontarAContagem(bool larga)
    {
        if (BuscaDemorando)
        {
            return TextosDeBusca.Buscando;
        }

        return FaseDaBusca switch
        {
            FaseDaBusca.ComResultados when _resultadoDaBusca is { } r => TextosDeBusca.Contagem(r.TotalOcorrencias, OrdemAtual, larga),
            FaseDaBusca.SemResultado => TextosDeBusca.SemOcorrencia,
            FaseDaBusca.BancoIndisponivel => TextosDeBusca.Falhou,
            _ => string.Empty,
        };
    }

    /// <summary>As setas ↑ ↓ so existem quando ha ao menos uma ocorrencia (e nao ha "Buscando...").</summary>
    public bool SetasVisiveis => FaseDaBusca == FaseDaBusca.ComResultados && !BuscaDemorando;

    // ---------- painel: aba Resultados ----------

    /// <summary>A aba Resultados existe (ha um resultado aplicado, mesmo sem ocorrencia ou com erro). Sem ela o painel mostra so Marcadores/Destaques/Notas.</summary>
    public bool ResultadosDisponiveis => FaseDaBusca is FaseDaBusca.ComResultados or FaseDaBusca.SemResultado or FaseDaBusca.ConsultaVazia or FaseDaBusca.BancoIndisponivel;

    /// <summary>"Resultados 7" (com ponto de milhar); sem numero no banco indisponivel.</summary>
    public string RotuloDaAbaDeResultados => FaseDaBusca switch
    {
        FaseDaBusca.ComResultados or FaseDaBusca.SemResultado when _resultadoDaBusca is { } r => TextosDeBusca.RotuloDaAbaDeResultados(r.TotalOcorrencias),
        FaseDaBusca.ConsultaVazia => TextosDeBusca.RotuloDaAbaDeResultados(0),
        _ => TextosDeBusca.RotuloDaAbaDeResultados(null),
    };

    public string? LinhaDaConsultaTruncada => ResultadosDisponiveis && _resultadoDaBusca?.ConsultaTruncada == true ? TextosDeBusca.ConsultaTruncada : null;

    /// <summary>"23 ocorrencias em 19 paginas. Enter leva a primeira a partir desta pagina." (so antes do primeiro Enter).</summary>
    public string? LinhaAntesDoEnter => FaseDaBusca == FaseDaBusca.ComResultados && OrdemAtual is null && _resultadoDaBusca is { } r
        ? TextosDeBusca.AntesDoEnter(r.TotalOcorrencias, r.TotalPaginas)
        : null;

    /// <summary>"Mostrando as primeiras 200 de 14.922 ocorrencias (em 338 paginas)." (lista cortada).</summary>
    public string? LinhaDoTopoTruncada => FaseDaBusca == FaseDaBusca.ComResultados && _resultadoDaBusca is { Truncado: true } r
        ? TextosDeBusca.ListaTruncadaNoTopo(r.Ocorrencias.Count, r.TotalOcorrencias, r.TotalPaginas)
        : null;

    /// <summary>Fim da lista cortada: o alcance das setas e o que fazer (linha 1) e o conselho (linha 2, <see cref="TextosDeBusca.FimDaListaTruncadaApoio"/>).</summary>
    public string? FimDaListaTruncada => FaseDaBusca == FaseDaBusca.ComResultados && _resultadoDaBusca is { Truncado: true, Ocorrencias.Count: > 0 } r
        ? TextosDeBusca.FimDaListaTruncada(r.Ocorrencias.Count, r.Ocorrencias[^1].Pagina)
        : null;

    public string? ApoioDoFimDaListaTruncada => FimDaListaTruncada is null ? null : TextosDeBusca.FimDaListaTruncadaApoio;

    /// <summary>"18 das 340 paginas deste livro nao tem texto..." (so apos uma busca concluida, DEC-043).</summary>
    public string? LinhaDePaginasSemTexto => FaseDaBusca is FaseDaBusca.ComResultados or FaseDaBusca.SemResultado && _resultadoDaBusca?.Texto is { EhParcial: true } t
        ? TextosDeBusca.PaginasSemTexto(t.PaginasSemTexto, t.TotalPaginas)
        : null;

    /// <summary>"Nenhuma ocorrencia de “virtudes” neste livro." (13 marmore).</summary>
    public string? FraseDoSemResultado => FaseDaBusca == FaseDaBusca.SemResultado ? TextosDeBusca.NenhumaOcorrenciaDe(TextoParaDizer(_textoDoResultado)) : null;

    /// <summary>
    /// O texto que a busca de fato usou (nao o do campo, que pode ja ter mudado), sem os espacos das pontas e cortado no limite do construtor de consulta
    /// (<see cref="IConstrutorDeConsultaFts.TamanhoMaximoDoTexto"/>, o mesmo do campo): uma colagem enorme nao vira uma frase enorme. Sem reticencias: o texto do desenho e exato.
    /// </summary>
    internal static string TextoParaDizer(string textoDaBusca)
    {
        var aparado = textoDaBusca.AsSpan().Trim();
        var limite = IConstrutorDeConsultaFts.TamanhoMaximoDoTexto;
        if (aparado.Length > limite)
        {
            aparado = aparado[..(char.IsHighSurrogate(aparado[limite - 1]) ? limite - 1 : limite)].TrimEnd();
        }

        return aparado.ToString();
    }

    /// <summary>A dica unica do sem resultado, pela forma da consulta (uma palavra, varias, frase entre aspas).</summary>
    public string? DicaDoSemResultado => FaseDaBusca == FaseDaBusca.SemResultado && _resultadoDaBusca is { } r
        ? TextosDeBusca.DicaDoSemResultado(FormaDaConsultaDigitada(), r.Termos.Count > 0 ? r.Termos[0] : null)
        : null;

    public string? TextoDaConsultaVazia => FaseDaBusca == FaseDaBusca.ConsultaVazia ? TextosDeBusca.ConsultaVazia : null;

    /// <summary>O painel mostra o "Nao deu para buscar agora" com "Tentar de novo".</summary>
    public bool MostrarBancoIndisponivel => FaseDaBusca == FaseDaBusca.BancoIndisponivel;

    /// <summary>O aviso da faixa acima da regua (a tela so a mostra com o painel fechado): R-11 (filete tinta3) ou banco (terracota). Some ao ir a outra ocorrencia ou no X.</summary>
    public AvisoDaBusca? AvisoDaBusca
    {
        get
        {
            if (_faixaDispensada)
            {
                return null;
            }

            if (FaseDaBusca == FaseDaBusca.BancoIndisponivel)
            {
                return new AvisoDaBusca(TextosDeBusca.BancoFaixaOQueHouve, TextosDeBusca.BancoFaixaConsequencia, Neutro: false, TextosDeBusca.BancoFaixaOQueHouve + " " + TextosDeBusca.BancoFaixaConsequencia);
            }

            if (_itemAtual is { NaoMostradaNaPagina: true } item)
            {
                var oQueHouve = TextosDeBusca.FaixaOcorrenciaOQueHouve(item.Ordem, item.Pagina);
                return new AvisoDaBusca(oQueHouve, TextosDeBusca.OcorrenciaNaoMostrada, Neutro: true, oQueHouve + " " + TextosDeBusca.OcorrenciaNaoMostrada);
            }

            return null;
        }
    }

    private FormaDaConsulta FormaDaConsultaDigitada()
    {
        if (_textoDoResultado.Count(c => c == '"') >= 2)
        {
            return FormaDaConsulta.FraseEntreAspas;
        }

        return _resultadoDaBusca is { Termos.Count: > 1 } ? FormaDaConsulta.VariasPalavras : FormaDaConsulta.UmaPalavra;
    }

    // ---------- comandos ----------

    /// <summary>Ctrl+F: foco no campo (a tela). So no estado Lendo.</summary>
    [RelayCommand(CanExecute = nameof(PodeNavegar))]
    public void PedirBusca()
    {
        if (PodeNavegar)
        {
            BuscaSolicitada?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool PodeAndarNaBusca() => SetasVisiveis;

    /// <summary>Seta ↓ e ↑ do teclado: proxima ocorrencia (volta ao comeco depois da ultima).</summary>
    [RelayCommand(CanExecute = nameof(PodeAndarNaBusca))]
    public Task ProximaOcorrenciaAsync() => AndarNaBuscaAsync(+1);

    /// <summary>Shift+Enter e ↑: ocorrencia anterior (volta ao fim antes da primeira).</summary>
    [RelayCommand(CanExecute = nameof(PodeAndarNaBusca))]
    public Task OcorrenciaAnteriorAsync() => AndarNaBuscaAsync(-1);

    /// <summary>Clique ou Enter num item da lista: vai a pagina e a ocorrencia; ela vira a atual.</summary>
    [RelayCommand]
    public async Task IrParaResultadoAsync(ResultadoDoPainel? item)
    {
        if (item is null || !PodeBuscar || FaseDaBusca != FaseDaBusca.ComResultados)
        {
            return;
        }

        var indice = _resultados.IndexOf(item);
        if (indice >= 0)
        {
            await IrParaOcorrenciaAsync(indice, voltou: false, passo: +1).ConfigureAwait(true);
        }
    }

    /// <summary>"Tentar de novo" do banco indisponivel (e o Enter no campo): refaz a busca com o mesmo texto.</summary>
    [RelayCommand]
    public Task TentarBuscarDeNovoAsync() => ConfirmarBuscaAsync();

    /// <summary>O X da faixa de aviso da busca: dispensa ate a proxima ocorrencia ou busca.</summary>
    [RelayCommand]
    public void DispensarAvisoDaBusca()
    {
        _faixaDispensada = true;
        NotificarEstadoDaBusca();
    }

    /// <summary>
    /// Enter no campo: busca ja (sem esperar o atraso; qualquer tamanho de termo) e vai a primeira ocorrencia a partir da pagina atual (a primeira do livro se nao houver depois).
    /// Com a busca ja feita para este texto, Enter e "proxima". No banco indisponivel, tenta de novo.
    /// </summary>
    public async Task ConfirmarBuscaAsync()
    {
        if (!PodeBuscar || !BuscaAtiva)
        {
            return;
        }

        CancelarOAtraso();
        _resumoPendente = false;
        if (!ResultadoEhDoTextoDoCampo())
        {
            // false = a busca foi cancelada, superada por outra ou descartada (trocou de livro, saiu da busca): este Enter nao anda por lista nenhuma.
            if (!await ExecutarABuscaAsync(automatica: false).ConfigureAwait(true))
            {
                return;
            }
        }

        // Entre o fim da busca e esta continuacao o texto pode ter mudado (a lista aplicada e a velha): so anda pela lista do texto que esta no campo.
        if (ResultadoEhDoTextoDoCampo())
        {
            await AndarNaBuscaAsync(+1).ConfigureAwait(true);
        }
    }

    /// <summary>Ha resultado com ocorrencias aplicado e ele e o do texto que esta no campo agora.</summary>
    private bool ResultadoEhDoTextoDoCampo() =>
        FaseDaBusca == FaseDaBusca.ComResultados && _resultadoDaBusca is not null && _textoDoResultado == _textoDaBusca;

    /// <summary>
    /// O primeiro Esc: limpa a busca (contornos, tiques e aba Resultados somem; o painel volta a Marcas e notas). Devolve <c>true</c> se havia busca
    /// (entao o Leitor nao volta a Estante); o Esc seguinte volta. Apagar o texto do campo faz o mesmo (sem mover o foco).
    /// </summary>
    public bool LimparBusca()
    {
        if (!BuscaAtiva)
        {
            return false;
        }

        EncerrarABusca(limparOTexto: true, limparOViewer: true);
        return true;
    }

    // ---------- digitar ----------

    private void AoMudarOTextoDaBusca()
    {
        CancelarOAtraso();
        CancelarABuscaEmCurso();
        if (!BuscaAtiva)
        {
            EncerrarABusca(limparOTexto: false, limparOViewer: true);
            return;
        }

        if (!PodeBuscar)
        {
            return;
        }

        _resumoPendente = true;
        _prazoDoResumoVenceu = false;
        _tempoDoAnuncio?.Dispose();
        _tempoDoAnuncio = _tempo.CreateTimer(_ => NaUi(AoVencerOPrazoDoAnuncio), null, _colaboradores.OpcoesDaBusca.PrazoDoAnuncio, Timeout.InfiniteTimeSpan);
        var texto = _textoDaBusca;
        _tempoDoAtraso = _tempo.CreateTimer(_ => NaUi(() => AoVencerOAtraso(texto)), null, _colaboradores.OpcoesDaBusca.AtrasoAoDigitar, Timeout.InfiniteTimeSpan);
    }

    private void AoVencerOAtraso(string textoQueAgendou)
    {
        if (!string.Equals(textoQueAgendou, _textoDaBusca, StringComparison.Ordinal) || !PodeBuscar)
        {
            return;
        }

        _ = ExecutarABuscaSeguraAsync(automatica: true);
    }

    private void AoVencerOPrazoDoAnuncio()
    {
        _prazoDoResumoVenceu = true;
        TentarAnunciarOResumo();
    }

    private async Task ExecutarABuscaSeguraAsync(bool automatica)
    {
        try
        {
            await ExecutarABuscaAsync(automatica).ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado na busca.");
        }
    }

    /// <summary>"23 neste livro" aparece ao digitar so se o ultimo termo tem 3 letras ou ha mais de um termo (ou nada a buscar, para dizer isso); o resto espera o Enter.</summary>
    private bool QualificaParaABuscaAoDigitar(string texto)
    {
        if (_colaboradores.ConstrutorDeConsulta is not { } construtor)
        {
            return true;
        }

        var consulta = construtor.Construir(texto, prefixoNoUltimoTermo: true);
        return consulta.EstaVazia || consulta.ComPrefixo || consulta.Termos.Count > 1 || (consulta.Termos.Count == 1 && consulta.Termos[0].Length >= IConstrutorDeConsultaFts.MenorTermoComPrefixo);
    }

    private Task<bool> ExecutarABuscaAsync(bool automatica)
    {
        var tarefa = ExecutarABuscaNaFilaAsync(automatica);
        _ultimaBusca = tarefa;
        return tarefa;
    }

    private async Task<bool> ExecutarABuscaNaFilaAsync(bool automatica)
    {
        if (!PodeBuscar || !BuscaAtiva || _colaboradores.Busca is not { } busca || LivroAtual is not { } livro)
        {
            return false;
        }

        var texto = _textoDaBusca;
        if (automatica && !QualificaParaABuscaAoDigitar(texto))
        {
            AguardarOEnter();
            return false;
        }

        CancelarABuscaEmCurso();
        var cts = new CancellationTokenSource();
        _buscaEmCurso = cts;
        var geracao = ++_geracaoDaBusca;
        ArmarOBuscando(geracao);
        ResultadoBusca resultado;
        try
        {
            // Fora da thread da interface: o trabalho e curto (ms), mas a UI nunca espera por ele.
            resultado = await Task.Run(() => busca.ExecutarAsync(livro, texto, IBuscarNoLivro.LimiteDaListaDoLeitor, cts.Token, prefixoNoUltimoTermo: true), cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: a busca falhou de forma inesperada.");
            resultado = ResultadoBusca.Indisponivel(consultaTruncada: false);
        }

        if (geracao != _geracaoDaBusca || cts.IsCancellationRequested || Estado != EstadoDoLeitor.Lendo)
        {
            return false;
        }

        DesarmarOBuscando();
        AplicarOResultado(resultado, texto);
        return true;
    }

    private void ArmarOBuscando(long geracao)
    {
        _tempoDoBuscando?.Dispose();
        _tempoDoBuscando = _tempo.CreateTimer(
            _ => NaUi(() =>
            {
                if (geracao == _geracaoDaBusca && _buscaEmCurso is { IsCancellationRequested: false })
                {
                    BuscaDemorando = true;
                    NotificarEstadoDaBusca();
                }
            }),
            null, _colaboradores.OpcoesDaBusca.PrazoParaDizerBuscando, Timeout.InfiniteTimeSpan);
    }

    private void DesarmarOBuscando()
    {
        _tempoDoBuscando?.Dispose();
        _tempoDoBuscando = null;
        BuscaDemorando = false;
    }

    private void CancelarOAtraso()
    {
        _tempoDoAtraso?.Dispose();
        _tempoDoAtraso = null;
    }

    private void CancelarABuscaEmCurso()
    {
        // Nao se descarta o CancellationTokenSource: a busca em voo ainda enxerga o token cancelado (so Cancel, nunca Dispose).
        _buscaEmCurso?.Cancel();
        _buscaEmCurso = null;
        _geracaoDaBusca++;
        if (BuscaDemorando)
        {
            DesarmarOBuscando();
            NotificarEstadoDaBusca();
        }
        else
        {
            _tempoDoBuscando?.Dispose();
            _tempoDoBuscando = null;
        }
    }

    /// <summary>Texto digitado, mas sem busca (ultimo termo curto, antes do Enter): nada de contagem nem contornos velhos.</summary>
    private void AguardarOEnter()
    {
        LimparOsResultados();
        FaseDaBusca = FaseDaBusca.Aguardando;
        _ = EnviarAoViewerAsync(v => v.LimparOcorrenciasAsync());
        NotificarEstadoDaBusca();
    }

    // ---------- resultado ----------

    private void AplicarOResultado(ResultadoBusca resultado, string texto)
    {
        switch (resultado.Estado)
        {
            case EstadoDaBusca.Concluida:
                AplicarOResultadoConcluido(resultado, texto);
                break;
            case EstadoDaBusca.ConsultaVazia:
                LimparOsResultados();
                _resultadoDaBusca = resultado;
                _textoDoResultado = texto;
                FaseDaBusca = FaseDaBusca.ConsultaVazia;
                _ = EnviarAoViewerAsync(v => v.LimparOcorrenciasAsync());
                break;
            case EstadoDaBusca.LivroSemBusca:
                AplicarLivroSemBusca(resultado);
                return;
            default:
                LimparOsResultados();
                _resultadoDaBusca = resultado;
                _textoDoResultado = texto;
                FaseDaBusca = FaseDaBusca.BancoIndisponivel;
                AnuncioUrgenteDaBusca = TextosDeBusca.AnuncioDoBanco;
                _ = EnviarAoViewerAsync(v => v.LimparOcorrenciasAsync());
                break;
        }

        NotificarEstadoDaBusca();
        ResultadosChegaram?.Invoke(this, EventArgs.Empty);
        TentarAnunciarOResumo();
    }

    private void AplicarOResultadoConcluido(ResultadoBusca resultado, string texto)
    {
        LimparOsResultados();
        _resultadoDaBusca = resultado;
        _textoDoResultado = texto;
        foreach (var ocorrencia in resultado.Ocorrencias)
        {
            _resultados.Add(new ResultadoDoPainel(ocorrencia, resultado.TotalOcorrencias));
        }

        _paginasDaBusca = [.. resultado.OcorrenciasPorPagina.Select(c => c.Pagina)];
        AtualizarDerivadosDaPagina(); // a regua ganha os tiques das paginas com ocorrencia (do livro inteiro)
        if (resultado.TotalOcorrencias > 0)
        {
            FaseDaBusca = FaseDaBusca.ComResultados;
            _ = EnviarAoViewerAsync(v => v.DefinirOcorrenciasAsync(resultado.Termos, resultado.PrefixoNoUltimoTermo));
        }
        else
        {
            FaseDaBusca = FaseDaBusca.SemResultado;
            _ = EnviarAoViewerAsync(v => v.LimparOcorrenciasAsync());
        }
    }

    private void AplicarLivroSemBusca(ResultadoBusca resultado)
    {
        var causa = resultado.CausaSemBusca;
        EncerrarABusca(limparOTexto: true, limparOViewer: true);
        switch (causa)
        {
            case CausaSemBusca.LivroNaoEncontrado:
                // O livro sumiu da biblioteca com o Leitor aberto: o erro aprovado (livro_nao_encontrado), nao um campo desabilitado.
                Falhar(CodigosDeErro.ErroPadrao(CodigosDeErro.Catalogo.LivroNaoEncontrado));
                return;
            case CausaSemBusca.SemCamadaDeTexto:
                MotivoSemBusca = MotivoSemBusca.Digitalizado;
                break;
            case CausaSemBusca.ExtracaoFalhou:
                MotivoSemBusca = MotivoSemBusca.FalhouAoPreparar;
                CausaDoIndiceDaBusca = resultado.CausaDoIndice;
                break;
            default:
                MotivoSemBusca = MotivoSemBusca.NaoPreparada;
                break;
        }

        NotificarEstadoDaBusca();
    }

    private void LimparOsResultados()
    {
        _resultados.Clear();
        _itemAtual = null;
        _idDaMarcaPedida = null;
        _resultadoDaBusca = null;
        _textoDoResultado = string.Empty;
        OrdemAtual = null;
        _faixaDispensada = false;
        if (_paginasDaBusca.Count > 0)
        {
            _paginasDaBusca = [];
            AtualizarDerivadosDaPagina();
        }
    }

    /// <summary>Sai da busca: cancela o que esta no ar, esvazia lista, tiques e contornos. <paramref name="limparOTexto"/> apaga o campo.</summary>
    private void EncerrarABusca(bool limparOTexto, bool limparOViewer)
    {
        CancelarOAtraso();
        CancelarABuscaEmCurso();
        _tempoDoAnuncio?.Dispose();
        _tempoDoAnuncio = null;
        _resumoPendente = false;
        if (limparOTexto && _textoDaBusca.Length > 0)
        {
            _textoDaBusca = string.Empty;
            OnPropertyChanged(nameof(TextoDaBusca));
            OnPropertyChanged(nameof(BuscaAtiva));
        }

        var tinha = FaseDaBusca != FaseDaBusca.Inativa || _resultados.Count > 0;
        LimparOsResultados();
        FaseDaBusca = FaseDaBusca.Inativa;
        if (limparOViewer && tinha)
        {
            _ = EnviarAoViewerAsync(v => v.LimparOcorrenciasAsync());
        }

        NotificarEstadoDaBusca();
    }

    /// <summary>Trocar de livro, fechar o Leitor ou erro: a busca e descartada (campo vazio ao reabrir). Nada e gravado e nada vai ao viewer (ele limpa ao abrir e fechar).</summary>
    private void DescartarABuscaDoLivro()
    {
        CancelarOAtraso();
        CancelarABuscaEmCurso();
        _tempoDoAnuncio?.Dispose();
        _tempoDoAnuncio = null;
        _resumoPendente = false;
        _textoDaBusca = string.Empty;
        _resultados.Clear();
        _itemAtual = null;
        _idDaMarcaPedida = null;
        _resultadoDaBusca = null;
        _textoDoResultado = string.Empty;
        _ordemAtual = null;
        _faseDaBusca = FaseDaBusca.Inativa;
        _faixaDispensada = false;
        _motivoSemBusca = MotivoSemBusca.Nenhum;
        _causaDoIndiceDaBusca = CausaDoIndice.Nenhuma;
        PararDeOuvirAReindexacao();
        _geracaoDaReleitura++; // uma releitura em voo nao pode mexer no livro seguinte
        _paginasDaBusca = [];
        OnPropertyChanged(nameof(TextoDaBusca));
        OnPropertyChanged(nameof(BuscaAtiva));
        NotificarEstadoDaBusca();
    }

    // ---------- navegar ----------

    private async Task AndarNaBuscaAsync(int passo)
    {
        if (!PodeBuscar || FaseDaBusca != FaseDaBusca.ComResultados || _resultados.Count == 0)
        {
            return;
        }

        var n = _resultados.Count;
        int indice;
        var voltou = false;
        if (OrdemAtual is { } atual)
        {
            indice = atual - 1 + passo;
            if (indice >= n)
            {
                indice = 0;
                voltou = n > 1;
            }
            else if (indice < 0)
            {
                indice = n - 1;
                voltou = n > 1;
            }
        }
        else
        {
            // Sem atual (so digitou): a primeira a partir da pagina atual (a anterior, para tras); sem nenhuma, volta ao comeco (ou ao fim).
            var pagina = PaginaAtual;
            if (passo > 0)
            {
                indice = _resultados.ToList().FindIndex(r => r.Pagina >= pagina);
                if (indice < 0)
                {
                    indice = 0;
                    voltou = true;
                }
            }
            else
            {
                indice = _resultados.ToList().FindLastIndex(r => r.Pagina < pagina);
                if (indice < 0)
                {
                    indice = n - 1;
                    voltou = true;
                }
            }
        }

        await IrParaOcorrenciaAsync(indice, voltou, passo).ConfigureAwait(true);
    }

    private async Task IrParaOcorrenciaAsync(int indice, bool voltou, int passo)
    {
        if (indice < 0 || indice >= _resultados.Count || _resultadoDaBusca is not { } resultado)
        {
            return;
        }

        _resumoPendente = false;
        var item = _resultados[indice];
        foreach (var outro in _resultados)
        {
            outro.EhAtual = ReferenceEquals(outro, item);
            outro.NaoMostradaNaPagina = false;
        }

        _itemAtual = item;
        _faixaDispensada = false;
        OrdemAtual = item.Ordem;
        AnuncioDaBusca = AnuncioDoMovimento(item, resultado, voltou, passo);
        NotificarEstadoDaBusca();
        var id = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"b{_geracaoDaBusca}-{item.Ordem}");
        _idDaMarcaPedida = id;
        await EnviarAoViewerAsync(v => v.DefinirOcorrenciasAsync(
            resultado.Termos, resultado.PrefixoNoUltimoTermo, new OcorrenciaAtual(item.Pagina, item.Ocorrencia.OrdemNaPagina), id)).ConfigureAwait(true);
    }

    private static string AnuncioDoMovimento(ResultadoDoPainel item, ResultadoBusca resultado, bool voltou, int passo)
    {
        if (!voltou)
        {
            return TextosDeBusca.AnuncioDaPosicao(item.Ordem, resultado.TotalOcorrencias, item.Pagina);
        }

        if (passo < 0)
        {
            return TextosDeBusca.AnuncioDaVoltaAoFim(item.Ordem, resultado.TotalOcorrencias, item.Pagina);
        }

        return resultado.Truncado
            ? TextosDeBusca.AnuncioDoFimDaListaTruncada
            : TextosDeBusca.AnuncioDaVoltaAoInicio(item.Ordem, resultado.TotalOcorrencias, item.Pagina);
    }

    /// <summary>O viewer respondeu se achou a ocorrencia atual na pagina (R-11). Nao achou: a contagem e o item ficam; so aparece o aviso.</summary>
    private void AoMarcarOcorrencia(OcorrenciaMarcada evento)
    {
        // O id (b{geracao}-{ordem}) e o do ultimo comando mandado: um evento atrasado de outra busca ou de outra ocorrencia, mesmo com a mesma pagina e ordem na pagina, nao vale.
        if (_itemAtual is not { } item || evento.Id is null || evento.Id != _idDaMarcaPedida
            || item.Pagina != evento.Pagina || item.Ocorrencia.OrdemNaPagina != evento.OrdemNaPagina)
        {
            return;
        }

        if (evento.Achada)
        {
            return;
        }

        item.NaoMostradaNaPagina = true;
        AnuncioDaBusca = TextosDeBusca.AnuncioDaNaoContornada(item.Ordem, item.Pagina);
        NotificarEstadoDaBusca();
    }

    // ---------- viewer e anuncios ----------

    private async Task EnviarAoViewerAsync(Func<IViewerDoLeitor, Task<Resultado>> comando)
    {
        if (!_documentoNoViewer || _viewer is not { } viewer)
        {
            return;
        }

        try
        {
            var resultado = await comando(viewer).ConfigureAwait(true);
            if (resultado.Falhou)
            {
                _log.LogWarning("Leitor: o viewer recusou o comando de busca ({Codigo}).", resultado.Erro.Codigo);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            _log.LogWarning(e, "Leitor: erro ao mandar a busca ao viewer.");
        }
    }

    /// <summary>"7 ocorrencias em 6 paginas" (700 ms sem digitar, depois de a busca terminar; um por busca, nada por tecla).</summary>
    private void TentarAnunciarOResumo()
    {
        if (!_resumoPendente || !_prazoDoResumoVenceu || _resultadoDaBusca is not { } r || _textoDoResultado != _textoDaBusca)
        {
            return;
        }

        if (FaseDaBusca == FaseDaBusca.ComResultados)
        {
            _resumoPendente = false;
            AnuncioDaBusca = TextosDeBusca.AnuncioDoResumo(r.TotalOcorrencias, r.TotalPaginas, r.Truncado, r.Ocorrencias.Count);
        }
        else if (FaseDaBusca == FaseDaBusca.SemResultado)
        {
            _resumoPendente = false;
            AnuncioDaBusca = TextosDeBusca.AnuncioDoSemResultado(TextoParaDizer(_textoDoResultado));
        }
    }

    // ---------- livro com ou sem busca ----------

    /// <summary>Na abertura: o campo ja nasce desabilitado com o motivo que a situacao do texto do livro conta (A-07). Falha de leitura pede a causa ao indice (leitura propria, sem busca).</summary>
    private void ConfigurarABuscaDoLivro(SituacaoTexto situacao)
    {
        MotivoSemBusca = MotivoDaSituacao(situacao);
        CausaDoIndiceDaBusca = CausaDoIndice.Nenhuma;
        NotificarEstadoDaBusca();
        OuvirAReindexacaoDoLivro();
    }

    private static MotivoSemBusca MotivoDaSituacao(SituacaoTexto situacao) => situacao switch
    {
        SituacaoTexto.SemCamadaDeTexto => MotivoSemBusca.Digitalizado,
        SituacaoTexto.NaoIndexado => MotivoSemBusca.NaoPreparada,
        SituacaoTexto.ExtracaoFalhou => MotivoSemBusca.FalhouAoPreparar,
        _ => MotivoSemBusca.Nenhum,
    };

    // ---------- atualizacao ao vivo (E5-5, A-07) ----------

    /// <summary>So um livro "nao preparado" ou "nao deu para preparar" pode ganhar a busca sozinho: so ele ouve a reindexacao em segundo plano.</summary>
    private void OuvirAReindexacaoDoLivro()
    {
        PararDeOuvirAReindexacao();
        if (_colaboradores.Reindexacao is not { } reindexacao || _colaboradores.Busca is null || LivroAtual is not { } id
            || MotivoSemBusca is not (MotivoSemBusca.NaoPreparada or MotivoSemBusca.FalhouAoPreparar))
        {
            return;
        }

        _reindexandoEsteLivro = reindexacao.Ultimo is { Fase: FaseDaReindexacao.Reindexando, LivroAtual: { } atual } && atual == id;
        _reindexacaoOuvida = reindexacao;
        reindexacao.ProgressoMudou += AoMudarAReindexacao;
    }

    /// <summary>Trocar de livro, fechar, erro ou o estado deixar de ser "sem busca": o servico vive o app inteiro, entao aqui nao fica assinatura pendurada.</summary>
    private void PararDeOuvirAReindexacao()
    {
        if (_reindexacaoOuvida is { } ouvida)
        {
            ouvida.ProgressoMudou -= AoMudarAReindexacao;
            _reindexacaoOuvida = null;
        }

        _reindexandoEsteLivro = false;
    }

    /// <summary>Dispara na thread da fila: volta para a da interface antes de tocar no estado.</summary>
    private void AoMudarAReindexacao(object? origem, ProgressoDaReindexacao progresso) => NaUi(() => TratarOProgressoDaReindexacao(progresso));

    private void TratarOProgressoDaReindexacao(ProgressoDaReindexacao progresso)
    {
        if (_reindexacaoOuvida is null || LivroAtual is not { } id || Estado != EstadoDoLeitor.Lendo)
        {
            return;
        }

        if (progresso.Fase == FaseDaReindexacao.Reindexando && progresso.LivroAtual == id)
        {
            _reindexandoEsteLivro = true; // a fila esta refazendo ESTE livro: ainda nao ha o que reler
            return;
        }

        var filaAcabou = progresso.Fase is FaseDaReindexacao.Concluida or FaseDaReindexacao.Cancelada;
        if (!_reindexandoEsteLivro && !filaAcabou)
        {
            return; // outro livro, ou a fila so procurando/esperando o backup, sem que este livro tenha passado por ela
        }

        _reindexandoEsteLivro = false;
        if (filaAcabou)
        {
            PararDeOuvirAReindexacao(); // uma tentativa por abertura: nao ha mais relato por vir; a releitura abaixo ainda corre
        }

        _ = ReleroOEstadoDoIndiceAsync(id);
    }

    /// <summary>
    /// Releitura da linha do indice (barata, sem busca-sonda) quando a fila terminou este livro: libera o campo (ou troca a dica) sem mexer em foco, texto digitado ou posicao de
    /// leitura. SILENCIOSA para o leitor de tela: o desenho aprovado (BUSCA-NO-LEITOR.md 7) nao define anuncio para "a busca ficou pronta".
    /// </summary>
    private async Task ReleroOEstadoDoIndiceAsync(LivroId id)
    {
        if (_colaboradores.Busca is not { } busca)
        {
            return;
        }

        var geracao = ++_geracaoDaReleitura;
        try
        {
            var lida = await Task.Run(() => busca.SituacaoDoTextoAsync(id, CancellationToken.None)).ConfigureAwait(true);
            if (lida is null || geracao != _geracaoDaReleitura || LivroAtual != id || Estado != EstadoDoLeitor.Lendo
                || MotivoSemBusca is not (MotivoSemBusca.NaoPreparada or MotivoSemBusca.FalhouAoPreparar))
            {
                return;
            }

            var motivo = MotivoDaSituacao(lida.Situacao);
            if (motivo == MotivoSemBusca && lida.Causa == CausaDoIndiceDaBusca)
            {
                return;
            }

            MotivoSemBusca = motivo;
            CausaDoIndiceDaBusca = lida.Causa;
            NotificarEstadoDaBusca();
            if (motivo is not (MotivoSemBusca.NaoPreparada or MotivoSemBusca.FalhouAoPreparar))
            {
                PararDeOuvirAReindexacao();
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogWarning(e, "Leitor: nao foi possivel reler o estado do indice do livro {LivroId}.", id);
        }
    }

    /// <summary>Descobre a causa de um livro com falha de leitura (so o indice sabe), por uma leitura propria e barata da linha do indice (E5-5; nao e uma busca). Sem alterar nada; falha silenciosa: a dica fica sem a linha da causa.</summary>
    private async Task LerACausaDaFalhaAsync(LivroId id)
    {
        if (_colaboradores.Busca is not { } busca)
        {
            return;
        }

        try
        {
            var causa = await Task.Run(() => busca.CausaDaFalhaDeLeituraAsync(id, CancellationToken.None)).ConfigureAwait(true);
            if (LivroAtual != id || Estado != EstadoDoLeitor.Lendo || causa == CausaDoIndice.Nenhuma)
            {
                return;
            }

            MotivoSemBusca = MotivoSemBusca.FalhouAoPreparar;
            CausaDoIndiceDaBusca = causa;
            NotificarEstadoDaBusca();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogWarning(e, "Leitor: nao foi possivel ler a causa da falha de leitura do texto.");
        }
    }

    private void NotificarEstadoDaBusca()
    {
        foreach (var nome in NomesDoEstadoDaBusca)
        {
            OnPropertyChanged(nome);
        }

        ProximaOcorrenciaCommand.NotifyCanExecuteChanged();
        OcorrenciaAnteriorCommand.NotifyCanExecuteChanged();
    }

    private static readonly string[] NomesDoEstadoDaBusca =
    [
        nameof(FaseDaBusca), nameof(BuscaDemorando), nameof(MotivoSemBusca), nameof(CausaDoIndiceDaBusca), nameof(OrdemAtual), nameof(ResultadoDaBusca),
        nameof(CampoDeBuscaSomenteLeitura), nameof(TextoDoCampoDeBusca), nameof(DicaDoCampoDesabilitado), nameof(NomeDoCampoDeBusca), nameof(AjudaDoCampoDeBusca),
        nameof(TextoDaContagemCurta), nameof(TextoDaContagemLonga), nameof(TomDaContagem), nameof(SetasVisiveis), nameof(ResultadosDisponiveis),
        nameof(RotuloDaAbaDeResultados), nameof(LinhaDaConsultaTruncada), nameof(LinhaAntesDoEnter), nameof(LinhaDoTopoTruncada), nameof(FimDaListaTruncada),
        nameof(ApoioDoFimDaListaTruncada), nameof(LinhaDePaginasSemTexto), nameof(FraseDoSemResultado), nameof(DicaDoSemResultado), nameof(TextoDaConsultaVazia),
        nameof(MostrarBancoIndisponivel), nameof(AvisoDaBusca),
    ];
}
