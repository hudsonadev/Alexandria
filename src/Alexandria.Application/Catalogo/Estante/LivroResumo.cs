using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// O que a Estante mostra de um livro (ARCHITECTURE 2.1): titulo, autor e progresso, sem os campos que so o leitor usa.
/// <see cref="PaginaAtual"/> e a ultima pagina lida (nulo = nunca aberto); o progresso e pagina / total (DEC-021, Q-05).
/// </summary>
public sealed record LivroResumo(
    LivroId Id,
    string Titulo,
    string? Autor,
    int TotalPaginas,
    SituacaoTexto SituacaoTexto,
    DateTimeOffset ImportadoEm,
    DateTimeOffset? UltimaLeituraEm,
    int? PaginaAtual)
{
    /// <summary>Percentual lido, de 0 a 100, arredondado (112 de 340 = 33). Livro nunca aberto vale 0.</summary>
    public int PercentualLido => PaginaAtual is not { } pagina || TotalPaginas < 1
        ? 0
        : Math.Clamp((int)Math.Round(100.0 * pagina / TotalPaginas, MidpointRounding.AwayFromZero), 0, 100);

    /// <summary>
    /// O arquivo PDF do livro nao esta mais em <c>dados\livros</c> (ex.: backup restaurado sem o PDF). Preenchido por <see cref="IConsultarEstante"/> ao carregar
    /// a lista (uma checagem de existencia por livro exibido, fora da thread da interface, com cache curto); false em qualquer outro caminho.
    /// </summary>
    public bool PdfAusente { get; init; }

    /// <summary>
    /// O PDF existe, mas e diferente do que entrou na biblioteca (E7-5): tamanho diferente do registrado, ou uma conferencia guardada pela ultima abertura
    /// com hash diferente. Marcacao barata (sem calcular hash na Estante), preenchida por <see cref="IConsultarEstante"/>; dura enquanto o arquivo for
    /// diferente do importado, ENQUANTO a pessoa dispensou ou nao a faixa do Leitor. Nunca vale junto com <see cref="PdfAusente"/>.
    /// </summary>
    public bool PdfAlterado { get; init; }

    /// <summary>Escolha da capa do livro (DEC-055); padrao: pagina 1. Preenchida pela consulta da Estante.</summary>
    public EscolhaDaCapa Capa { get; init; }
}
