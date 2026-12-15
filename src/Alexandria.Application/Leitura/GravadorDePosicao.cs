using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

/// <summary>Tempos do <see cref="GravadorDePosicao"/> (ARCHITECTURE 3.2: o host aplica debounce de 750 ms antes de gravar).</summary>
public sealed record OpcoesDoGravadorDePosicao
{
    /// <summary>Quieto por este tempo depois da ultima posicao: grava.</summary>
    public TimeSpan Atraso { get; init; } = TimeSpan.FromMilliseconds(750);

    /// <summary>
    /// Teto da espera: quem rola sem parar nunca deixa o debounce vencer, e uma queda do app perderia minutos de leitura.
    /// Depois deste tempo desde a primeira posicao ainda nao gravada, grava mesmo com movimento.
    /// </summary>
    public TimeSpan EsperaMaxima { get; init; } = TimeSpan.FromSeconds(5);
}

/// <summary>
/// Debounce e coalescencia da posicao de UM livro (E3-2). <see cref="Registrar"/> nunca bloqueia e pode ser chamado de qualquer
/// thread: so a posicao mais recente conta (as intermediarias nao viram gravacao). A gravacao acontece quando o leitor fica
/// quieto por <see cref="OpcoesDoGravadorDePosicao.Atraso"/>, no maximo <see cref="OpcoesDoGravadorDePosicao.EsperaMaxima"/>
/// depois da primeira posicao pendente, ou quando alguem chama <see cref="DescarregarAsync"/> (voltar para a Estante, fechar o app).
/// Uma gravacao por vez, sempre em ordem. Se o banco recusar, a posicao fica pendente e a proxima tentativa (nova posicao ou
/// <see cref="DescarregarAsync"/>) a regrava; nao ha laco de repeticao. O tempo vem do <see cref="TimeProvider"/> (os testes o controlam).
/// </summary>
public sealed class GravadorDePosicao : IAsyncDisposable
{
    private readonly ISalvarPosicao _salvar;
    private readonly LivroId _livro;
    private readonly TimeProvider _tempo;
    private readonly ILogger<GravadorDePosicao> _log;
    private readonly OpcoesDoGravadorDePosicao _opcoes;

    private readonly object _trava = new();
    private readonly SemaphoreSlim _escrita = new(1, 1);
    private ITimer? _temporizador;
    private PontoDeLeitura? _pendente;
    private DateTimeOffset _pendenteDesde;
    private PontoDeLeitura? _ultimoGravado;
    private bool _encerrado;

    public GravadorDePosicao(
        ISalvarPosicao salvar,
        LivroId livro,
        TimeProvider tempo,
        ILogger<GravadorDePosicao> log,
        OpcoesDoGravadorDePosicao? opcoes = null)
    {
        _salvar = salvar ?? throw new ArgumentNullException(nameof(salvar));
        _livro = livro;
        _tempo = tempo ?? throw new ArgumentNullException(nameof(tempo));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _opcoes = opcoes ?? new OpcoesDoGravadorDePosicao();
        if (_opcoes.Atraso <= TimeSpan.Zero || _opcoes.EsperaMaxima < _opcoes.Atraso)
        {
            throw new ArgumentException("O atraso deve ser positivo e a espera maxima nao pode ser menor que ele.", nameof(opcoes));
        }
    }

    /// <summary>Ha posicao registrada ainda nao gravada.</summary>
    public bool TemPendente
    {
        get
        {
            lock (_trava)
            {
                return _pendente is not null;
            }
        }
    }

    /// <summary>
    /// A ultima posicao que o banco CONFIRMOU (nula se nenhuma gravacao deu certo ate agora). E o que "Reabrir na p. N" mostra depois
    /// da queda do viewer: nunca a posicao pendente que talvez nao tenha sido gravada.
    /// </summary>
    public PontoDeLeitura? UltimoGravado
    {
        get
        {
            lock (_trava)
            {
                return _ultimoGravado;
            }
        }
    }

    /// <summary>Guarda a posicao como a mais recente e (re)arma o debounce. Depois de <see cref="DisposeAsync"/> nao faz nada.</summary>
    public void Registrar(PontoDeLeitura ponto)
    {
        lock (_trava)
        {
            if (_encerrado || (_pendente is null && ponto == _ultimoGravado))
            {
                return; // nada mudou desde a ultima gravacao
            }

            if (_pendente is null)
            {
                _pendenteDesde = _tempo.GetUtcNow();
            }

            _pendente = ponto;
            Armar();
        }
    }

    /// <summary>
    /// Grava agora a posicao pendente (se houver), depois de qualquer gravacao em andamento, e cancela o debounce.
    /// Devolve a falha da gravacao (a posicao continua pendente); excecao so por defeito ou cancelamento.
    /// </summary>
    public Task<Resultado> DescarregarAsync(CancellationToken ct = default)
    {
        lock (_trava)
        {
            _temporizador?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        return GravarAsync(ct);
    }

    /// <summary>Para o debounce e grava o que sobrou (melhor esforco: a falha vai para o log). Quem precisa do resultado chama antes <see cref="DescarregarAsync"/>.</summary>
    public async ValueTask DisposeAsync()
    {
        lock (_trava)
        {
            if (_encerrado)
            {
                return;
            }

            _encerrado = true;
            _temporizador?.Dispose();
            _temporizador = null;
        }

        try
        {
            var gravou = await GravarAsync(CancellationToken.None).ConfigureAwait(false);
            if (gravou.Falhou)
            {
                _log.LogWarning("Leitura: a posicao do livro {LivroId} nao foi gravada ao encerrar ({Codigo}).", _livro, gravou.Erro.Codigo);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitura: erro ao gravar a posicao do livro {LivroId} ao encerrar.", _livro);
        }
    }

    // Chamado dentro da trava.
    private void Armar()
    {
        var restante = _opcoes.EsperaMaxima - (_tempo.GetUtcNow() - _pendenteDesde);
        var espera = restante < _opcoes.Atraso ? (restante < TimeSpan.Zero ? TimeSpan.Zero : restante) : _opcoes.Atraso;
        if (_temporizador is null)
        {
            _temporizador = _tempo.CreateTimer(AoVencer, null, espera, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _temporizador.Change(espera, Timeout.InfiniteTimeSpan);
        }
    }

    private void AoVencer(object? estado) => _ = GravarEmSegundoPlanoAsync();

    private async Task GravarEmSegundoPlanoAsync()
    {
        try
        {
            var gravou = await GravarAsync(CancellationToken.None).ConfigureAwait(false);
            if (gravou.Falhou)
            {
                _log.LogWarning("Leitura: a posicao do livro {LivroId} nao foi gravada ({Codigo}); sera tentada de novo.", _livro, gravou.Erro.Codigo);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Defeito: nao pode derrubar o processo a partir de um callback de temporizador.
            _log.LogError(e, "Leitura: erro inesperado ao gravar a posicao do livro {LivroId}.", _livro);
        }
    }

    private async Task<Resultado> GravarAsync(CancellationToken ct)
    {
        await _escrita.WaitAsync(ct).ConfigureAwait(false);
        PontoDeLeitura ponto;
        try
        {
            lock (_trava)
            {
                if (_pendente is not { } pendente)
                {
                    return Resultado.Ok();
                }

                _pendente = null;
                ponto = pendente;
            }

            if (ponto == _ultimoGravado)
            {
                return Resultado.Ok();
            }

            Resultado resultado;
            try
            {
                resultado = await _salvar.ExecutarAsync(_livro, ponto, ct).ConfigureAwait(false);
            }
            catch
            {
                Devolver(ponto);
                throw;
            }

            if (resultado.Sucesso)
            {
                lock (_trava)
                {
                    _ultimoGravado = ponto;
                }
            }
            else
            {
                Devolver(ponto);
            }

            return resultado;
        }
        finally
        {
            _escrita.Release();
        }
    }

    /// <summary>A gravacao nao aconteceu: a posicao volta a ser pendente, a menos que uma mais nova tenha chegado no meio.</summary>
    private void Devolver(PontoDeLeitura ponto)
    {
        lock (_trava)
        {
            if (_pendente is null)
            {
                _pendente = ponto;
                _pendenteDesde = _tempo.GetUtcNow();
            }
        }
    }
}
