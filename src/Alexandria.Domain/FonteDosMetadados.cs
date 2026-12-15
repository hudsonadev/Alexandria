namespace Alexandria.Domain;

/// <summary>De onde vem o titulo/autor atual do livro (mapeia para book.meta_source, DATA-MODEL 2.1; DEC-006).</summary>
public enum FonteDosMetadados
{
    /// <summary>O titulo veio do dicionario Info do PDF (meta_source = 'pdf').</summary>
    Pdf,

    /// <summary>O titulo e o nome do arquivo, limpo (meta_source = 'filename').</summary>
    NomeDoArquivo,

    /// <summary>O gestor corrigiu a mao; nunca e sobrescrito por leitura automatica (meta_source = 'manual').</summary>
    Manual,
}
