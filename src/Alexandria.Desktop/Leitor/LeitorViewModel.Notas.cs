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

/// <summary>De onde veio o pedido para o painel mostrar um item: do clique no destaque ou do pino de nota (E4-3).</summary>
public enum OrigemDoItemSolicitado
{
    Destaque,
    Pino,
}

/// <summary>O painel deve mostrar este item (e rolar até ele). <see cref="NotaId"/> é a nota ligada ao destaque, se houver; no <see cref="OrigemDoItemSolicitado.Pino"/> ela já está em edição.</summary>
public sealed record ItemSolicitadoNoPainel(OrigemDoItemSolicitado Origem, Guid DestaqueId, Guid? NotaId);

/// <summary>Pede à tela que mostre a nota que não foi salva: <paramref name="FocarNoCopiar"/> leva o foco a "Copiar o texto"; senão ao campo da nota.</summary>
public sealed record PedidoDeNotaNaoSalva(NotaDoPainel Nota, bool FocarNoCopiar);

/// <summary>A nota com texto que não pôde ser gravado quando a pessoa fecha o app (E7-5, A-06): a janela própria pergunta o que fazer.</summary>
public sealed record NotaNaoSalvaAoFechar(NotaDoPainel Nota, int Pagina, string TituloDoLivro);

/// <summary>
/// Notas do Leitor (E4-3). Contrato para a tela (Demeter):
/// <list type="bullet">
/// <item><b>Listas</b>: <see cref="Notas"/> (ordem página, criação, id) e <see cref="DestaquesNoPainel"/>; a nota de um destaque é a de
/// <see cref="NotaDoPainel.DestaqueId"/> igual ao <see cref="DestaqueDoPainel.Id"/> (ou <see cref="DestaqueDoPainel.NotaId"/>). Contagens:
/// <see cref="ContagemDeDestaques"/>, <see cref="ContagemDeNotas"/>, <see cref="ResumoDasContagens"/> ("Marcadores 1 · Destaques 3 · Notas 2").
/// Os itens mantêm a instância enquanto existem (foco e rolagem não se perdem).</item>
/// <item><b>Criar</b>: <see cref="AnotarSelecaoCommand"/> (Ctrl+J e o botão "Anotar" da barra do viewer: cria o destaque e a nota e abre a
/// nota em edição), <see cref="CriarNotaDePaginaCommand"/> ("+ Nota nesta página": página atual, funciona em PDF sem texto) e
/// <see cref="CriarNotaDoDestaqueCommand"/> (parâmetro: <see cref="DestaqueDoPainel"/> sem nota). Toda nota nasce vazia e em edição.</item>
/// <item><b>Editar</b>: <see cref="NotaEmEdicao"/> (uma só); ligue o campo de texto a <see cref="NotaDoPainel.Corpo"/> em dois sentidos com
/// <see cref="NotaDoPainel.LimiteDoCorpo"/> como MaxLength. O autosave (600 ms) e o rodapé "✓ Salvo / Salvando… / Não salvo" vêm de
/// <see cref="NotaDoPainel.Estado"/> e <see cref="NotaDoPainel.TextoDoEstado"/>. <see cref="EditarNotaCommand"/> abre outra nota (a anterior é
/// concluída e salva antes); <see cref="ConcluirEdicaoCommand"/> é o "Pronto": salva tudo e fecha a edição. Nota NOVA que continua vazia (só
/// espaços) ao concluir é removida; nota que já tinha texto e foi esvaziada permanece vazia (a pessoa usa "Excluir nota"). Se o salvamento
/// falha, "Pronto" NÃO fecha a edição (o texto fica; <see cref="TentarSalvarNotaCommand"/> ou a nova tentativa automática salvam).</item>
/// <item><b>Excluir nota</b>: <see cref="PedirExclusaoDeNotaCommand"/> liga <see cref="NotaDoPainel.PedindoExclusao"/> (rodapé "Excluir esta
/// nota?" Excluir · Manter); <see cref="ConfirmarExclusaoDeNotaCommand"/> exclui (o destaque permanece, Q-07); <see cref="ManterNotaCommand"/>
/// e o Esc mantêm (o Esc vindo do viewer também). Sem desfazer: a confirmação o substitui.</item>
/// <item><b>Excluir destaque</b>: <see cref="ExcluirDestaqueDoPainelCommand"/>. Se <see cref="DestaqueDoPainel.TemNota"/>, a tela confirma
/// ANTES com <see cref="DestaqueDoPainel.ConfirmacaoDeExclusao"/>; depois da exclusão a nota vira nota de página e
/// <see cref="AvisoInformativoDoPainel"/> traz "Destaque excluído. A nota continua, agora como nota da página N." (a tela dispensa com
/// <see cref="DispensarAvisoInformativoCommand"/>).</item>
/// <item><b>Ir para</b>: <see cref="IrParaDestaqueCommand"/> e <see cref="IrParaNotaCommand"/> levam o viewer à página (e, para destaque, à
/// altura do trecho) e marcam o item como selecionado.</item>
/// <item><b>Vindo do viewer</b>: clique no destaque ou no pino seleciona o item (<see cref="DestaqueSelecionado"/>, <see cref="NotaSelecionada"/>)
/// e dispara <see cref="PainelDeveAbrirItem"/> (a tela abre o painel/gaveta e rola até o item); o pino também abre a nota em edição.</item>
/// <item><b>Erros</b>: faixa PRÓPRIA, separada da do marcador: <see cref="AvisoDeAnotacao"/> (texto) e <see cref="ErroDeAnotacao"/> (código);
/// atribuir nulo a <see cref="ErroDeAnotacao"/> dispensa o aviso. Nada é perdido: falha ao criar não grava nada; falha ao salvar mantém o texto.</item>
/// <item><b>Anúncios</b> (leitor de tela, Polite): <see cref="AnuncioDoPainel"/> traz "Nota criada na página 12." etc.</item>
/// </list>
/// Tudo muda só na thread da interface. As operações de destaque e nota correm em fila, uma por vez e na ordem pedida.
/// </summary>
public sealed partial class LeitorViewModel
{
    private readonly ObservableCollection<NotaDoPainel> _notas = [];
    private readonly ObservableCollection<DestaqueDoPainel> _destaquesNoPainel = [];
    private GravadorDeNota? _gravadorDeNota;

    /// <summary>A nota a que a faixa "A nota da p. N não foi salva." (saída bloqueada) se refere; nulo sem faixa dessa espécie.</summary>
    private Guid? _notaDaFaixaDeSaida;

    private readonly Dictionary<Guid, ITimer> _temporizadoresDoCopiado = [];

    /// <summary>As notas do livro aberto, por página, criação e id. Vazia fora do estado Lendo.</summary>
    public ReadOnlyObservableCollection<NotaDoPainel> Notas { get; private set; } = null!;

    /// <summary>Os destaques do livro aberto no formato do painel (página, citação, se tem nota), na mesma ordem de <see cref="Destaques"/>.</summary>
    public ReadOnlyObservableCollection<DestaqueDoPainel> DestaquesNoPainel { get; private set; } = null!;

    /// <summary>A nota aberta no campo de texto (rodapé Excluir nota · Salvo · Pronto), ou nula. No máximo uma.</summary>
    [ObservableProperty]
    private NotaDoPainel? _notaEmEdicao;

    /// <summary>A nota destacada no painel (por clique no pino, no destaque ou "ir para").</summary>
    [ObservableProperty]
    private NotaDoPainel? _notaSelecionada;

    /// <summary>O destaque destacado no painel.</summary>
    [ObservableProperty]
    private DestaqueDoPainel? _destaqueSelecionado;

    /// <summary>
    /// Última falha ao destacar, anotar, criar, salvar ou excluir (destaque ou nota); nulo quando a última operação deu certo. Atribuir
    /// nulo (o X do aviso) limpa <see cref="AvisoDeAnotacao"/>. Faixa própria: não reaproveita <see cref="ErroDeMarcador"/>.
    /// </summary>
    [ObservableProperty]
    private Erro? _erroDeAnotacao;

    /// <summary>O texto do aviso de <see cref="ErroDeAnotacao"/> ("Não deu para salvar a nota." + consequência). Nulo sem erro.</summary>
    [ObservableProperty]
    private TextoDoAvisoDeAnotacao? _avisoDeAnotacao;

    /// <summary>
    /// A saída (Voltar, Esc, Alt+←, outro livro, Ctrl+O com arquivos) ou a troca de nota foi RECUSADA porque a nota tem texto que não foi gravado nem copiado (E7-5, A-06): a tela
    /// abre o painel na aba Notas, rola até a nota e põe o foco em "Copiar o texto". A faixa já está em <see cref="AvisoDeAnotacao"/>.
    /// </summary>
    public event EventHandler<PedidoDeNotaNaoSalva>? SaidaBloqueadaPelaNota;

    /// <summary>Aviso que NÃO é erro (ex.: "Destaque excluído. A nota continua, agora como nota da página 12."). Dispensável.</summary>
    [ObservableProperty]
    private string? _avisoInformativoDoPainel;

    /// <summary>
    /// O painel deve mostrar o item (abrir a gaveta se estiver fechada, rolar até ele). Vem do clique no destaque ou no pino do viewer.
    /// Pode vir de um callback do viewer; sempre na thread da interface.
    /// </summary>
    public event EventHandler<ItemSolicitadoNoPainel>? PainelDeveAbrirItem;

    /// <summary>O usuário abriu o pino de nota (clique, Enter ou Espaço). O Guid é o do destaque. Chega antes de <see cref="PainelDeveAbrirItem"/>.</summary>
    public event EventHandler<Guid>? PinoClicado;

    // ---------- estado ----------

    private bool PodeUsarNotas => Estado == EstadoDoLeitor.Lendo && _colaboradores.CriarNota is not null;

    private bool PodeAnotarASelecao => PodeUsarNotas && PodeGravarSelecao;

    private void InicializarNotas()
    {
        Notas = new ReadOnlyObservableCollection<NotaDoPainel>(_notas);
        DestaquesNoPainel = new ReadOnlyObservableCollection<DestaqueDoPainel>(_destaquesNoPainel);
    }

    private void NotificarComandosDeNotas()
    {
        AnotarSelecaoCommand.NotifyCanExecuteChanged();
        CriarNotaDePaginaCommand.NotifyCanExecuteChanged();
        CriarNotaDoDestaqueCommand.NotifyCanExecuteChanged();
        EditarNotaCommand.NotifyCanExecuteChanged();
        ConcluirEdicaoCommand.NotifyCanExecuteChanged();
        PedirExclusaoDeNotaCommand.NotifyCanExecuteChanged();
        ConfirmarExclusaoDeNotaCommand.NotifyCanExecuteChanged();
        ManterNotaCommand.NotifyCanExecuteChanged();
        ExcluirDestaqueDoPainelCommand.NotifyCanExecuteChanged();
        IrParaDestaqueCommand.NotifyCanExecuteChanged();
        IrParaNotaCommand.NotifyCanExecuteChanged();
        TentarSalvarNotaCommand.NotifyCanExecuteChanged();
        PedirDescarteCommand.NotifyCanExecuteChanged();
        ConfirmarDescarteCommand.NotifyCanExecuteChanged();
        ManterTextoCommand.NotifyCanExecuteChanged();
        CopiarTextoDaNotaCommand.NotifyCanExecuteChanged();
    }

    private void LimparNotas()
    {
        foreach (var t in _temporizadoresDoCopiado.Values)
        {
            t.Dispose();
        }

        _temporizadoresDoCopiado.Clear();
        _notas.Clear();
        _destaquesNoPainel.Clear();
        NotaEmEdicao = null;
        NotaSelecionada = null;
        DestaqueSelecionado = null;
        ErroDeAnotacao = null;
        AvisoInformativoDoPainel = null;
        _notaDaFaixaDeSaida = null;
        EncerrarTodosOsDesfazeresDeDestaque();
    }

    partial void OnErroDeAnotacaoChanged(Erro? value)
    {
        if (value is null)
        {
            AvisoDeAnotacao = null;
            _notaDaFaixaDeSaida = null;
        }
    }

    private void RegistrarErroDeAnotacao(Erro erro, OperacaoDeAnotacao operacao)
    {
        AvisoDeAnotacao = TextosDeNotas.Aviso(erro, operacao);
        ErroDeAnotacao = erro;
    }

    // ---------- carga ----------

    /// <summary>Cria o autosave deste livro. Chamado na abertura, antes de carregar as notas.</summary>
    private void CriarGravadorDeNota(LivroId id)
    {
        if (_colaboradores.AtualizarNota is not { } atualizar)
        {
            return;
        }

        var gravador = new GravadorDeNota(atualizar, id, _tempo, _fabricaDeLog.CreateLogger<GravadorDeNota>(), _colaboradores.OpcoesDoGravadorDeNota);
        gravador.AoMudarEstado += notaId => NaUi(() =>
        {
            if (ReferenceEquals(_gravadorDeNota, gravador))
            {
                AplicarEstadoDaNota(notaId);
            }
        });
        _gravadorDeNota = gravador;
    }

    /// <summary>Lê as notas do livro (antes dos destaques: o viewer precisa saber quem tem nota). Falha aqui não derruba a leitura.</summary>
    private async Task CarregarNotasAsync(LivroId id, CancellationToken ct)
    {
        if (_colaboradores.ListarNotas is not { } listar)
        {
            return;
        }

        try
        {
            var lista = await listar.ExecutarAsync(id, ct).ConfigureAwait(true);
            if (lista.Falhou)
            {
                _log.LogWarning("Leitor: as notas do livro {LivroId} nao foram lidas ({Codigo}).", id, lista.Erro.Codigo);
                return;
            }

            AplicarNotasDoBanco(lista.Valor.Itens);
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException)
        {
            _log.LogWarning(e, "Leitor: erro ao carregar as notas.");
        }
    }

    /// <summary>Troca a lista pelas notas do banco mantendo as instâncias que já existem (o que a pessoa está editando não é tocado).</summary>
    private void AplicarNotasDoBanco(IReadOnlyList<NotaDoLivro> itens)
    {
        var novas = new List<NotaDoPainel>(itens.Count);
        foreach (var item in itens)
        {
            var existente = _notas.FirstOrDefault(n => n.Id == item.Id);
            if (existente is null)
            {
                existente = CriarItemDeNota(item);
            }
            else
            {
                existente.DestaqueId = item.DestaqueId;
                existente.Citacao = item.CitacaoDoDestaque;
            }

            novas.Add(existente);
        }

        Sincronizar(_notas, novas);
        if (NotaEmEdicao is { } edicao && !_notas.Contains(edicao))
        {
            NotaEmEdicao = null;
        }

        ContagemDeNotas = _notas.Count;
        AtualizarDestaquesDoPainel();
    }

    private NotaDoPainel CriarItemDeNota(NotaDoLivro nota)
    {
        var item = new NotaDoPainel(nota);
        item.CorpoDigitado += AoDigitarNota;
        _gravadorDeNota?.Acompanhar(item.Id, nota.Corpo);
        return item;
    }

    private bool TemNotaOsDestaque(Guid destaqueId) => _notas.Any(n => n.DestaqueId == destaqueId);

    /// <summary>Reconstrói <see cref="DestaquesNoPainel"/> a partir de <see cref="Destaques"/> e das notas (mantendo as instâncias).</summary>
    private void AtualizarDestaquesDoPainel()
    {
        var itens = new List<DestaqueDoPainel>(_destaques.Count);
        foreach (var destaque in _destaques)
        {
            var notaId = _notas.FirstOrDefault(n => n.DestaqueId == destaque.Id)?.Id;
            var item = _destaquesNoPainel.FirstOrDefault(d => d.Id == destaque.Id);
            if (item is null)
            {
                item = new DestaqueDoPainel(destaque, notaId);
            }
            else
            {
                item.NotaId = notaId;
            }

            itens.Add(item);
        }

        // Os destaques recem-excluidos (linha "Destaque excluido · Desfazer") ficam no lugar, na ordem de sempre (pagina, criacao, id).
        if (_desfazeresDeDestaque.Count > 0)
        {
            foreach (var pendente in _desfazeresDeDestaque.Values)
            {
                if (!itens.Contains(pendente.Item))
                {
                    itens.Add(pendente.Item);
                }
            }

            itens.Sort(static (a, b) =>
            {
                var porPagina = a.Pagina.CompareTo(b.Pagina);
                if (porPagina != 0)
                {
                    return porPagina;
                }

                var porData = a.CriadoEm.CompareTo(b.CriadoEm);
                return porData != 0 ? porData : a.Id.CompareTo(b.Id);
            });
        }

        Sincronizar(_destaquesNoPainel, itens);
        if (DestaqueSelecionado is { } selecionado && !_destaquesNoPainel.Contains(selecionado))
        {
            DestaqueSelecionado = null;
        }
    }

    // ---------- autosave ----------

    private void AoDigitarNota(NotaDoPainel nota)
    {
        if (_gravadorDeNota is not { } gravador || !_notas.Contains(nota))
        {
            return;
        }

        if (nota.Corpo.Length > LimitesDeNota.CaracteresDoCorpo)
        {
            // Nunca corta nem perde o texto: fica na tela como "Não salvo" ate a pessoa encurtar (o MaxLength do campo evita chegar aqui).
            nota.ErroDeGravacao = CodigosDeErro.ErroPadrao(CodigosDeErro.Notas.CorpoLongoDemais);
            nota.VaiTentarDeNovo = false;
            nota.Estado = EstadoDeGravacaoDaNota.NaoSalvo; // o bloco "Não salvo" da nota diz o motivo; a faixa de erro de salvar não existe mais (E7-5)
            AtualizarAFaixaDeSaida(nota);
            return;
        }

        gravador.Registrar(nota.Id, nota.Corpo);
        AplicarEstadoDaNota(nota.Id);
        AtualizarAFaixaDeSaida(nota); // editar depois de copiar: a trava volta
    }

    /// <summary>
    /// Copia o estado de gravação do <see cref="GravadorDeNota"/> para o item. "Não salvo" NÃO abre faixa (E7-5, A-06: o bloco da nota já diz tudo); só a primeira falha
    /// anuncia (Assertive) e a troca para "parou de tentar sozinho" anuncia (Polite). Salvar tira a faixa de saída bloqueada dessa nota.
    /// </summary>
    private void AplicarEstadoDaNota(Guid notaId)
    {
        if (_gravadorDeNota is not { } gravador || _notas.FirstOrDefault(n => n.Id == notaId) is not { } nota)
        {
            return;
        }

        var estado = gravador.EstadoDe(notaId);
        var antes = nota.Estado;
        var tentavaAntes = nota.VaiTentarDeNovo;
        nota.ErroDeGravacao = gravador.UltimoErroDe(notaId);
        nota.VaiTentarDeNovo = estado == EstadoDeGravacaoDaNota.NaoSalvo && gravador.VaiTentarDeNovo(notaId);
        nota.Estado = estado;
        if (estado == EstadoDeGravacaoDaNota.NaoSalvo)
        {
            if (antes != EstadoDeGravacaoDaNota.NaoSalvo)
            {
                AnuncioUrgenteDaNota = TextosDeNotas.AnuncioDoNaoSalvo(nota.TextoDoApoio ?? string.Empty);
            }
            else if (tentavaAntes && !nota.VaiTentarDeNovo)
            {
                AnuncioDoPainel = nota.TextoDoApoio;
            }
        }
        else if (estado == EstadoDeGravacaoDaNota.Salvo)
        {
            if (!string.IsNullOrWhiteSpace(gravador.UltimoGravadoDe(notaId)))
            {
                nota.TeveTexto = true;
            }

            if (_notaDaFaixaDeSaida == notaId)
            {
                ErroDeAnotacao = null; // salvou: destrava e tira a faixa
            }
        }
    }

    /// <summary>
    /// Anúncio Assertive do primeiro "Não salvo" ("Não salvo. O texto continua aqui. ..."); cada atribuição notifica, mesmo com o mesmo texto. A tela o lê numa região
    /// viva própria (o rodapé muda de lugar, não é a faixa).
    /// </summary>
    public string? AnuncioUrgenteDaNota
    {
        get => _anuncioUrgenteDaNota;
        private set
        {
            _anuncioUrgenteDaNota = value;
            OnPropertyChanged();
        }
    }

    private string? _anuncioUrgenteDaNota;

    /// <summary>Nova tentativa de salvar a nota (o "Tentar de novo" do estado "Não salvo"). Sem parâmetro vale a nota em edição.</summary>
    [RelayCommand(CanExecute = nameof(PodeUsarNotas))]
    public async Task TentarSalvarNotaAsync(NotaDoPainel? nota = null)
    {
        nota ??= NotaEmEdicao;
        if (nota is null || _gravadorDeNota is not { } gravador)
        {
            return;
        }

        if (nota.Corpo.Length <= LimitesDeNota.CaracteresDoCorpo)
        {
            gravador.Registrar(nota.Id, nota.Corpo); // garante que o texto ATUAL esta pendente (um texto longo demais nunca foi registrado)
        }

        var gravou = await gravador.DescarregarAsync(nota.Id, CancellationToken.None).ConfigureAwait(true);
        AplicarEstadoDaNota(nota.Id);
        if (gravou.Falhou)
        {
            _log.LogInformation("Leitor: a nota nao foi salva na nova tentativa ({Codigo}).", gravou.Erro.Codigo);
        }
    }

    // ---------- nota que nao salva: copiar, descartar, sair (E7-5, A-06; DEC-049) ----------

    private bool PodeAgirNaNotaNaoSalva => Estado == EstadoDoLeitor.Lendo;

    /// <summary>
    /// "Copiar o texto" (bloco "Não salvo"): põe SÓ o corpo da nota na área de transferência de modo que continue lá mesmo depois de o app fechar
    /// (<c>Clipboard.SetDataObject(texto, true)</c>). Vira "✓ Copiado" por 2 s e a linha de apoio troca. Enquanto o corpo não mudar, a nota deixa de travar a saída.
    /// Recusa da área de transferência: <see cref="NotaDoPainel.FalhouAoCopiar"/> ("Não deu para copiar. Tente de novo."), nada muda. Sem parâmetro vale a nota em edição.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeAgirNaNotaNaoSalva))]
    public void CopiarTextoDaNota(NotaDoPainel? nota = null)
    {
        nota ??= NotaEmEdicao;
        if (nota is null || !_notas.Contains(nota) || !PodeAgirNaNotaNaoSalva)
        {
            return;
        }

        if (!CopiarOCorpo(nota))
        {
            nota.FalhouAoCopiar = true;
            return;
        }

        nota.FalhouAoCopiar = false;
        nota.CopiadoAgora = true;
        if (_temporizadoresDoCopiado.Remove(nota.Id, out var anterior))
        {
            anterior.Dispose();
        }

        _temporizadoresDoCopiado[nota.Id] = _tempo.CreateTimer(
            _ => NaUi(() =>
            {
                nota.CopiadoAgora = false;
                if (_temporizadoresDoCopiado.Remove(nota.Id, out var feito))
                {
                    feito.Dispose();
                }
            }),
            null, DuracaoDoCopiado, Timeout.InfiniteTimeSpan);
        AtualizarAFaixaDeSaida(nota);
    }

    /// <summary>Copia o corpo para a área de transferência (a dos testes é um dublê). Falso se não há área, se ela recusou ou se lançou.</summary>
    private bool CopiarOCorpo(NotaDoPainel nota)
    {
        if (_colaboradores.Area is not { } area)
        {
            return false;
        }

        try
        {
            if (!area.CopiarTextoQueSobrevive(nota.Corpo))
            {
                _log.LogInformation("Leitor: a area de transferencia recusou o texto da nota.");
                return false;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogWarning(e, "Leitor: erro ao copiar o texto da nota.");
            return false;
        }

        nota.TextoCopiado = nota.Corpo;
        return true;
    }

    /// <summary>Copiar para o "Copiar e fechar" da janela de fechar o app: o mesmo caminho do botão (a falha não fecha o app).</summary>
    public bool CopiarOTextoParaFechar(NotaDoPainel nota)
    {
        ArgumentNullException.ThrowIfNull(nota);
        return CopiarOCorpo(nota);
    }

    /// <summary>"Descartar…": o rodapé vira "Descartar o texto que não foi salvo?" Descartar · Manter (foco em Manter). Só em "Não salvo". Só uma nota pergunta por vez.</summary>
    [RelayCommand(CanExecute = nameof(PodeAgirNaNotaNaoSalva))]
    public void PedirDescarte(NotaDoPainel? nota)
    {
        if (nota is null || !PodeAgirNaNotaNaoSalva || !_notas.Contains(nota) || !nota.NaoFoiSalva)
        {
            return;
        }

        foreach (var outra in _notas.Where(n => n.PedindoDescarte && !ReferenceEquals(n, nota)))
        {
            outra.PedindoDescarte = false;
        }

        nota.PedindoDescarte = true;
        SelecionarNota(nota);
    }

    /// <summary>"Manter" (e o Esc): desiste do descarte; o texto continua como estava. Sem parâmetro vale a nota que está perguntando.</summary>
    [RelayCommand(CanExecute = nameof(PodeAgirNaNotaNaoSalva))]
    public void ManterTexto(NotaDoPainel? nota = null)
    {
        foreach (var n in nota is null ? _notas.Where(x => x.PedindoDescarte).ToList() : [nota])
        {
            n.PedindoDescarte = false;
        }
    }

    /// <summary>
    /// "Descartar": joga fora SÓ o texto que não foi gravado (o campo volta ao texto gravado, estado ✓ Salvo; o resto da nota fica). Destrava a saída.
    /// Sem parâmetro vale a nota que está perguntando.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeAgirNaNotaNaoSalva))]
    public async Task ConfirmarDescarteAsync(NotaDoPainel? nota = null)
    {
        nota ??= _notas.FirstOrDefault(n => n.PedindoDescarte);
        if (nota is null || !PodeAgirNaNotaNaoSalva || !_notas.Contains(nota) || _gravadorDeNota is not { } gravador)
        {
            return;
        }

        await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
        try
        {
            if (!_notas.Contains(nota) || !ReferenceEquals(gravador, _gravadorDeNota))
            {
                return;
            }

            var gravado = await gravador.DescartarPendenteAsync(nota.Id, CancellationToken.None).ConfigureAwait(true) ?? string.Empty;
            nota.PedindoDescarte = false;
            nota.AplicarCorpoDoBanco(gravado);
            nota.ErroDeGravacao = null;
            nota.VaiTentarDeNovo = false;
            nota.TextoCopiado = null;
            nota.FalhouAoCopiar = false;
            nota.Estado = EstadoDeGravacaoDaNota.Salvo;
            if (_notaDaFaixaDeSaida == nota.Id)
            {
                ErroDeAnotacao = null;
            }

            AnuncioDoPainel = TextosDeNotas.AnuncioDeTextoDescartado(nota.Pagina);
        }
        finally
        {
            _filaDeDestaque.Release();
        }
    }

    /// <summary>
    /// A faixa "A nota da p. N não foi salva." (32) com a saída recusada: abre o painel na nota, rola até ela e põe o foco em "Copiar o texto". A faixa só aparece aqui,
    /// nunca na falha de salvar em si. O texto troca para "O texto foi copiado; agora dá para sair." depois de copiar e volta se a pessoa editar.
    /// </summary>
    private void BloquearAPelaNota(NotaDoPainel nota)
    {
        _notaDaFaixaDeSaida = nota.Id;
        AtualizarAFaixaDeSaida(nota);
        SelecionarNota(nota);
        SaidaBloqueadaPelaNota?.Invoke(this, new PedidoDeNotaNaoSalva(nota, FocarNoCopiar: true));
    }

    private void AtualizarAFaixaDeSaida(NotaDoPainel nota)
    {
        if (_notaDaFaixaDeSaida != nota.Id)
        {
            return;
        }

        var texto = nota.EstaCopiada ? TextosDeNotas.AvisoDeSaidaDepoisDeCopiar(nota.Pagina) : TextosDeNotas.AvisoDeSaidaBloqueada(nota.Pagina);
        AvisoDeAnotacao = texto;
        if (ErroDeAnotacao is null)
        {
            ErroDeAnotacao = nota.ErroDeGravacao ?? CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar);
            AvisoDeAnotacao = texto; // atribuir o erro nao limpa o aviso (so o nulo limpa), mas a ordem fica explicita
        }
    }

    /// <summary>A nota tem texto que o banco não tem (pendente no gravador ou marcada "Não salvo").</summary>
    private bool TemTextoNaoGravado(NotaDoPainel nota) =>
        nota.NaoFoiSalva || nota.EstaSalvando || _gravadorDeNota?.TemPendenteDa(nota.Id) == true;

    // ---------- criar ----------

    /// <summary>
    /// "Anotar" (Ctrl+J, botão da barra do viewer): cria o destaque da seleção E a nota ligada a ele, na mesma transação, e abre a nota em edição.
    /// Seleção de 2 páginas: dois destaques e uma nota, na página da primeira. Trecho já anotado: abre a nota que já existia (nada é criado).
    /// Só vale com seleção completa (<see cref="PodeGravarSelecao"/>). Falha: nada é gravado, a seleção continua e <see cref="AvisoDeAnotacao"/> avisa.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeAnotarASelecao))]
    public Task AnotarSelecaoAsync() => AnotarAsync(SelecaoAtual, exigirVigente: true);

    private async Task AnotarComSegurancaAsync(SelecaoDoLeitor selecao, bool exigirVigente = false)
    {
        try
        {
            await AnotarAsync(selecao, exigirVigente).ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao anotar.");
        }
    }

    /// <param name="exigirVigente">Como em <c>DestacarAsync</c>: o comando do host so grava se a selecao ainda for a mais recente e inteira.</param>
    internal async Task AnotarAsync(SelecaoDoLeitor selecao, bool exigirVigente = false)
    {
        if (!PodeUsarNotas || !selecao.PodeGravar || LivroAtual is not { } livro || _colaboradores.CriarNota is not { } criar)
        {
            return;
        }

        await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
        try
        {
            if (Estado != EstadoDoLeitor.Lendo || LivroAtual != livro || (exigirVigente && !SelecaoAindaVale(selecao)))
            {
                return;
            }

            var trechos = selecao.Paginas
                .Select(p => new TrechoParaDestacar(new NumeroPagina(p.Pagina), p.Retangulos, p.Citacao))
                .ToList();
            var resultado = await criar.DeSelecaoAsync(livro, trechos, CancellationToken.None).ConfigureAwait(true);
            if (resultado.Falhou)
            {
                RegistrarErroDeAnotacao(resultado.Erro, OperacaoDeAnotacao.Anotar); // a selecao continua
                return;
            }

            ErroDeAnotacao = null;
            var feito = resultado.Valor;
            FecharDesfazeresDeDestaqueDasPaginas(feito.DestaquesCriados.Select(d => d.Pagina.Valor));
            AdicionarDestaquesLocais(feito.DestaquesCriados);
            ContagemDeDestaques = feito.TotalDeDestaques;
            var nota = IncluirNota(feito.Nota);
            if (feito.Nova)
            {
                ContagemDeNotas = feito.TotalDeNotas;
            }

            AtualizarDestaquesDoPainel();
            await DesenharNoViewerAsync(feito.DestaquesCriados, feito.Nota.DestaqueId, feito.Nova).ConfigureAwait(true);
            await LimparSelecaoAsync().ConfigureAwait(true);
            await IniciarEdicaoSemFilaAsync(nota, feito.Nova).ConfigureAwait(true);
        }
        finally
        {
            _filaDeDestaque.Release();
        }
    }

    /// <summary>Nota de PÁGINA na página em leitura (sem destaque; vale em PDF sem texto). Abre em edição. Mais de uma por página é permitido.</summary>
    [RelayCommand(CanExecute = nameof(PodeUsarNotas))]
    public async Task CriarNotaDePaginaAsync()
    {
        if (!PodeUsarNotas || LivroAtual is not { } livro || _colaboradores.CriarNota is not { } criar || PaginaAtual < 1)
        {
            return;
        }

        var pagina = new NumeroPagina(PaginaAtual);
        await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
        try
        {
            if (Estado != EstadoDoLeitor.Lendo || LivroAtual != livro)
            {
                return;
            }

            var resultado = await criar.DePaginaAsync(livro, pagina, CancellationToken.None).ConfigureAwait(true);
            if (resultado.Falhou)
            {
                RegistrarErroDeAnotacao(resultado.Erro, OperacaoDeAnotacao.CriarNotaDePagina);
                return;
            }

            ErroDeAnotacao = null;
            var item = IncluirNota(resultado.Valor.Nota);
            ContagemDeNotas = _notas.Count;
            AtualizarDestaquesDoPainel();
            await IniciarEdicaoSemFilaAsync(item, resultado.Valor.Nova).ConfigureAwait(true);
        }
        finally
        {
            _filaDeDestaque.Release();
        }
    }

    /// <summary>Nota para um destaque do painel que ainda não tem (parâmetro: o <see cref="DestaqueDoPainel"/>). Se já tem, abre a existente.</summary>
    [RelayCommand(CanExecute = nameof(PodeUsarNotas))]
    public async Task CriarNotaDoDestaqueAsync(DestaqueDoPainel? destaque)
    {
        if (destaque is null || !PodeUsarNotas || LivroAtual is not { } livro || _colaboradores.CriarNota is not { } criar)
        {
            return;
        }

        await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
        try
        {
            if (Estado != EstadoDoLeitor.Lendo || LivroAtual != livro)
            {
                return;
            }

            var resultado = await criar.DoDestaqueAsync(livro, destaque.Id, CancellationToken.None).ConfigureAwait(true);
            if (resultado.Falhou)
            {
                RegistrarErroDeAnotacao(resultado.Erro, OperacaoDeAnotacao.CriarNotaDoDestaque);
                if (resultado.Erro.Codigo.Equals(CodigosDeErro.Notas.DestaqueNaoEncontrado))
                {
                    await RecarregarDestaquesENotasAsync(livro).ConfigureAwait(true); // o destaque sumiu por fora: a lista se corrige
                }

                return;
            }

            ErroDeAnotacao = null;
            var item = IncluirNota(resultado.Valor.Nota);
            ContagemDeNotas = _notas.Count;
            AtualizarDestaquesDoPainel();
            if (resultado.Valor.Nova)
            {
                await AtualizarTemNotaNoViewerAsync(destaque.Id, true).ConfigureAwait(true);
            }

            await IniciarEdicaoSemFilaAsync(item, resultado.Valor.Nova).ConfigureAwait(true);
        }
        finally
        {
            _filaDeDestaque.Release();
        }
    }

    /// <summary>Põe a nota na lista na posição certa (página, criação, id) e liga o autosave a ela. Se já está na lista devolve a instância existente.</summary>
    private NotaDoPainel IncluirNota(NotaDoLivro nota)
    {
        var existente = _notas.FirstOrDefault(n => n.Id == nota.Id);
        if (existente is not null)
        {
            return existente;
        }

        var item = CriarItemDeNota(nota);
        var indice = 0;
        while (indice < _notas.Count && ComparaNotas(_notas[indice], item) <= 0)
        {
            indice++;
        }

        _notas.Insert(indice, item);
        return item;
    }

    private static int ComparaNotas(NotaDoPainel a, NotaDoPainel b)
    {
        var porPagina = a.Pagina.CompareTo(b.Pagina);
        if (porPagina != 0)
        {
            return porPagina;
        }

        var porData = a.CriadaEm.CompareTo(b.CriadaEm);
        return porData != 0 ? porData : a.Id.CompareTo(b.Id);
    }

    /// <summary>Insere destaques novos mantendo a ordem estável (página, criação, id) de <see cref="Destaques"/>.</summary>
    private void AdicionarDestaquesLocais(IEnumerable<Destaque> criados)
    {
        foreach (var destaque in criados)
        {
            if (_destaques.Any(d => d.Id == destaque.Id))
            {
                continue;
            }

            var indice = 0;
            while (indice < _destaques.Count && ComparaDestaques(_destaques[indice], destaque) <= 0)
            {
                indice++;
            }

            _destaques.Insert(indice, destaque);
        }

        OnPropertyChanged(nameof(Destaques));
    }

    private static int ComparaDestaques(Destaque a, Destaque b)
    {
        var porPagina = a.Pagina.Valor.CompareTo(b.Pagina.Valor);
        if (porPagina != 0)
        {
            return porPagina;
        }

        var porData = a.CriadoEm.CompareTo(b.CriadoEm);
        return porData != 0 ? porData : a.Id.CompareTo(b.Id);
    }

    /// <summary>Manda ao viewer os destaques novos (com pino se for o da nota) e, se a nota nova se ligou a um destaque que já existia, o atualiza.</summary>
    private async Task DesenharNoViewerAsync(IReadOnlyList<Destaque> criados, Guid? destaqueDaNota, bool notaNova)
    {
        if (_viewer is not { } viewer || !_documentoNoViewer)
        {
            return;
        }

        foreach (var destaque in criados)
        {
            if (DestaqueNoViewer.De(destaque, destaque.Id == destaqueDaNota) is { } paraDesenhar)
            {
                var enviou = await viewer.AdicionarDestaqueAsync(paraDesenhar).ConfigureAwait(true);
                if (enviou.Falhou)
                {
                    _log.LogWarning("Leitor: o viewer nao desenhou o destaque ({Codigo}).", enviou.Erro.Codigo);
                }
            }
        }

        if (notaNova && destaqueDaNota is { } id && criados.All(d => d.Id != id))
        {
            await AtualizarTemNotaNoViewerAsync(id, true).ConfigureAwait(true);
        }
    }

    private async Task AtualizarTemNotaNoViewerAsync(Guid destaqueId, bool temNota)
    {
        if (_viewer is not { } viewer || !_documentoNoViewer || Estado != EstadoDoLeitor.Lendo || _destaques.FirstOrDefault(d => d.Id == destaqueId) is not { } destaque)
        {
            return;
        }

        if (DestaqueNoViewer.De(destaque, temNota) is { } item)
        {
            var enviou = await viewer.AtualizarDestaqueAsync(item).ConfigureAwait(true);
            if (enviou.Falhou)
            {
                _log.LogWarning("Leitor: o viewer nao atualizou o pino da nota ({Codigo}).", enviou.Erro.Codigo);
            }
        }
    }

    // ---------- editar e concluir ----------

    /// <summary>Abre a nota no campo de texto. A que estava aberta é concluída (salva) antes. Parâmetro: o <see cref="NotaDoPainel"/>.</summary>
    [RelayCommand(CanExecute = nameof(PodeUsarNotas))]
    public async Task EditarNotaAsync(NotaDoPainel? nota)
    {
        if (nota is null || !PodeUsarNotas || !_notas.Contains(nota))
        {
            return;
        }

        await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
        try
        {
            await IniciarEdicaoSemFilaAsync(nota, anunciarCriacao: false).ConfigureAwait(true);
        }
        finally
        {
            _filaDeDestaque.Release();
        }
    }

    /// <summary>Dentro da fila. Conclui a edição anterior (se falhar a salvar, ela continua aberta e esta nota só é selecionada) e abre esta.</summary>
    private async Task IniciarEdicaoSemFilaAsync(NotaDoPainel nota, bool anunciarCriacao)
    {
        if (!ReferenceEquals(NotaEmEdicao, nota))
        {
            if (NotaEmEdicao is { } anterior && !await ConcluirEdicaoSemFilaAsync().ConfigureAwait(true))
            {
                // A anterior nao salvou: nao a abandona (nem depois de copiar: ela deixaria de mostrar "Nao salvo"). So salvar ou descartar libera.
                BloquearAPelaNota(anterior);
                return;
            }

            NotaEmEdicao = nota;
            nota.EmEdicao = true;
        }

        SelecionarNota(nota);
        if (anunciarCriacao)
        {
            AnuncioDoPainel = TextosDeNotas.AnuncioDeNotaCriada(nota.Pagina);
        }
    }

    /// <summary>"Pronto": salva o que está pendente e fecha a edição. Ver o contrato da nota vazia em <see cref="LeitorViewModel"/>. Sem nota aberta não faz nada.</summary>
    [RelayCommand(CanExecute = nameof(PodeUsarNotas))]
    public async Task ConcluirEdicaoAsync()
    {
        await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
        try
        {
            await ConcluirEdicaoSemFilaAsync().ConfigureAwait(true);
        }
        finally
        {
            _filaDeDestaque.Release();
        }
    }

    /// <summary>Dentro da fila. Devolve falso se o texto não pôde ser salvo (a edição continua aberta).</summary>
    private async Task<bool> ConcluirEdicaoSemFilaAsync()
    {
        if (NotaEmEdicao is not { } nota)
        {
            return true;
        }

        nota.PedindoExclusao = false;
        nota.PedindoDescarte = false;
        if (_gravadorDeNota is { } gravador)
        {
            if (nota.Corpo.Length <= LimitesDeNota.CaracteresDoCorpo)
            {
                gravador.Registrar(nota.Id, nota.Corpo); // o texto atual, mesmo que o evento de digitacao tenha se perdido
            }

            var gravou = await gravador.DescarregarAsync(nota.Id, CancellationToken.None).ConfigureAwait(true);
            AplicarEstadoDaNota(nota.Id);
            if (gravou.Falhou || nota.Estado != EstadoDeGravacaoDaNota.Salvo)
            {
                if (nota.Estado != EstadoDeGravacaoDaNota.NaoSalvo)
                {
                    // Falha sem o gravador ter marcado "Nao salvo" (erro de uma nota que ele nao conhece): o bloco da nota precisa dizer a verdade.
                    nota.ErroDeGravacao = gravou.Falhou ? gravou.Erro : CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar);
                    nota.Estado = EstadoDeGravacaoDaNota.NaoSalvo;
                }

                return false; // "Pronto" nao fecha; o bloco "Nao salvo" da nota esta a vista (e nao ha faixa: ela e so da saida recusada)
            }
        }

        if (nota.EstaVazia && !nota.TeveTexto)
        {
            var anterior = nota;
            NotaEmEdicao = null;
            anterior.EmEdicao = false;
            if (!await ExcluirNotaSemFilaAsync(anterior, avisarSeFalhar: false).ConfigureAwait(true))
            {
                _log.LogWarning("Leitor: a nota vazia nao foi removida; continua no livro, vazia.");
            }
            else
            {
                AnuncioDoPainel = TextosDeNotas.AnuncioDeNotaVaziaDescartada(anterior.Pagina);
            }

            return true;
        }

        nota.TeveTexto = !nota.EstaVazia;
        nota.EmEdicao = false;
        NotaEmEdicao = null;
        return true;
    }

    // ---------- excluir nota ----------

    /// <summary>"Excluir nota": o rodapé da nota vira "Excluir esta nota?" Excluir · Manter (foco em Manter). Só uma nota pede por vez.</summary>
    [RelayCommand(CanExecute = nameof(PodeUsarNotas))]
    public void PedirExclusaoDeNota(NotaDoPainel? nota)
    {
        if (nota is null || !PodeUsarNotas || !_notas.Contains(nota))
        {
            return;
        }

        foreach (var outra in _notas.Where(n => n.PedindoExclusao && !ReferenceEquals(n, nota)))
        {
            outra.PedindoExclusao = false;
        }

        nota.PedindoExclusao = true;
        SelecionarNota(nota);
    }

    /// <summary>"Manter" (e o Esc): desiste da exclusão. Sem parâmetro vale a nota que está perguntando.</summary>
    [RelayCommand(CanExecute = nameof(PodeUsarNotas))]
    public void ManterNota(NotaDoPainel? nota = null)
    {
        foreach (var n in nota is null ? _notas.Where(x => x.PedindoExclusao).ToList() : [nota])
        {
            n.PedindoExclusao = false;
        }
    }

    /// <summary>"Excluir": apaga a nota (o destaque permanece). Sem parâmetro vale a nota que está perguntando. Sem desfazer.</summary>
    [RelayCommand(CanExecute = nameof(PodeUsarNotas))]
    public async Task ConfirmarExclusaoDeNotaAsync(NotaDoPainel? nota = null)
    {
        nota ??= _notas.FirstOrDefault(n => n.PedindoExclusao);
        if (nota is null || !PodeUsarNotas || !_notas.Contains(nota))
        {
            return;
        }

        await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
        try
        {
            if (!_notas.Contains(nota))
            {
                return;
            }

            var pagina = nota.Pagina;
            if (await ExcluirNotaSemFilaAsync(nota, avisarSeFalhar: true).ConfigureAwait(true))
            {
                AnuncioDoPainel = TextosDeNotas.AnuncioDeNotaExcluida(pagina);
            }
            else
            {
                nota.PedindoExclusao = false; // a nota continua; o aviso ja explica
            }
        }
        finally
        {
            _filaDeDestaque.Release();
        }
    }

    /// <summary>Dentro da fila: exclui no banco, tira da lista, atualiza contagem e pino. Falha: nada muda na lista.</summary>
    private async Task<bool> ExcluirNotaSemFilaAsync(NotaDoPainel nota, bool avisarSeFalhar)
    {
        if (LivroAtual is not { } livro || _colaboradores.ExcluirNota is not { } excluir)
        {
            return false;
        }

        _gravadorDeNota?.Esquecer(nota.Id); // o texto pendente de uma nota que vai sair nao deve ser gravado
        var resultado = await excluir.ExecutarAsync(livro, nota.Id, CancellationToken.None).ConfigureAwait(true);
        if (resultado.Falhou)
        {
            if (avisarSeFalhar)
            {
                RegistrarErroDeAnotacao(resultado.Erro, OperacaoDeAnotacao.ExcluirNota);
            }

            if (_gravadorDeNota is { } gravador && !string.IsNullOrEmpty(nota.Corpo))
            {
                gravador.Registrar(nota.Id, nota.Corpo); // a nota fica: o texto dela volta ao autosave
            }

            return false;
        }

        if (avisarSeFalhar)
        {
            ErroDeAnotacao = null;
        }

        var destaqueId = nota.DestaqueId;
        if (ReferenceEquals(NotaEmEdicao, nota))
        {
            NotaEmEdicao = null;
        }

        if (ReferenceEquals(NotaSelecionada, nota))
        {
            NotaSelecionada = null;
        }

        nota.EmEdicao = false;
        nota.PedindoExclusao = false;
        nota.CorpoDigitado -= AoDigitarNota;
        _notas.Remove(nota);
        ContagemDeNotas = resultado.Valor.Contagem;
        AtualizarDestaquesDoPainel();
        if (destaqueId is { } id)
        {
            await AtualizarTemNotaNoViewerAsync(id, false).ConfigureAwait(true);
        }

        return true;
    }

    // ---------- excluir destaque (painel) ----------

    /// <summary>
    /// Exclui o destaque do painel. Se tinha nota, ela NÃO se perde: vira nota de página e <see cref="AvisoInformativoDoPainel"/> avisa (a tela
    /// pergunta antes, ver <see cref="DestaqueDoPainel.ConfirmacaoDeExclusao"/>). Falha: <see cref="AvisoDeAnotacao"/>, nada muda.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeUsarNotas))]
    public async Task ExcluirDestaqueDoPainelAsync(DestaqueDoPainel? destaque)
    {
        if (destaque is not null)
        {
            await ExcluirDestaqueAsync(destaque.Id).ConfigureAwait(true);
        }
    }

    /// <summary>Dispensa o aviso informativo (o X dele).</summary>
    [RelayCommand]
    public void DispensarAvisoInformativo() => AvisoInformativoDoPainel = null;

    private async Task RecarregarDestaquesENotasAsync(LivroId livro)
    {
        if (_colaboradores.ListarDestaques is { } listarDestaques && (await listarDestaques.ExecutarAsync(livro, CancellationToken.None).ConfigureAwait(true)) is { Sucesso: true } destaques)
        {
            SubstituirDestaques(destaques.Valor.Itens);
        }

        if (_colaboradores.ListarNotas is { } listarNotas && (await listarNotas.ExecutarAsync(livro, CancellationToken.None).ConfigureAwait(true)) is { Sucesso: true } notas)
        {
            AplicarNotasDoBanco(notas.Valor.Itens);
        }

        AtualizarDestaquesDoPainel();
    }

    // ---------- ir para / selecionar ----------

    private bool PodeNavegarPeloPainel => Estado == EstadoDoLeitor.Lendo;

    /// <summary>Leva o viewer ao destaque (página e altura do trecho) e o seleciona no painel.</summary>
    [RelayCommand(CanExecute = nameof(PodeNavegarPeloPainel))]
    public async Task IrParaDestaqueAsync(DestaqueDoPainel? destaque)
    {
        if (destaque is null || Estado != EstadoDoLeitor.Lendo)
        {
            return;
        }

        SelecionarDestaque(destaque.Id);
        var dominio = _destaques.FirstOrDefault(d => d.Id == destaque.Id);
        await IrParaPaginaAsync(destaque.Pagina, dominio is null ? null : FracaoDoTopo(dominio)).ConfigureAwait(true);
    }

    /// <summary>Leva o viewer à nota (a página dela; se é de destaque, à altura do trecho) e a seleciona no painel.</summary>
    [RelayCommand(CanExecute = nameof(PodeNavegarPeloPainel))]
    public async Task IrParaNotaAsync(NotaDoPainel? nota)
    {
        if (nota is null || Estado != EstadoDoLeitor.Lendo)
        {
            return;
        }

        SelecionarNota(nota);
        var dominio = nota.DestaqueId is { } id ? _destaques.FirstOrDefault(d => d.Id == id) : null;
        await IrParaPaginaAsync(nota.Pagina, dominio is null ? null : FracaoDoTopo(dominio)).ConfigureAwait(true);
    }

    /// <summary>
    /// Fração (0..1) da altura da página onde o trecho começa, com uma folga acima, no espaço normalizado SEM rotação (ARCHITECTURE 3.4).
    /// Em página com /Rotate o viewer cai na página certa mas a altura é aproximada.
    /// </summary>
    private static double FracaoDoTopo(Destaque destaque) => Math.Clamp(destaque.Retangulos.Min(r => r.Y0) - 0.04, 0, 1);

    private void SelecionarNota(NotaDoPainel? nota)
    {
        if (NotaSelecionada is { } anterior && !ReferenceEquals(anterior, nota))
        {
            anterior.Selecionada = false;
        }

        NotaSelecionada = nota;
        if (nota is not null)
        {
            nota.Selecionada = true;
            if (nota.DestaqueId is { } id)
            {
                MarcarDestaqueSelecionado(id);
            }
            else if (DestaqueSelecionado is { } d)
            {
                d.Selecionado = false;
                DestaqueSelecionado = null;
            }
        }
    }

    private void SelecionarDestaque(Guid id)
    {
        MarcarDestaqueSelecionado(id);
        var nota = _notas.FirstOrDefault(n => n.DestaqueId == id);
        if (NotaSelecionada is { } anterior && !ReferenceEquals(anterior, nota))
        {
            anterior.Selecionada = false;
        }

        NotaSelecionada = nota;
        if (nota is not null)
        {
            nota.Selecionada = true;
        }
    }

    private void MarcarDestaqueSelecionado(Guid id)
    {
        var item = _destaquesNoPainel.FirstOrDefault(d => d.Id == id);
        if (DestaqueSelecionado is { } anterior && !ReferenceEquals(anterior, item))
        {
            anterior.Selecionado = false;
        }

        DestaqueSelecionado = item;
        if (item is not null)
        {
            item.Selecionado = true;
        }
    }

    // ---------- vindo do viewer ----------

    private void AoClicarPino(Guid destaqueId)
    {
        if (Estado != EstadoDoLeitor.Lendo || !_destaques.Any(d => d.Id == destaqueId))
        {
            return;
        }

        _log.LogInformation("Leitor: pino do destaque {DestaqueId} aberto.", destaqueId);
        _ = AbrirNotaDoPinoComSegurancaAsync(destaqueId);
    }

    private async Task AbrirNotaDoPinoComSegurancaAsync(Guid destaqueId)
    {
        try
        {
            await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
            try
            {
                if (Estado != EstadoDoLeitor.Lendo)
                {
                    return;
                }

                SelecionarDestaque(destaqueId);
                var nota = _notas.FirstOrDefault(n => n.DestaqueId == destaqueId);
                if (nota is not null)
                {
                    await IniciarEdicaoSemFilaAsync(nota, anunciarCriacao: false).ConfigureAwait(true);
                }

                PinoClicado?.Invoke(this, destaqueId);
                PainelDeveAbrirItem?.Invoke(this, new ItemSolicitadoNoPainel(OrigemDoItemSolicitado.Pino, destaqueId, nota?.Id));
            }
            finally
            {
                _filaDeDestaque.Release();
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao abrir a nota do pino.");
        }
    }

    // ---------- sair ----------

    /// <summary>
    /// Antes de SAIR do livro (Voltar, Esc, Alt+←, outro livro, Ctrl+O com arquivos): conclui a nota aberta e tenta gravar o que estiver pendente. Se algum texto não
    /// foi gravado, a saída só é liberada com a nota SALVA, COPIADA (o texto ainda é o copiado) ou DESCARTADA: insistir no Voltar NÃO sai mais (E7-5, A-06, substitui o
    /// descarte do 2º Voltar). Recusando, abre a faixa "A nota da p. N não foi salva." e pede à tela que leve o foco a "Copiar o texto". Devolve verdadeiro se pode sair.
    /// </summary>
    private async Task<bool> PodeSairSemPerderNotaAsync()
    {
        if (_gravadorDeNota is null)
        {
            return true;
        }

        await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
        try
        {
            var concluiu = await ConcluirEdicaoSemFilaAsync().ConfigureAwait(true);
            var gravou = await _gravadorDeNota.DescarregarAsync(null, CancellationToken.None).ConfigureAwait(true);
            foreach (var nota in _notas)
            {
                AplicarEstadoDaNota(nota.Id);
            }

            if (concluiu && gravou.Sucesso && !_notas.Any(TemTextoNaoGravado))
            {
                return true;
            }

            var naoGravadas = _notas.Where(TemTextoNaoGravado).ToList();
            if (naoGravadas.Count > 0 && naoGravadas.All(n => n.EstaCopiada))
            {
                _log.LogWarning("Leitor: saindo com texto de nota que nao foi gravado, mas ja copiado pela pessoa.");
                return true;
            }

            var bloqueadora = naoGravadas.FirstOrDefault(n => !n.EstaCopiada) ?? NotaEmEdicao;
            if (bloqueadora is null)
            {
                return true; // nada a proteger (defeito de estado): nunca prende a pessoa sem uma nota para mostrar
            }

            BloquearAPelaNota(bloqueadora);
            return false;
        }
        finally
        {
            _filaDeDestaque.Release();
        }
    }

    /// <summary>
    /// Fechar o app (E7-5, A-06): faz a última tentativa de gravar as notas e devolve a primeira cujo texto continua sem gravar (para a janela própria perguntar), ou nulo
    /// se tudo foi gravado ou não há nota. Nunca lança. Não mexe na faixa nem no foco; <see cref="MostrarANotaNaoSalva"/> faz isso se a pessoa escolher "Voltar à nota".
    /// </summary>
    public async Task<NotaNaoSalvaAoFechar?> UltimaTentativaDeSalvarAsync()
    {
        if (_gravadorDeNota is not { } gravador)
        {
            return null;
        }

        try
        {
            await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
            try
            {
                await ConcluirEdicaoSemFilaAsync().ConfigureAwait(true);
                var gravou = await gravador.DescarregarAsync(null, CancellationToken.None).ConfigureAwait(true);
                foreach (var nota in _notas)
                {
                    AplicarEstadoDaNota(nota.Id);
                }

                if (gravou.Sucesso && !_notas.Any(TemTextoNaoGravado))
                {
                    return null;
                }

                var pendente = _notas.FirstOrDefault(TemTextoNaoGravado);
                return pendente is null ? null : new NotaNaoSalvaAoFechar(pendente, pendente.Pagina, Titulo ?? string.Empty);
            }
            finally
            {
                _filaDeDestaque.Release();
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado na ultima tentativa de salvar as notas ao fechar.");
            return null;
        }
    }

    /// <summary>"Voltar à nota" da janela de fechar: o painel mostra a nota (aba Notas) e o foco vai para o campo dela. Sem faixa: nada foi recusado agora.</summary>
    public void MostrarANotaNaoSalva(NotaDoPainel nota)
    {
        ArgumentNullException.ThrowIfNull(nota);
        if (!_notas.Contains(nota))
        {
            return;
        }

        SelecionarNota(nota);
        SaidaBloqueadaPelaNota?.Invoke(this, new PedidoDeNotaNaoSalva(nota, FocarNoCopiar: false));
    }

    /// <summary>
    /// O Windows está encerrando a sessão (E7-5, A-06): SEM janela. Uma tentativa de gravar o que está pendente, limitada por <paramref name="prazo"/> (o encerramento nunca
    /// espera mais que isso; o trabalho roda fora da thread da interface, que fica parada só pelo prazo) e o resultado vai para o log. Nunca lança.
    /// </summary>
    public bool TentarGravarNotasAoEncerrarASessao(TimeSpan prazo)
    {
        var gravador = _gravadorDeNota;
        if (gravador is null)
        {
            return true;
        }

        try
        {
            var tarefa = Task.Run(() => gravador.DescarregarAsync(null, CancellationToken.None));
            if (!tarefa.Wait(prazo))
            {
                _log.LogWarning("Leitor: o texto das notas nao terminou de ser gravado em {Segundos} s ao encerrar a sessao do Windows.", prazo.TotalSeconds);
                return false;
            }

            if (tarefa.Result.Falhou)
            {
                _log.LogWarning("Leitor: o texto de uma nota nao foi gravado ao encerrar a sessao do Windows ({Codigo}).", tarefa.Result.Erro.Codigo);
                return false;
            }

            return true;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao gravar as notas ao encerrar a sessao do Windows.");
            return false;
        }
    }

    /// <summary>Ao encerrar a sessão (voltar, outro livro, fechar o app): conclui, salva o que der e desliga o autosave. Nunca bloqueia nem lança.</summary>
    private async Task EncerrarNotasAsync()
    {
        var gravador = _gravadorDeNota;
        if (gravador is null)
        {
            return;
        }

        try
        {
            await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
            try
            {
                await ConcluirEdicaoSemFilaAsync().ConfigureAwait(true);
                var gravou = await gravador.DescarregarAsync(null, CancellationToken.None).ConfigureAwait(true);
                if (gravou.Falhou)
                {
                    _log.LogWarning("Leitor: o texto de uma nota nao foi gravado ao sair ({Codigo}).", gravou.Erro.Codigo);
                }
            }
            finally
            {
                _filaDeDestaque.Release();
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao salvar as notas ao sair.");
        }
        finally
        {
            _gravadorDeNota = null;
            await gravador.DisposeAsync().ConfigureAwait(true);
        }
    }
}
