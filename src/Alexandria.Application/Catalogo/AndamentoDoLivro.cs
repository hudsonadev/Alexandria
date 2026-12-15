namespace Alexandria.Application.Catalogo;

/// <summary>Fase de um livro dentro da importacao. <see cref="Extraindo"/> (E5-2) so existe quando a importacao tem o extrator de texto (ARCHITECTURE 4.1, passo 6).</summary>
public enum FaseDaImportacao
{
    Copiando,
    Inspecionando,
    Extraindo,
    Gravando,
}

/// <summary>
/// Andamento de UM livro: a fase e, enquanto copia, os bytes ja copiados (nunca diminui dentro de uma copia). Enquanto extrai, as paginas ja resolvidas
/// e o total (<see cref="PaginasExtraidas"/> e <see cref="TotalDePaginas"/>; zero nas outras fases).
/// </summary>
public readonly record struct AndamentoDoLivro(FaseDaImportacao Fase, long BytesCopiados, int PaginasExtraidas = 0, int TotalDePaginas = 0);
