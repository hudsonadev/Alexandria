using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>O que a selecao cobre numa pagina: retangulos normalizados (espaco sem rotacao, ARCHITECTURE 3.4) e a citacao.</summary>
public sealed record TrechoParaDestacar(NumeroPagina Pagina, IReadOnlyList<RetanguloNormalizado> Retangulos, string Citacao);

/// <summary>
/// O que "Destacar" fez. <see cref="Criados"/> sao os destaques novos (um por pagina, na ordem das paginas); <see cref="Repetidos"/> conta as
/// paginas que NAO viraram destaque porque o trecho ja estava destacado (<see cref="CriarDestaque.LimiteDeRepeticao"/>). Chamar duas vezes
/// com a mesma selecao da sucesso na segunda, com <see cref="Criados"/> vazio. <see cref="TotalNoLivro"/> e a contagem do painel depois da gravacao.
/// </summary>
public sealed record ResultadoDoDestaque(IReadOnlyList<Destaque> Criados, int Repetidos, int TotalNoLivro);

/// <summary>
/// Destaca o que o viewer selecionou (E4-2, RF-009): um destaque POR PAGINA da selecao, todos na MESMA transacao (BEGIN IMMEDIATE), cor
/// "gold". O viewer ja descreve a selecao (<c>PodeGravar</c>), mas nada do que vem dele e confiavel: o caso de uso confere tudo de novo.
/// Regras: 1 a 2 paginas, adjacentes e crescentes; cada pagina de 1 ao total do livro; 1 a 500 retangulos; citacao nao vazia e no
/// maximo <see cref="LimitesDeDestaque.CaracteresDaCitacao"/>; no maximo <see cref="LimitesDeDestaque.PorLivro"/> destaques no livro.
/// Repeticao e sobreposicao: ver <see cref="CriarDestaque"/>. Falhas esperadas (nada e gravado): <c>livro_nao_encontrado</c>,
/// <c>destaque_selecao_invalida</c>, <c>destaque_pagina_invalida</c>, <c>destaque_limite_do_livro</c>, <c>falha_ao_gravar</c>.
/// </summary>
public interface ICriarDestaque
{
    Task<Resultado<ResultadoDoDestaque>> ExecutarAsync(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, CancellationToken ct);
}
