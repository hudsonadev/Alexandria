namespace Alexandria.Desktop.Servicos;

/// <summary>
/// Porta para a thread da interface (ARCHITECTURE 1.2: ViewModels nao usam Dispatcher). No app e o Dispatcher do WPF;
/// nos testes, uma implementacao que executa na hora.
/// </summary>
public interface IDespachanteDaUi
{
    /// <summary>Enfileira a acao na thread da interface, preservando a ordem dos pedidos. Nao espera.</summary>
    void Postar(Action acao);

    /// <summary>Executa na thread da interface e devolve o resultado quando a tarefa interna terminar.</summary>
    Task<T> ExecutarAsync<T>(Func<Task<T>> funcao);
}
