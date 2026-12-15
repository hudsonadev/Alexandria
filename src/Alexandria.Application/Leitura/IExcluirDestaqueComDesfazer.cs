using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Exclui um destaque como <see cref="IExcluirDestaque"/> (mesma transacao, mesmas regras, mesmas falhas, idempotente) e DEVOLVE a linha como estava
/// (<see cref="InstantaneoDeDestaque"/>), lida na mesma transacao e antes de apagar, para a interface oferecer o desfazer de 5 s (E7-5, A-05).
/// Quem escolhe se oferece o desfazer e a interface: so quando <see cref="ExclusaoDeDestaque.PodeDesfazer"/>. Falhas: <c>livro_nao_encontrado</c> e
/// <c>falha_ao_gravar</c> (nada foi alterado). E uma escrita de conteudo: passa pela guarda do backup.
/// </summary>
public interface IExcluirDestaqueComDesfazer
{
    Task<Resultado<ExclusaoDeDestaque>> ExecutarAsync(LivroId livro, Guid destaqueId, CancellationToken ct);
}
