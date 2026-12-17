using Alexandria.Application.Catalogo.Metadados;
using Alexandria.Domain;

namespace Alexandria.Application.Persistencia;

/// <summary>
/// Repositorio de livros dentro de uma <see cref="IUnidadeDeTrabalho"/>. <c>Livro</c> e gravado em duas tabelas
/// (book e book_file) na mesma transacao.
/// </summary>
public interface IRepositorioLivros : IConsultasDeLivros
{
    /// <summary>Insere o livro e o seu arquivo. O livro novo nao tem leitura (<c>UltimaLeituraEm</c> nulo).</summary>
    Task AdicionarAsync(Livro livro, CancellationToken ct);

    /// <summary>
    /// Correcao manual (RF-003): grava titulo e autor, recalcula title_sort, author_sort e search_key (com a editora que o
    /// livro ja tem) e marca a fonte como <see cref="FonteDosMetadados.Manual"/>. updated_at e do gatilho do banco.
    /// Devolve false se o livro nao existe. Titulo ja deve vir higienizado e nao vazio (defeito de quem chama se nao vier).
    /// </summary>
    Task<bool> AtualizarMetadadosManuaisAsync(LivroId id, string titulo, string? autor, CancellationToken ct);

    /// <summary>
    /// Aplica metadados lidos automaticamente (PDF ou nome do arquivo) SOMENTE se o livro nao foi corrigido a mao: a edicao
    /// manual nunca e sobrescrita (DEC-006). Devolve false, sem alterar nada, se o livro e manual ou nao existe.
    /// <paramref name="metadados"/> nunca tem fonte <see cref="FonteDosMetadados.Manual"/> (defeito se tiver).
    /// </summary>
    Task<bool> AplicarMetadadosAutomaticosAsync(LivroId id, MetadadosResolvidos metadados, CancellationToken ct);

    /// <summary>
    /// Remove o livro; o banco leva em cascata arquivo, posicao, marcadores, destaques, notas e o texto indexado (DEC-018 D1).
    /// So some se a unidade de trabalho for confirmada. Devolve false se o livro nao existe. Nunca toca em arquivo.
    /// </summary>
    Task<bool> RemoverAsync(LivroId id, CancellationToken ct);

    /// <summary>
    /// Grava a escolha da capa (DEC-055): modo e pagina de uma vez, nada mais. Nao valida a pagina contra o total (e do caso de uso, que le o livro na mesma
    /// transacao). Devolve false se o livro nao existe.
    /// </summary>
    Task<bool> DefinirCapaAsync(LivroId id, EscolhaDaCapa capa, CancellationToken ct);
}
