namespace Alexandria.Desktop.Composicao;

public enum DecisaoDeFalhaGeral
{
    /// <summary>"O ALEXANDRIA encontrou um erro": o aplicativo segue aberto.</summary>
    Continuar,

    /// <summary>"O ALEXANDRIA precisa fechar": o aplicativo encerra depois do dialogo.</summary>
    Fechar,
}

/// <summary>
/// Quando uma excecao do Dispatcher deixa o app continuar e quando ele precisa fechar (PARTIDA.md 10.4: criterio da Hefesto).
/// Fecha se a excecao e fatal (falta de memoria) ou se esta e a terceira em 30 s: um app que falha em laco nao e seguro de continuar.
/// </summary>
public sealed class PoliticaDeFalhaGeral(TimeProvider relogio)
{
    public const int LimiteDeFalhasNaJanela = 3;
    public static readonly TimeSpan Janela = TimeSpan.FromSeconds(30);

    private readonly Queue<DateTimeOffset> _falhas = new();

    public DecisaoDeFalhaGeral Registrar(Exception excecao)
    {
        ArgumentNullException.ThrowIfNull(excecao);
        var agora = relogio.GetUtcNow();
        _falhas.Enqueue(agora);
        while (_falhas.Count > 0 && agora - _falhas.Peek() > Janela)
        {
            _falhas.Dequeue();
        }

        return excecao is OutOfMemoryException or AccessViolationException or InsufficientExecutionStackException
            || _falhas.Count >= LimiteDeFalhasNaJanela
            ? DecisaoDeFalhaGeral.Fechar
            : DecisaoDeFalhaGeral.Continuar;
    }
}
