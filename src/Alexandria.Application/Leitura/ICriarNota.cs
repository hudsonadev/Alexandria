using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Cria notas (RF-010, E4-3) de tres jeitos. Todas nascem com corpo vazio (o leitor abre a edicao e o autosave grava o texto). Nada do que
/// vem do viewer e confiavel: tudo e conferido de novo. Falhas esperadas (nada e gravado): <c>livro_nao_encontrado</c>,
/// <c>nota_limite_do_livro</c>, <c>falha_ao_gravar</c> e as de cada metodo.
/// </summary>
public interface ICriarNota
{
    /// <summary>
    /// "Anotar" a selecao: cria o(s) destaque(s) como <see cref="ICriarDestaque"/> (mesmas regras e limites, incluindo repeticao) e UMA nota
    /// ligada ao destaque da PRIMEIRA pagina da selecao, tudo na mesma transacao (BEGIN IMMEDIATE): ou entra tudo ou nada. Selecao de 2
    /// paginas: dois destaques, uma nota, na pagina da primeira (a nota e do trecho que a pessoa quis comentar e o gatilho do banco exige
    /// a mesma pagina). Se o trecho da primeira pagina ja estava destacado, a nota liga ao destaque existente que o cobre; se este ja tem
    /// nota, nao cria nada e devolve a existente (<see cref="NotaDaSelecao.Nova"/> falso). Falhas extras: <c>destaque_selecao_invalida</c>,
    /// <c>destaque_pagina_invalida</c>, <c>destaque_limite_do_livro</c>.
    /// </summary>
    Task<Resultado<NotaDaSelecao>> DeSelecaoAsync(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, CancellationToken ct);

    /// <summary>
    /// Nota de PAGINA solta (sem destaque): funciona em PDF sem texto. Mais de uma por pagina e permitido. Falha extra:
    /// <c>nota_pagina_invalida</c> (pagina fora de 1 ao total do livro).
    /// </summary>
    Task<Resultado<NotaObtida>> DePaginaAsync(LivroId livro, NumeroPagina pagina, CancellationToken ct);

    /// <summary>
    /// Nota para um destaque que ainda nao tem. Idempotente: se o destaque ja tem nota devolve a existente (<see cref="NotaObtida.Nova"/>
    /// falso). Falha extra: <c>nota_destaque_nao_encontrado</c>.
    /// </summary>
    Task<Resultado<NotaObtida>> DoDestaqueAsync(LivroId livro, Guid destaqueId, CancellationToken ct);
}

/// <summary>
/// Troca o corpo da nota (autosave). O corpo e gravado como veio (sem trim): aceita vazio, ate <see cref="LimitesDeNota.CaracteresDoCorpo"/>,
/// sem caractere de controle alem de quebra de linha e tabulacao. Atualiza <c>updated_at</c>. Gravar o mesmo texto de novo e sucesso.
/// Falhas esperadas: <c>livro_nao_encontrado</c>, <c>nota_nao_encontrada</c>, <c>nota_corpo_longo_demais</c>, <c>nota_corpo_invalido</c>,
/// <c>falha_ao_gravar</c> (nada foi alterado).
/// </summary>
public interface IAtualizarNota
{
    Task<Resultado<NotaDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, string corpo, CancellationToken ct);
}

/// <summary>
/// Exclui a nota (o destaque ligado permanece, Q-07). Idempotente: nota que ja nao existe tambem e sucesso. Devolve a lista nova do livro.
/// Falhas esperadas: <c>livro_nao_encontrado</c> e <c>falha_ao_gravar</c> (nada foi alterado).
/// </summary>
public interface IExcluirNota
{
    Task<Resultado<NotasDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, CancellationToken ct);
}

/// <summary>
/// As notas do livro (so leitura), em ordem estavel (pagina, criacao, id), cada uma com pagina, destaque ligado, citacao dele e datas.
/// Falhas esperadas: <c>livro_nao_encontrado</c> e <c>falha_ao_ler</c>.
/// </summary>
public interface IListarNotasDoLivro
{
    Task<Resultado<NotasDoLivro>> ExecutarAsync(LivroId livro, CancellationToken ct);
}
