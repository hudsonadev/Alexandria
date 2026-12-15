using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Liga ou desliga o marcador de uma pagina (Ctrl+D, botao de marcador): sem marcador, cria um (UUID v7, instante do
/// <see cref="TimeProvider"/>); com marcador, remove. Cada chamada e UMA transacao curta (BEGIN IMMEDIATE) que confere o livro e a
/// pagina, alterna e le o conjunto novo: duas chamadas ao mesmo tempo na mesma pagina rodam uma depois da outra (nunca ha duas linhas
/// para o mesmo livro e pagina, nem erro de duplicata). Falhas esperadas: <c>livro_nao_encontrado</c>, <c>marcador_pagina_invalida</c>
/// (pagina maior que o total do livro), <c>falha_ao_gravar</c> (nada foi alterado).
/// </summary>
public interface IAlternarMarcador
{
    Task<Resultado<EstadoDoMarcador>> ExecutarAsync(LivroId livro, NumeroPagina pagina, CancellationToken ct);
}
