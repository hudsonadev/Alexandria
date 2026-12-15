using Alexandria.Domain;

namespace Alexandria.Application.Persistencia;

/// <summary>
/// Leitura da ultima posicao de leitura de um livro (tabela reading_progress, DATA-MODEL 2.7). Cada chamada usa a sua propria
/// conexao de leitura (WAL). Falha esperada do banco lanca <see cref="FalhaDePersistenciaException"/>.
/// </summary>
public interface IConsultasDePosicoes
{
    /// <summary>A posicao salva do livro, ou nulo se ele nunca foi aberto (ou nao existe).</summary>
    Task<PosicaoLeitura?> ObterAsync(LivroId id, CancellationToken ct);
}

/// <summary>Escrita da posicao, dentro de uma <see cref="IUnidadeDeTrabalho"/> (ARCHITECTURE 2.7).</summary>
public interface IRepositorioPosicoes : IConsultasDePosicoes
{
    /// <summary>
    /// Upsert (uma linha por livro): a linha nasce na primeira gravacao e as seguintes a substituem por inteiro, inclusive
    /// <c>last_read_at</c>. O livro tem de existir (defeito de quem chama se nao existir: a chave estrangeira recusa).
    /// So vale se a unidade de trabalho for confirmada.
    /// </summary>
    Task SalvarAsync(PosicaoLeitura posicao, CancellationToken ct);
}
