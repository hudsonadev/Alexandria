namespace Alexandria.Application.Extracao;

/// <summary>
/// Andamento da extracao de UM livro (ARCHITECTURE 2.4): paginas ja resolvidas (entregues pelo extrator ou puladas depois de uma queda)
/// sobre o total do livro. Nunca diminui. Os relatos sao espacados (no maximo ~10 por segundo, ARCHITECTURE 4.1), mas o ultimo (todas as paginas) sempre sai.
/// </summary>
public readonly record struct ProgressoExtracao(int PaginasProcessadas, int TotalDePaginas)
{
    /// <summary>0 a 100.</summary>
    public int Percentual => TotalDePaginas < 1 ? 0 : Math.Clamp((int)(100L * PaginasProcessadas / TotalDePaginas), 0, 100);
}
