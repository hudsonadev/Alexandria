namespace Alexandria.Infrastructure.Logs;

/// <summary>
/// Substitui a excecao original no pipeline do Serilog: mantem o nome do tipo e a pilha (permitidos pelo
/// ARCHITECTURE 6.6) mas com mensagens e caminhos de arquivo saneados, inclusive nas excecoes internas.
/// </summary>
public sealed class ExcecaoSaneada : Exception
{
    private readonly string _texto;

    public ExcecaoSaneada(Exception original)
        : base(SaneadorDeTexto.Sanear(original.Message))
    {
        ArgumentNullException.ThrowIfNull(original);
        TipoOriginal = original.GetType().FullName ?? original.GetType().Name;

        // ToString da original ja traz a cadeia de internas e as pilhas: sanea o conjunto de uma vez.
        _texto = SaneadorDeTexto.Sanear(original.ToString());
    }

    public string TipoOriginal { get; }

    public override string ToString() => _texto;
}
