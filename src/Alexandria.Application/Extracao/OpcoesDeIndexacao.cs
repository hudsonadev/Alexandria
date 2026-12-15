namespace Alexandria.Application.Extracao;

/// <summary>
/// Politica de recuperacao da extracao (ARCHITECTURE 4.3): quando o extrator cai, trava ou sai do protocolo no meio, o app o reinicia na pagina
/// seguinte a suspeita, ignorando a suspeita (que conta como pagina que falhou), no maximo <see cref="MaximoDeReinicios"/> vezes por livro.
/// Depois disso o livro fica com <c>ExtracaoFalhou</c> e NADA do texto lido e gravado (nao existe indice pela metade).
/// </summary>
public sealed record OpcoesDeIndexacao
{
    public static readonly OpcoesDeIndexacao Padrao = new();

    /// <summary>Reinicios do extrator por livro (ARCHITECTURE 4.3: "No maximo 3"). Zero desliga a recuperacao.</summary>
    public int MaximoDeReinicios { get; init; } = 3;

    /// <summary>Espaco minimo entre dois relatos de progresso (ARCHITECTURE 4.1: no maximo 10 por segundo).</summary>
    public TimeSpan IntervaloDoProgresso { get; init; } = TimeSpan.FromMilliseconds(100);

    public void Validar()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(MaximoDeReinicios);
        ArgumentOutOfRangeException.ThrowIfLessThan(IntervaloDoProgresso, TimeSpan.Zero);
    }
}
