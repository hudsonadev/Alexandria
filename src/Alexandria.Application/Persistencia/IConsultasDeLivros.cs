using Alexandria.Application.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Application.Persistencia;

/// <summary>
/// Leituras do catalogo (ARCHITECTURE 2.7). Cada chamada usa a sua propria conexao de leitura, sem esperar a escrita
/// em andamento (WAL). Falha esperada do banco lanca <see cref="FalhaDePersistenciaException"/>.
/// </summary>
public interface IConsultasDeLivros
{
    Task<Livro?> ObterAsync(LivroId id, CancellationToken ct);

    /// <summary>
    /// Livro com o hash igual (duplicata, DEC-003). O hash nao e unico no banco (o gestor pode escolher "importar outra
    /// copia"); com varios, devolve o mais antigo.
    /// </summary>
    Task<Livro?> ObterPorHashAsync(HashSha256 hash, CancellationToken ct);

    /// <summary>Todos os livros completos, do mais recente para o mais antigo (importacao). A Estante usa <see cref="ListarResumosAsync"/>.</summary>
    Task<IReadOnlyList<Livro>> ListarAsync(CancellationToken ct);

    /// <summary>Total de livros na biblioteca, sem filtro.</summary>
    Task<int> ContarAsync(CancellationToken ct);

    /// <summary>A Estante (E2-6a): busca, ordenacao total e estavel, e paginacao conforme a consulta.</summary>
    Task<IReadOnlyList<LivroResumo>> ListarResumosAsync(ConsultaLivros consulta, CancellationToken ct);

    /// <summary>Quantos livros casam com o texto (mesma regra de <see cref="ListarResumosAsync"/>, sem limite). Texto vazio = todos.</summary>
    Task<int> ContarCorrespondentesAsync(string? texto, CancellationToken ct);

    /// <summary>O livro lido mais recentemente (faixa Continuar), ou nulo se nenhum foi aberto.</summary>
    Task<LivroResumo?> ObterUltimoLidoAsync(CancellationToken ct);

    /// <summary>O que sai junto com o livro na remocao (previa). Livro inexistente devolve zeros.</summary>
    Task<ContagemRemocao> ContarDependentesAsync(LivroId id, CancellationToken ct);
}
