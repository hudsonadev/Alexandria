using Alexandria.Application.Persistencia;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Le o texto de um PDF e o deixa pronto para o indice (ARCHITECTURE 2.4, passo 6 de 4.1): extrai pelo <see cref="IExtratorDePaginas"/>, normaliza,
/// classifica cada pagina e o livro, e recupera de queda do extrator (4.3). NAO toca no banco: quem grava (a importacao ou
/// <see cref="IExtrairEIndexarLivro"/>) o faz numa unica transacao depois que isto termina. Falha do extrator nunca vira excecao nem derruba quem chama:
/// volta como <see cref="TextoPreparado"/> com <c>ExtracaoFalhou</c>. So o cancelamento lanca (<see cref="OperationCanceledException"/>).
/// </summary>
public interface IExtrairTextoDoPdf
{
    /// <param name="caminhoPdf">Caminho absoluto do PDF (o staging na importacao, o arquivo gerenciado na reindexacao).</param>
    /// <param name="totalDePaginas">Paginas do documento conforme a inspecao ja feita; confere com a do extrator e dimensiona o progresso.</param>
    Task<TextoPreparado> ExecutarAsync(string caminhoPdf, int totalDePaginas, IProgress<ProgressoExtracao>? progresso, CancellationToken ct);
}

/// <summary>
/// O texto do livro pronto para gravar: so as paginas com texto utilizavel (<see cref="PaginaIndexada"/>), o resumo (situacao, causa, contagens, versoes)
/// e quantas vezes o extrator precisou ser reiniciado. Em <c>ExtracaoFalhou</c> por falha do extrator <see cref="Paginas"/> vem VAZIA.
/// </summary>
public sealed record TextoPreparado(IReadOnlyList<PaginaIndexada> Paginas, ResumoDoIndice Resumo, int Reinicios);
