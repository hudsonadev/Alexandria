using Alexandria.Domain;

namespace Alexandria.Application.Busca;

/// <summary>
/// Quanto do livro tem texto para buscar (E5-4, estado "parcial" do desenho: "18 das 340 paginas deste livro nao tem texto; nelas a busca nao encontra nada").
/// Vem das colunas que o indice ja guarda em <c>book_file</c> (<c>page_count</c>, <c>pages_with_text</c>, <c>pages_failed</c>): nenhuma leitura de pagina.
/// So existe quando o livro tem texto pesquisavel (Ok ou Parcial) e os contadores foram gravados (sempre que o texto foi lido ate o fim).
/// </summary>
/// <param name="Situacao">Ok ou Parcial (<see cref="SituacaoTexto.Parcial"/>: mais de 50% das paginas sem texto utilizavel, ou alguma pagina que falhou).</param>
/// <param name="TotalPaginas">Paginas do PDF (o "340").</param>
/// <param name="PaginasComTexto">Paginas que entraram no indice.</param>
/// <param name="PaginasFalhas">Paginas que o extrator nao conseguiu ler (ja contadas em <see cref="PaginasSemTexto"/>).</param>
public sealed record TextoDoLivro(SituacaoTexto Situacao, int TotalPaginas, int PaginasComTexto, int PaginasFalhas)
{
    /// <summary>O "18" do desenho: paginas em que a busca nao acha nada (vazias, escaneadas, ilegiveis e as que falharam).</summary>
    public int PaginasSemTexto => Math.Max(0, TotalPaginas - PaginasComTexto);

    /// <summary>A tela mostra a linha de aviso do estado "parcial" (situacao Parcial e ha paginas sem texto a citar).</summary>
    public bool EhParcial => Situacao == SituacaoTexto.Parcial && PaginasSemTexto > 0;

    /// <summary>Ha o que buscar: texto pesquisavel e ao menos uma pagina com texto.</summary>
    public bool BuscaPossivel => (Situacao is SituacaoTexto.Ok or SituacaoTexto.Parcial) && PaginasComTexto > 0;
}
