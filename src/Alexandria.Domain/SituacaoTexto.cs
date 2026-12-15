namespace Alexandria.Domain;

/// <summary>Estado do texto extraido do livro (mapeia para book_file.index_state, ARCHITECTURE 2.0).</summary>
public enum SituacaoTexto
{
    NaoIndexado,
    Ok,
    Parcial,
    SemCamadaDeTexto,
    ExtracaoFalhou,
}
