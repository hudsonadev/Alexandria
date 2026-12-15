using System.Windows.Threading;

namespace Alexandria.Desktop.Servicos;

/// <summary>Despachante sobre o <see cref="Dispatcher"/> da aplicacao (criado na thread da interface).</summary>
public sealed class DespachanteWpf : IDespachanteDaUi
{
    private readonly Dispatcher _dispatcher;

    public DespachanteWpf(Dispatcher dispatcher) => _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    public DespachanteWpf() : this(Dispatcher.CurrentDispatcher)
    {
    }

    public void Postar(Action acao)
    {
        ArgumentNullException.ThrowIfNull(acao);
        if (_dispatcher.HasShutdownStarted)
        {
            return;
        }

        _dispatcher.BeginInvoke(acao);
    }

    public Task<T> ExecutarAsync<T>(Func<Task<T>> funcao)
    {
        ArgumentNullException.ThrowIfNull(funcao);
        return _dispatcher.InvokeAsync(funcao).Task.Unwrap();
    }
}
