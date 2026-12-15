using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Exclui um destaque (RF-009). Idempotente: destaque que ja nao existe tambem e sucesso. Devolve a lista nova do livro. A nota do destaque,
/// se houver (E4-3), NAO e apagada: vira nota de pagina (<c>note.highlight_id</c> SET NULL, DEC-018 D1); quem confirma com o usuario e a UI.
/// Falhas esperadas: <c>livro_nao_encontrado</c> e <c>falha_ao_gravar</c> (nada foi alterado).
/// </summary>
public interface IExcluirDestaque
{
    Task<Resultado<DestaquesDoLivro>> ExecutarAsync(LivroId livro, Guid destaqueId, CancellationToken ct);
}
