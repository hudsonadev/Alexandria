using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Roda <see cref="IReindexarBiblioteca"/> UMA vez por abertura do app, fora da thread da interface (E5-5). <see cref="Iniciar"/> volta na hora: a abertura do app e
/// a Estante nunca esperam por ela. A fila so comeca depois de <see cref="OpcoesDaReindexacaoEmSegundoPlano.AtrasoInicial"/> (a janela abre primeiro) e para
/// ao <see cref="Dispose"/> (o app fechando): o livro em andamento termina desfeito e o indice antigo fica intacto. Chamar <see cref="Iniciar"/> de novo devolve a
/// mesma tarefa, entao nunca ha mais de uma fila por abertura (a "uma nova tentativa por abertura" de ARCHITECTURE 4.5).
/// <para>
/// Observavel por servico: <see cref="Ultimo"/> guarda o ultimo relato e <see cref="ProgressoMudou"/> dispara a cada mudanca, NA THREAD DA FILA (uma tela futura
/// deve voltar para o Dispatcher). Defeito num ouvinte nunca derruba a fila.
/// </para>
/// </summary>
public sealed class ReindexacaoEmSegundoPlano : IObservarReindexacao, IDisposable
{
    private readonly IReindexarBiblioteca _reindexar;
    private readonly TimeProvider _relogio;
    private readonly ILogger<ReindexacaoEmSegundoPlano> _log;
    private readonly OpcoesDaReindexacaoEmSegundoPlano _opcoes;
    private readonly CancellationTokenSource _cancelamento = new();
    private readonly object _trava = new();
    private Task<ResumoDaReindexacao>? _tarefa;
    private ProgressoDaReindexacao? _ultimo;

    public ReindexacaoEmSegundoPlano(
        IReindexarBiblioteca reindexar, TimeProvider relogio, ILogger<ReindexacaoEmSegundoPlano> log, OpcoesDaReindexacaoEmSegundoPlano? opcoes = null)
    {
        _reindexar = reindexar ?? throw new ArgumentNullException(nameof(reindexar));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _opcoes = opcoes ?? OpcoesDaReindexacaoEmSegundoPlano.Padrao;
    }

    /// <summary>Cada mudanca de fase, de livro ou de pagina. Dispara na thread da fila.</summary>
    public event EventHandler<ProgressoDaReindexacao>? ProgressoMudou;

    /// <summary>O ultimo relato (nulo antes de a fila comecar).</summary>
    public ProgressoDaReindexacao? Ultimo
    {
        get
        {
            lock (_trava)
            {
                return _ultimo;
            }
        }
    }

    /// <summary>A fila (nula antes de <see cref="Iniciar"/>). Nunca falha: o resumo diz o que aconteceu, e o cancelamento vira <c>Cancelada</c>.</summary>
    public Task<ResumoDaReindexacao>? Tarefa
    {
        get
        {
            lock (_trava)
            {
                return _tarefa;
            }
        }
    }

    /// <summary>Comeca a fila em segundo plano (so a primeira chamada comeca; as outras devolvem a mesma tarefa). Nao bloqueia.</summary>
    public Task<ResumoDaReindexacao> Iniciar()
    {
        lock (_trava)
        {
            return _tarefa ??= Task.Run(ExecutarAsync);
        }
    }

    /// <summary>
    /// Cancela a fila e nao espera por ela: o cancelamento chega ao extrator pelo token, e o processo-filho morre junto com o app (Job Object). O
    /// <see cref="CancellationTokenSource"/> nao e descartado de proposito (nao tem recurso nativo sem WaitHandle) para a fila ainda poder ler o token.
    /// </summary>
    public void Dispose() => _cancelamento.Cancel();

    private async Task<ResumoDaReindexacao> ExecutarAsync()
    {
        var ct = _cancelamento.Token;
        try
        {
            if (_opcoes.AtrasoInicial > TimeSpan.Zero)
            {
                await Task.Delay(_opcoes.AtrasoInicial, _relogio, ct).ConfigureAwait(false);
            }

            return await _reindexar.ExecutarAsync(new Relato(this), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return ResumoDaReindexacao.Vazio with { Cancelada = true };
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Defeito inesperado: o app continua sem a reindexacao desta abertura.
            _log.LogError(e, "Reindexacao: a fila terminou por um erro inesperado.");
            return ResumoDaReindexacao.Vazio with { ComErro = 1 };
        }
    }

    private void Publicar(ProgressoDaReindexacao progresso)
    {
        lock (_trava)
        {
            _ultimo = progresso;
        }

        var tratadores = ProgressoMudou;
        if (tratadores is null)
        {
            return;
        }

        foreach (var tratador in tratadores.GetInvocationList().Cast<EventHandler<ProgressoDaReindexacao>>())
        {
            try
            {
                tratador(this, progresso);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // Defeito num ouvinte nao pode derrubar a fila nem impedir os outros ouvintes.
                _log.LogError(e, "Reindexacao: um ouvinte do progresso falhou.");
            }
        }
    }

    private sealed class Relato(ReindexacaoEmSegundoPlano dono) : IProgress<ProgressoDaReindexacao>
    {
        public void Report(ProgressoDaReindexacao valor) => dono.Publicar(valor);
    }
}

/// <summary>Quando a fila comeca. O atraso da a vez a abertura do app (janela, Estante) antes de a fila abrir o banco e o extrator.</summary>
public sealed record OpcoesDaReindexacaoEmSegundoPlano
{
    public static OpcoesDaReindexacaoEmSegundoPlano Padrao { get; } = new();

    public TimeSpan AtrasoInicial { get; init; } = TimeSpan.FromSeconds(5);
}
