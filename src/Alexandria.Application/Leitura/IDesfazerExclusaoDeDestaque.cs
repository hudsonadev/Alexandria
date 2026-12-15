using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Desfaz a exclusao de um destaque (E7-5, A-05): regrava, numa transacao so, a MESMA linha (mesmo id, retangulos, citacao, prefixo e sufixo, cor, hash
/// de ancora, estado da ancora e <c>created_at</c>) a partir do <see cref="InstantaneoDeDestaque"/> que <see cref="IExcluirDestaqueComDesfazer"/>
/// devolveu. Devolve a lista nova de destaques do livro. Idempotente: se o mesmo destaque ja esta no banco (desfazer repetido), e sucesso e nada muda.
/// O prazo de 5 s, a pausa com o mouse e a regra "criar outro destaque na mesma pagina fecha o desfazer" sao da interface: este caso de uso nao olha
/// relogio nem confere a pagina. Falhas (nada e gravado):
/// <c>livro_nao_encontrado</c> (o livro foi removido), <c>destaque_ja_existe</c> (o id esta ocupado por outro destaque), <c>destaque_desfazer_indisponivel</c>
/// (o destaque tinha nota), <c>destaque_pagina_invalida</c>, <c>destaque_limite_do_livro</c> e <c>falha_ao_gravar</c>.
/// </summary>
public interface IDesfazerExclusaoDeDestaque
{
    Task<Resultado<DestaquesDoLivro>> ExecutarAsync(InstantaneoDeDestaque instantaneo, CancellationToken ct);
}
