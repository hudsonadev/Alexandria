using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>Arquivo que virou livro.</summary>
public sealed record ItemImportado(string NomeArquivo, Livro Livro);

/// <summary>Arquivo pulado por ser repetido; <see cref="TituloDoExistente"/> e o livro que ja estava na biblioteca.</summary>
public sealed record ItemPulado(string NomeArquivo, string TituloDoExistente);

/// <summary>Arquivo que nao entrou por falha, com o codigo tipado (sem caminho absoluto).</summary>
public sealed record FalhaDoItem(string NomeArquivo, CodigoErro Codigo);

/// <summary>
/// Resultado do lote para a UI (barra, aviso de DEC-014). So nomes de arquivo, nunca caminho absoluto.
/// <see cref="NaoImportadosPorCancelamento"/> lista o item que estava em andamento e os que nao chegaram a comecar.
/// </summary>
public sealed record ResumoDoLote(
    int Total,
    IReadOnlyList<ItemImportado> Importados,
    IReadOnlyList<ItemPulado> PuladosPorDuplicata,
    IReadOnlyList<FalhaDoItem> Falhas,
    IReadOnlyList<string> NaoImportadosPorCancelamento,
    int CaminhosRepetidosIgnorados)
{
    public bool Cancelado => NaoImportadosPorCancelamento.Count > 0;

    /// <summary>DEC-014: o aviso de fim de importacao so aparece se houve pulados ou falhas.</summary>
    public bool PrecisaAviso => PuladosPorDuplicata.Count > 0 || Falhas.Count > 0;
}

public enum FaseDoItem
{
    Copiando,
    Inspecionando,

    /// <summary>Lendo o texto do PDF (E5-2). Sem percentual por enquanto: a Estante o mostra como "importando" ate o E5-4.</summary>
    Extraindo,
    Gravando,

    /// <summary>Esperando a resposta do usuario sobre o repetido.</summary>
    AguardandoDecisao,

    /// <summary>O item terminou (importado, pulado ou falho); as contagens ja o incluem.</summary>
    Concluido,
}

/// <summary>
/// Andamento estruturado. <see cref="Indice"/> e de 1 a <see cref="Total"/>. As contagens so crescem.
/// <see cref="UltimaFalha"/> e preenchida no relatorio logo depois de um item falhar.
/// </summary>
public sealed record ProgressoDoLote(
    EstadoDoLote Estado,
    int Indice,
    int Total,
    string NomeArquivo,
    FaseDoItem Fase,
    long BytesCopiados,
    int Importados,
    int DuplicatasPuladas,
    int Falhas,
    FalhaDoItem? UltimaFalha);
