using Alexandria.Application.Leitura;
using Alexandria.Domain;

namespace Alexandria.Application.Persistencia;

/// <summary>
/// Leitura de notas (tabela note, DATA-MODEL 2.6). Cada chamada usa a sua propria conexao de leitura (WAL). Falha esperada do banco
/// lanca <see cref="FalhaDePersistenciaException"/>.
/// </summary>
public interface IConsultasDeNotas
{
    /// <summary>
    /// As notas do livro em ORDEM ESTAVEL: pagina, instante de criacao e id (UUID v7), cada uma com a citacao do destaque ligado (se houver).
    /// Livro inexistente devolve lista vazia. Linha que o dominio nao aceita (dado ruim) e pulada, nunca derruba a leitura.
    /// </summary>
    Task<IReadOnlyList<NotaDoLivro>> ListarAsync(LivroId id, CancellationToken ct);
}

/// <summary>Escrita de notas dentro de uma <see cref="IUnidadeDeTrabalho"/> (ARCHITECTURE 2.7). So vale se a unidade for confirmada.</summary>
public interface IRepositorioNotas : IConsultasDeNotas
{
    /// <summary>
    /// Grava a nota. O livro tem de existir e a pagina ja deve estar validada. Se a nota e de destaque, o destaque tem de ser do mesmo livro
    /// e da mesma pagina (o gatilho do banco recusa) e nao ter outra nota (indice unico): violacao vira <see cref="FalhaDePersistenciaException"/>.
    /// </summary>
    Task InserirAsync(Anotacao nota, CancellationToken ct);

    /// <summary>A nota do livro com esse id, ou nulo se nao existe (ou e de outro livro).</summary>
    Task<NotaDoLivro?> ObterAsync(LivroId livro, Guid notaId, CancellationToken ct);

    /// <summary>A nota ligada a esse destaque (no maximo uma, pelo indice unico), ou nulo.</summary>
    Task<NotaDoLivro?> ObterDoDestaqueAsync(LivroId livro, Guid destaqueId, CancellationToken ct);

    /// <summary>Quantas notas o livro tem.</summary>
    Task<int> ContarAsync(LivroId livro, CancellationToken ct);

    /// <summary>
    /// Troca o corpo da nota e o <c>updated_at</c> (nunca antes do <c>created_at</c>). Devolve false se a nota nao existe neste livro.
    /// O corpo ja vem validado pelo caso de uso.
    /// </summary>
    Task<bool> AtualizarCorpoAsync(LivroId livro, Guid notaId, string corpo, DateTimeOffset agora, CancellationToken ct);

    /// <summary>Exclui a nota pelo id, so se for do livro. O destaque ligado NAO e tocado. Devolve false se nao existe.</summary>
    Task<bool> ExcluirAsync(LivroId livro, Guid notaId, CancellationToken ct);
}
