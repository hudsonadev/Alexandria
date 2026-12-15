using Alexandria.Application.Leitura;
using Alexandria.Desktop.Viewer.Protocolo;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Desfazer a exclusao de destaque SEM nota (E7-5, A-05; desenho aprovado em DEC-049), no molde do desfazer do marcador (E3-5): a exclusao e gravada na hora, o desenho sai
/// da pagina e do painel (contagem e regua) na hora, e a linha vira "Destaque excluido · Desfazer" por <see cref="TempoParaDesfazer"/> (5 s). A tela chama
/// <see cref="PausarDesfazerDeDestaque"/>/<see cref="RetomarDesfazerDeDestaque"/> (mouse ou foco na linha), <see cref="DispensarDesfazeres"/> ao fechar o painel, e liga o botao a
/// <see cref="DesfazerExclusaoDeDestaqueCommand"/> com o item como parametro. Voltar, outro livro, fechar o painel ou o app dentro dos 5 s: a exclusao vale, sem aviso.
/// </summary>
public sealed partial class LeitorViewModel
{
    private readonly Dictionary<Guid, DesfazerDeDestaquePendente> _desfazeresDeDestaque = [];

    private bool PodeDesfazerODestaque => Estado == EstadoDoLeitor.Lendo;

    /// <summary>
    /// "Desfazer" da linha: regrava o MESMO destaque (id, retangulos, citacao, prefixo, sufixo, hash de ancora) a partir do instantaneo guardado e o desenha de volta na pagina.
    /// Idempotente: sem janela aberta para o item nao faz nada. Falha: faixa "Nao deu para desfazer. O destaque da p. N continua excluido." e a janela recomeca (nova tentativa possivel).
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeDesfazerODestaque))]
    public async Task DesfazerExclusaoDeDestaqueAsync(DestaqueDoPainel? destaque)
    {
        if (destaque is null || !PodeDesfazerODestaque || LivroAtual is not { } livro || !_desfazeresDeDestaque.TryGetValue(destaque.Id, out var pendente))
        {
            return;
        }

        pendente.Desfazendo = true;
        pendente.Parar(); // enquanto grava, o tempo nao pode apagar a linha por baixo
        await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
        try
        {
            if (!DaMesmaLeitura(livro) || !_desfazeresDeDestaque.TryGetValue(destaque.Id, out var atual) || !ReferenceEquals(atual, pendente))
            {
                return; // a leitura acabou ou a janela ja se encerrou (outro destaque na mesma pagina)
            }

            var resultado = _colaboradores.DesfazerExclusaoDeDestaque is { } desfazer
                ? await desfazer.ExecutarAsync(pendente.Instantaneo, CancellationToken.None).ConfigureAwait(true)
                : Domain.Resultado<DestaquesDoLivro>.Falha(Application.Erros.CodigosDeErro.ErroPadrao(Application.Erros.CodigosDeErro.Persistencia.FalhaAoGravar));
            if (!DaMesmaLeitura(livro))
            {
                return;
            }

            if (resultado.Falhou)
            {
                AvisoDeAnotacao = TextosDeNotas.AvisoDeFalhaAoDesfazerODestaque(destaque.Pagina);
                ErroDeAnotacao = resultado.Erro;
                AvisoDeAnotacao = TextosDeNotas.AvisoDeFalhaAoDesfazerODestaque(destaque.Pagina);
                _log.LogWarning("Leitor: o destaque da p. {Pagina} nao foi desfeito ({Codigo}).", destaque.Pagina, resultado.Erro.Codigo);
                pendente.Desfazendo = false;
                if (!pendente.Pausada)
                {
                    pendente.Armar(); // nova tentativa possivel enquanto a janela durar
                }

                return;
            }

            ErroDeAnotacao = null;
            EncerrarJanelaDeDesfazerDeDestaque(destaque.Id);
            SubstituirDestaques(resultado.Valor.Itens);
            AtualizarDestaquesDoPainel();
            AnuncioDoPainel = TextosDeNotas.AnuncioDeDestaqueDeVolta(destaque.Pagina);
            if (_viewer is { } viewer && _documentoNoViewer && _destaques.FirstOrDefault(d => d.Id == destaque.Id) is { } voltou
                && DestaqueNoViewer.De(voltou) is { } paraDesenhar)
            {
                var enviou = await viewer.AdicionarDestaqueAsync(paraDesenhar).ConfigureAwait(true);
                if (enviou.Falhou)
                {
                    _log.LogWarning("Leitor: o viewer nao desenhou o destaque de volta ({Codigo}).", enviou.Erro.Codigo);
                }
            }
        }
        finally
        {
            pendente.Desfazendo = false;
            _filaDeDestaque.Release();
        }
    }

    /// <summary>O mouse entrou na linha de desfazer ou o foco foi para "Desfazer": o tempo pausa (WCAG 2.2.1). Sem janela para o item, nao faz nada.</summary>
    public void PausarDesfazerDeDestaque(DestaqueDoPainel? destaque)
    {
        if (destaque is not null && _desfazeresDeDestaque.TryGetValue(destaque.Id, out var pendente) && !pendente.Pausada)
        {
            pendente.Pausada = true;
            pendente.Parar();
        }
    }

    /// <summary>O mouse saiu da linha e o foco saiu de "Desfazer": o tempo recomeca com <see cref="TempoParaDesfazer"/> inteiros.</summary>
    public void RetomarDesfazerDeDestaque(DestaqueDoPainel? destaque)
    {
        if (destaque is not null && _desfazeresDeDestaque.TryGetValue(destaque.Id, out var pendente) && pendente.Pausada)
        {
            pendente.Pausada = false;
            if (!pendente.Desfazendo)
            {
                pendente.Armar();
            }
        }
    }

    private void IniciarJanelaDeDesfazerDeDestaque(DestaqueDoPainel item, InstantaneoDeDestaque instantaneo)
    {
        EncerrarJanelaDeDesfazerDeDestaque(item.Id);
        item.ExclusaoRecente = true;
        var pendente = new DesfazerDeDestaquePendente(this, item, instantaneo);
        _desfazeresDeDestaque[item.Id] = pendente;
        pendente.Armar();
    }

    /// <summary>Encerra a janela (temporizador e estado), sem mexer nas listas. Sem janela, nao faz nada.</summary>
    private void EncerrarJanelaDeDesfazerDeDestaque(Guid id)
    {
        if (_desfazeresDeDestaque.Remove(id, out var pendente))
        {
            pendente.Parar();
            pendente.Item.ExclusaoRecente = false;
        }
    }

    /// <summary>Um destaque novo na mesma pagina fecha o desfazer dos excluidos dela (reinserir duplicaria). Sem desfazer, sem aviso.</summary>
    private void FecharDesfazeresDeDestaqueDasPaginas(IEnumerable<int> paginas)
    {
        if (_desfazeresDeDestaque.Count == 0)
        {
            return;
        }

        var conjunto = paginas.ToHashSet();
        foreach (var (id, pendente) in _desfazeresDeDestaque.ToArray())
        {
            if (conjunto.Contains(pendente.Item.Pagina))
            {
                EncerrarJanelaDeDesfazerDeDestaque(id);
            }
        }
    }

    private void EncerrarTodosOsDesfazeresDeDestaque()
    {
        foreach (var id in _desfazeresDeDestaque.Keys.ToArray())
        {
            EncerrarJanelaDeDesfazerDeDestaque(id);
        }
    }

    /// <summary>O tempo acabou: a linha some; a exclusao ja valia.</summary>
    private void ExpirarJanelaDeDestaque(DesfazerDeDestaquePendente pendente, int geracao)
    {
        if (pendente.Geracao != geracao || pendente.Pausada || pendente.Desfazendo
            || !_desfazeresDeDestaque.TryGetValue(pendente.Item.Id, out var atual) || !ReferenceEquals(atual, pendente))
        {
            return;
        }

        // Primeiro a linha SAI da lista (a tela devolve o foco ao vizinho); so depois o item deixa de ser "excluido recentemente". Na ordem inversa a linha de desfazer
        // some sob o foco antes da remocao e o WPF o perde.
        _desfazeresDeDestaque.Remove(pendente.Item.Id);
        pendente.Parar();
        AtualizarDestaquesDoPainel();
        pendente.Item.ExclusaoRecente = false;
    }

    private sealed class DesfazerDeDestaquePendente(LeitorViewModel dono, DestaqueDoPainel item, InstantaneoDeDestaque instantaneo)
    {
        private ITimer? _temporizador;

        public DestaqueDoPainel Item { get; } = item;

        public InstantaneoDeDestaque Instantaneo { get; } = instantaneo;

        public bool Pausada { get; set; }

        public bool Desfazendo { get; set; }

        /// <summary>Invalida um vencimento que ja saiu do temporizador mas ainda nao chegou a thread da interface.</summary>
        public int Geracao { get; private set; }

        /// <summary>(Re)inicia a contagem com o tempo inteiro.</summary>
        public void Armar()
        {
            Geracao++;
            var geracao = Geracao;
            _temporizador?.Dispose();
            _temporizador = dono._tempo.CreateTimer(_ => dono.NaUi(() => dono.ExpirarJanelaDeDestaque(this, geracao)), null, TempoParaDesfazer, Timeout.InfiniteTimeSpan);
        }

        public void Parar()
        {
            Geracao++;
            _temporizador?.Dispose();
            _temporizador = null;
        }
    }
}
