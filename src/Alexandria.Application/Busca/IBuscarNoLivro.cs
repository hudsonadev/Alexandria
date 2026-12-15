using Alexandria.Domain;

namespace Alexandria.Application.Busca;

/// <summary>RF-011: busca dentro de UM livro (ARCHITECTURE 2.5). A busca em todos os livros e pos-MVP (DEC-013).</summary>
public interface IBuscarNoLivro
{
    /// <summary>Limite de ocorrencias devolvidas quando o chamador nao tem preferencia.</summary>
    const int LimitePadrao = 500;

    /// <summary>
    /// Quantas ocorrencias a lista do Leitor mostra (DEC-042, resposta 4 do gestor: "primeiras 200"). A tela passa este valor em <c>limite</c>; o padrao do contrato
    /// (<see cref="LimitePadrao"/>) NAO muda. Os totais e <see cref="ResultadoBusca.OcorrenciasPorPagina"/> cobrem o livro inteiro, qualquer que seja o limite.
    /// </summary>
    const int LimiteDaListaDoLeitor = 200;

    /// <summary>Teto do limite pedido (acima disso o pedido e reduzido): a lista e a memoria da tela tem fim.</summary>
    const int LimiteMaximo = 2000;

    /// <summary>
    /// Busca <paramref name="textoDigitado"/> no livro. Nunca lanca por texto hostil nem por livro sem busca (ha estado tipado); so lanca
    /// <see cref="OperationCanceledException"/> se <paramref name="ct"/> for cancelado. Devolve SO paginas do livro pedido. O trabalho e curto
    /// (ms), mas a API e assincrona e cancelavel: rodar fora da thread da UI e do E5-4.
    /// </summary>
    /// <param name="limite">Maximo de ocorrencias devolvidas (1 a <see cref="LimiteMaximo"/>; fora da faixa e ajustado). Os totais contam o livro inteiro.</param>
    /// <param name="prefixoNoUltimoTermo">Q-03 (ainda sem resposta do gestor): o ultimo termo vira prefixo (ver <see cref="IConstrutorDeConsultaFts.Construir"/>). Falso por padrao.</param>
    Task<ResultadoBusca> ExecutarAsync(LivroId id, string? textoDigitado, int limite, CancellationToken ct, bool prefixoNoUltimoTermo = false);

    /// <summary>
    /// Por que o livro esta sem busca por falha de leitura do texto (E5-5): a causa gravada quando a situacao do indice e <c>ExtracaoFalhou</c>. E uma leitura barata da
    /// linha do indice (sem consulta nem pagina). Devolve <see cref="Persistencia.CausaDoIndice.Nenhuma"/> se o livro nao existe, se nao esta mais em falha (foi
    /// reindexado) ou se o banco recusou a leitura (nunca lanca, so por cancelamento): a dica fica sem a linha da causa, como antes.
    /// </summary>
    Task<Persistencia.CausaDoIndice> CausaDaFalhaDeLeituraAsync(LivroId id, CancellationToken ct);

    /// <summary>
    /// A situacao do texto do livro (e a causa, se a leitura falhou) agora, para o Leitor reler o estado do indice quando a reindexacao em segundo plano termina o livro aberto
    /// (E5-5, A-07). Mesma leitura barata da linha do indice (sem consulta nem pagina). Devolve nulo se o livro nao existe ou se o banco recusou a leitura (nunca lanca, so por cancelamento).
    /// </summary>
    Task<SituacaoDoTextoDoLivro?> SituacaoDoTextoAsync(LivroId id, CancellationToken ct);
}

/// <summary>A situacao do texto de um livro e, em <see cref="SituacaoTexto.ExtracaoFalhou"/>, a causa gravada (<see cref="Persistencia.CausaDoIndice.Nenhuma"/> nos demais).</summary>
public sealed record SituacaoDoTextoDoLivro(SituacaoTexto Situacao, Persistencia.CausaDoIndice Causa);
