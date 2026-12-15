using System.Globalization;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Uma nota no painel (FLUXO <c>leitor-nota</c>). Dados do banco imutáveis (<see cref="Id"/>, <see cref="Pagina"/>, <see cref="CriadaEm"/>) e o que
/// muda: <see cref="Corpo"/> (a tela liga o campo de texto aqui, dois sentidos; cada digitação vai para o autosave), <see cref="Estado"/> do
/// rodapé, <see cref="EmEdicao"/>, <see cref="PedindoExclusao"/> ("Excluir esta nota?") e <see cref="Selecionada"/>. Só muda na thread da
/// interface. Os comandos estão no <see cref="LeitorViewModel"/> e recebem este item como parâmetro.
/// </summary>
public sealed partial class NotaDoPainel : ObservableObject
{
    private bool _aplicandoDoBanco;

    internal NotaDoPainel(NotaDoLivro nota)
    {
        ArgumentNullException.ThrowIfNull(nota);
        Id = nota.Id;
        Pagina = nota.Pagina.Valor;
        CriadaEm = nota.Nota.CriadoEm;
        _destaqueId = nota.DestaqueId;
        _citacao = nota.CitacaoDoDestaque;
        _corpo = nota.Corpo;
        TeveTexto = !string.IsNullOrWhiteSpace(nota.Corpo);
        AtualizadaEm = nota.Nota.AtualizadaEm;
    }

    public Guid Id { get; }

    /// <summary>Página física (a partir de 1).</summary>
    public int Pagina { get; }

    public DateTimeOffset CriadaEm { get; }

    /// <summary>Quando o banco gravou o texto pela última vez (muda a cada gravação confirmada).</summary>
    [ObservableProperty]
    private DateTimeOffset _atualizadaEm;

    /// <summary>Limite do campo: use como <c>MaxLength</c> do TextBox (colar texto maior é cortado pela caixa e nunca chega a ser perdido em silêncio).</summary>
    public static int LimiteDoCorpo => LimitesDeNota.CaracteresDoCorpo;

    /// <summary>O destaque a que a nota está ligada; nulo numa nota de página (inclusive depois de o destaque ser excluído).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EhDePagina), nameof(EhDeDestaque))]
    private Guid? _destaqueId;

    /// <summary>A citação do destaque ligado (o trecho com filete ouro no painel); nulo numa nota de página.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemCitacao))]
    private string? _citacao;

    /// <summary>
    /// O texto da nota. A tela liga o campo aqui em dois sentidos: cada mudança feita pela pessoa entra no autosave (debounce de 600 ms) e
    /// o <see cref="Estado"/> acompanha. Nunca é cortado nem trocado pelo ViewModel enquanto a pessoa edita.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaVazia), nameof(NaoTemTexto), nameof(EstaCopiada), nameof(TextoDoApoio))]
    private string _corpo;

    /// <summary>Onde o texto está: <see cref="EstadoDeGravacaoDaNota.Salvo"/>, <see cref="EstadoDeGravacaoDaNota.Salvando"/> ou <see cref="EstadoDeGravacaoDaNota.NaoSalvo"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoEstado), nameof(EstaSalva), nameof(EstaSalvando), nameof(NaoFoiSalva), nameof(TextoDoApoio), nameof(PodeConcluir))]
    private EstadoDeGravacaoDaNota _estado = EstadoDeGravacaoDaNota.Salvo;

    /// <summary>
    /// O gravador AINDA vai tentar salvar sozinho (a cada 5 s, até 6 vezes): escolhe a linha de apoio do "Não salvo" (E7-5, A-06). Falso depois das tentativas
    /// automáticas e em erro que repetir não resolve.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoApoio))]
    private bool _vaiTentarDeNovo;

    /// <summary>O corpo no momento em que foi copiado para a área de transferência (E7-5, A-06); vale enquanto o corpo não mudar (<see cref="EstaCopiada"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaCopiada), nameof(TextoDoApoio))]
    private string? _textoCopiado;

    /// <summary>O texto de agora é exatamente o que foi copiado: a saída (Voltar, outro livro) deixa de ser travada por esta nota.</summary>
    public bool EstaCopiada => TextoCopiado is not null && TextoCopiado == Corpo;

    /// <summary>O botão mostra "✓ Copiado" por 2 s.</summary>
    [ObservableProperty]
    private bool _copiadoAgora;

    /// <summary>A área de transferência recusou: linha extra em terracota "Não deu para copiar. Tente de novo.".</summary>
    [ObservableProperty]
    private bool _falhouAoCopiar;

    /// <summary>O rodapé virou "Descartar o texto que não foi salvo?" Descartar · Manter (foco em Manter; Esc também mantém).</summary>
    [ObservableProperty]
    private bool _pedindoDescarte;

    /// <summary>"Pronto" fecha a edição: some em "Não salvo" (um botão que não fecha não deve existir).</summary>
    public bool PodeConcluir => Estado != EstadoDeGravacaoDaNota.NaoSalvo;

    /// <summary>Explicação do descarte: o que se perde; na nota nova que nunca teve texto salvo, "A nota fica sem texto.".</summary>
    public string ExplicacaoDoDescarte => TeveTexto ? TextosDeNotas.ExplicacaoDoDescarte : TextosDeNotas.ExplicacaoDoDescarteDeNotaNova;

    public string NomeParaDescartar => TextosDeNotas.NomeParaDescartar(Pagina);

    /// <summary>Por que a última gravação falhou (só no estado "Não salvo"); a tela pode mostrar <see cref="TextoDoApoio"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoApoio))]
    private Erro? _erroDeGravacao;

    /// <summary>
    /// Linha de apoio sob o rodapé no estado "Não salvo": enquanto o app tenta sozinho, "O texto continua aqui. O ALEXANDRIA tenta salvar de novo a cada 5
    /// segundos."; depois das tentativas, "O ALEXANDRIA parou de tentar sozinho. ..."; depois de copiar, "O texto foi copiado. ..."; ou o motivo (nota passou do
    /// limite, caractere inválido). Nulo nos outros estados.
    /// </summary>
    public string? TextoDoApoio => Estado != EstadoDeGravacaoDaNota.NaoSalvo ? null
        : EstaCopiada ? TextosDeNotas.ApoioDoCopiado
        : ErroDeGravacao is { } e && !e.Codigo.Equals(Alexandria.Application.Erros.CodigosDeErro.Persistencia.FalhaAoGravar)
            ? TextosDeNotas.ApoioDoErroDeGravacao(e)
            : VaiTentarDeNovo ? TextosDeNotas.ApoioDoNaoSalvo : TextosDeNotas.ApoioDoNaoSalvoParou;

    /// <summary>A nota está aberta no campo de texto (rodapé Excluir nota · Salvo · Pronto). No máximo uma por vez: <see cref="LeitorViewModel.NotaEmEdicao"/>.</summary>
    [ObservableProperty]
    private bool _emEdicao;

    /// <summary>O rodapé virou "Excluir esta nota?" Excluir · Manter (foco em Manter; Esc também mantém).</summary>
    [ObservableProperty]
    private bool _pedindoExclusao;

    /// <summary>Item destacado no painel porque a pessoa clicou no destaque ou no pino dele, ou pediu "ir para".</summary>
    [ObservableProperty]
    private bool _selecionada;

    public bool EhDePagina => DestaqueId is null;

    public bool EhDeDestaque => DestaqueId is not null;

    public bool TemCitacao => !string.IsNullOrEmpty(Citacao);

    /// <summary>O texto só tem espaços (ou nada).</summary>
    public bool EstaVazia => string.IsNullOrWhiteSpace(Corpo);

    public bool NaoTemTexto => EstaVazia;

    public bool EstaSalva => Estado == EstadoDeGravacaoDaNota.Salvo;

    public bool EstaSalvando => Estado == EstadoDeGravacaoDaNota.Salvando;

    public bool NaoFoiSalva => Estado == EstadoDeGravacaoDaNota.NaoSalvo;

    /// <summary>"Salvo", "Salvando…" ou "Não salvo" (a tela põe o "✓" no primeiro).</summary>
    public string TextoDoEstado => Estado switch
    {
        EstadoDeGravacaoDaNota.Salvando => TextosDeNotas.Salvando,
        EstadoDeGravacaoDaNota.NaoSalvo => TextosDeNotas.NaoSalvo,
        _ => TextosDeNotas.Salvo,
    };

    /// <summary>O título do grupo no painel, "p. 112" (a tela aplica a caixa alta).</summary>
    public string RotuloDaPagina => string.Create(CultureInfo.InvariantCulture, $"p. {Pagina}");

    /// <summary>Nome para leitor de tela: "Nota da página 112".</summary>
    public string NomeParaLeitorDeTela => TextosDeNotas.NomeDaNota(Pagina);

    public string NomeParaExcluir => TextosDeNotas.NomeParaExcluirNota(Pagina);

    public string NomeParaEditar => TextosDeNotas.NomeParaEditarNota(Pagina);

    /// <summary>Alguma vez a nota teve texto (ao carregar, ou numa gravação confirmada). Uma nota nova que nunca teve é removida ao concluir.</summary>
    internal bool TeveTexto
    {
        get => _teveTexto;
        set
        {
            _teveTexto = value;
            OnPropertyChanged(nameof(ExplicacaoDoDescarte));
        }
    }

    private bool _teveTexto;

    /// <summary>O corpo mudou por ação da pessoa (não ao ser aplicado do banco): o ViewModel liga isto ao autosave.</summary>
    internal event Action<NotaDoPainel>? CorpoDigitado;

    internal void AplicarCorpoDoBanco(string corpo)
    {
        _aplicandoDoBanco = true;
        try
        {
            Corpo = corpo;
        }
        finally
        {
            _aplicandoDoBanco = false;
        }
    }

    partial void OnCorpoChanged(string value)
    {
        if (FalhouAoCopiar && !EstaCopiada)
        {
            FalhouAoCopiar = false; // o texto mudou: a falha de copiar de antes já não diz nada
        }

        if (!_aplicandoDoBanco)
        {
            CorpoDigitado?.Invoke(this);
        }
    }
}

/// <summary>
/// Um destaque no painel: página, citação e se tem nota. O painel agrupa por página e mostra, sob a citação, a nota ligada (
/// <see cref="LeitorViewModel.Notas"/> com o mesmo <see cref="Id"/> em <see cref="NotaDoPainel.DestaqueId"/>) ou "adicionar nota".
/// </summary>
public sealed partial class DestaqueDoPainel : ObservableObject
{
    internal DestaqueDoPainel(Destaque destaque, Guid? notaId)
    {
        ArgumentNullException.ThrowIfNull(destaque);
        Id = destaque.Id;
        Pagina = destaque.Pagina.Valor;
        Citacao = destaque.Citacao;
        CriadoEm = destaque.CriadoEm;
        _notaId = notaId;
    }

    public Guid Id { get; }

    public int Pagina { get; }

    public string Citacao { get; }

    public DateTimeOffset CriadoEm { get; }

    /// <summary>O id da nota ligada, ou nulo se o destaque não tem nota.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemNota))]
    private Guid? _notaId;

    /// <summary>Item destacado no painel (clique no destaque do texto, ou "ir para").</summary>
    [ObservableProperty]
    private bool _selecionado;

    public bool TemNota => NotaId is not null;

    public string RotuloDaPagina => string.Create(CultureInfo.InvariantCulture, $"p. {Pagina}");

    /// <summary>Nome para leitor de tela: "Destaque da página 112".</summary>
    public string NomeParaLeitorDeTela => TextosDeNotas.NomeDoDestaque(Pagina);

    public string NomeParaExcluir => TextosDeNotas.NomeParaExcluirDestaque(Pagina);

    /// <summary>Pergunta a mostrar antes de excluir, se <see cref="TemNota"/>: a nota continua como nota de página.</summary>
    public string ConfirmacaoDeExclusao => TextosDeNotas.ConfirmacaoDeExcluirDestaqueComNota(Pagina);

    /// <summary>
    /// Foi excluído há menos de 5 s e ainda dá para desfazer (E7-5, A-05): a linha vira "Destaque excluído · Desfazer" no mesmo lugar. Só destaque SEM nota
    /// (com nota vale a confirmação, sem desfazer). O destaque já saiu do banco, da página e da contagem.
    /// </summary>
    [ObservableProperty]
    private bool _exclusaoRecente;

    public string TextoDaExclusao => TextosDeNotas.DestaqueExcluido;

    public string RotuloDoDesfazer => TextosDeNotas.Desfazer;

    public string NomeParaDesfazer => TextosDeNotas.NomeDoDesfazerDoDestaque(Pagina);
}
