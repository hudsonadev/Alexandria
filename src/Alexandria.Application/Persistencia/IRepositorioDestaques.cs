using Alexandria.Domain;

namespace Alexandria.Application.Persistencia;

/// <summary>
/// Leitura de destaques (tabela highlight, DATA-MODEL 2.6 e 7.4). Cada chamada usa a sua propria conexao de leitura (WAL). Falha
/// esperada do banco lanca <see cref="FalhaDePersistenciaException"/>.
/// </summary>
public interface IConsultasDeDestaques
{
    /// <summary>
    /// Os destaques do livro em ORDEM ESTAVEL: pagina, instante de criacao e id (UUID v7). Livro inexistente devolve lista vazia.
    /// Linha que o dominio nao aceita (dado ruim: retangulo fora de [0,1], citacao vazia) e pulada, nunca derruba a leitura.
    /// </summary>
    Task<IReadOnlyList<Destaque>> ListarAsync(LivroId id, CancellationToken ct);
}

/// <summary>Escrita de destaques dentro de uma <see cref="IUnidadeDeTrabalho"/> (ARCHITECTURE 2.7). So vale se a unidade for confirmada.</summary>
public interface IRepositorioDestaques : IConsultasDeDestaques
{
    /// <summary>
    /// Grava o destaque (cor de paleta "gold", geometria versao 1) ancorado no hash do arquivo gerenciado. O livro tem de existir e a
    /// pagina ja deve estar validada (defeito de quem chama se nao estiver).
    /// </summary>
    Task InserirAsync(Destaque destaque, HashSha256 hashDoArquivo, CancellationToken ct);

    /// <summary>
    /// Exclui o destaque pelo id, so se for do livro. A nota que ele tiver NAO e apagada (<c>note.highlight_id</c> ON DELETE SET NULL,
    /// DEC-018 D1). Devolve false se nao existe.
    /// </summary>
    Task<bool> ExcluirAsync(LivroId livro, Guid destaqueId, CancellationToken ct);

    /// <summary>
    /// A linha inteira do destaque (E7-5), para o desfazer da exclusao; nulo se ele nao existe neste livro ou se a linha esta fora do que o dominio aceita
    /// (dado ruim). Marca se o destaque tem nota ligada.
    /// </summary>
    Task<Leitura.InstantaneoDeDestaque?> ObterInstantaneoAsync(LivroId livro, Guid destaqueId, CancellationToken ct);

    /// <summary>
    /// Regrava a linha do instantaneo com o MESMO id (INSERT explicito, sem tocar nas colunas que o instantaneo traz). Se ja existe um destaque com esse id:
    /// identico = <see cref="Leitura.ResultadoDaReinsercao.JaExistiaIgual"/>; diferente ou de outro livro = <see cref="Leitura.ResultadoDaReinsercao.Conflito"/>
    /// (nada e gravado). O livro precisa existir (defeito de quem chama se nao existir).
    /// </summary>
    Task<Leitura.ResultadoDaReinsercao> ReinserirAsync(Leitura.InstantaneoDeDestaque instantaneo, CancellationToken ct);
}
