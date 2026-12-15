using Alexandria.Application.Leitura;
using Alexandria.Domain;

namespace Alexandria.Application.Persistencia;

/// <summary>
/// Leitura de marcadores e das contagens do painel (tabela bookmark, DATA-MODEL 7.4). Cada chamada usa a sua propria conexao de
/// leitura (WAL). Falha esperada do banco lanca <see cref="FalhaDePersistenciaException"/>.
/// </summary>
public interface IConsultasDeMarcadores
{
    /// <summary>Os marcadores do livro por pagina crescente (no maximo um por pagina). Livro inexistente devolve lista vazia.</summary>
    Task<IReadOnlyList<Marcador>> ListarAsync(LivroId id, CancellationToken ct);

    /// <summary>Marcadores, destaques e notas do livro numa consulta so. Livro inexistente devolve zeros.</summary>
    Task<ContagensDoLivro> ContarAsync(LivroId id, CancellationToken ct);
}

/// <summary>Escrita de marcadores dentro de uma <see cref="IUnidadeDeTrabalho"/> (ARCHITECTURE 2.7). So vale se a unidade for confirmada.</summary>
public interface IRepositorioMarcadores : IConsultasDeMarcadores
{
    /// <summary>
    /// Liga/desliga: remove o marcador do livro naquela pagina se existe e devolve nulo; senao cria um (UUID v7, <paramref name="agora"/>)
    /// e o devolve. Dentro da transacao de escrita nao ha corrida: o par apagar-inserir e atomico. O livro tem de existir e a pagina
    /// ja deve estar validada (defeito de quem chama se nao estiver). Diverge da ARCHITECTURE 2.7 (devolvia bool) por precisar do id.
    /// </summary>
    Task<Marcador?> AlternarAsync(LivroId id, NumeroPagina pagina, DateTimeOffset agora, CancellationToken ct);

    /// <summary>Exclui o marcador pelo id, so se for do livro. Devolve false se nao existe.</summary>
    Task<bool> ExcluirAsync(LivroId livro, Guid marcadorId, CancellationToken ct);

    /// <summary>
    /// Grava de volta um marcador excluido (desfazer): mesmo id, pagina e data. Idempotente (INSERT OR IGNORE): se o id ja existe ou a
    /// pagina ja tem marcador, nada muda. Devolve true se inseriu. O livro tem de existir.
    /// </summary>
    Task<bool> ReinserirAsync(Marcador marcador, CancellationToken ct);
}
