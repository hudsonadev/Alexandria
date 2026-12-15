namespace Alexandria.Application.Persistencia;

/// <summary>
/// Falha esperada do banco (disco cheio, bloqueado, E/S, restricao violada) vista pela Application sem conhecer o
/// SQLite. A mensagem nunca leva caminho nem SQL com dados; a causa original fica em <see cref="Exception.InnerException"/>
/// para o log. Qualquer outra excecao vinda do banco e defeito e nao e convertida.
/// </summary>
public sealed class FalhaDePersistenciaException : Exception
{
    public FalhaDePersistenciaException(string mensagem, Exception? causa = null)
        : base(mensagem, causa)
    {
    }
}
