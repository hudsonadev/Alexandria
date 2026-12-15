using Alexandria.Application.Busca;
using Alexandria.Domain;

namespace Alexandria.Application.Persistencia;

/// <summary>
/// A busca de BAIXO nivel no indice (ARCHITECTURE 2.7: "paginas + texto marcado"), em conexao PROPRIA de leitura e transacao de leitura (um retrato so do banco):
/// nao espera a escrita em andamento (WAL) e nao pega a trava de escrita, ao contrario de <see cref="IIndiceTexto"/>, que vive dentro da unidade de trabalho.
/// DESVIO da 2.7 (relatado no E5-3): a busca nao entra em <see cref="IIndiceTexto"/> por isso. Falha esperada do banco lanca <see cref="FalhaDePersistenciaException"/>.
/// </summary>
public interface IConsultasDoIndice
{
    /// <summary>
    /// Paginas DO LIVRO pedido que casam com <paramref name="consulta"/> (nunca de outro livro). Devolve nulo se o livro nao existe. Se o livro nao tem texto
    /// pesquisavel (situacao diferente de Ok e Parcial) devolve so a situacao, sem consultar paginas. <paramref name="consulta"/> vazia nao e valida (quem chama nao consulta).
    /// </summary>
    /// <param name="limiteDeOcorrencias">Quantas ocorrencias o chamador quer ver: o texto marcado vem so das primeiras paginas que somam isso; as contagens vem de todas.</param>
    Task<PaginasEncontradas?> BuscarAsync(LivroId id, ConsultaFts consulta, int limiteDeOcorrencias, CancellationToken ct);

    /// <summary>
    /// O que o livro guarda sobre o seu indice (so a linha de <c>book_file</c>: nenhuma pagina, nenhum MATCH). Barata. Devolve nulo se o livro nao existe.
    /// Serve a quem so precisa saber o estado e a causa (a dica do Leitor) sem fingir uma busca.
    /// </summary>
    Task<SituacaoDoIndiceDoLivro?> ObterSituacaoAsync(LivroId id, CancellationToken ct);

    /// <summary>A situacao do indice de TODOS os livros, em ordem estavel (id do livro, que e a ordem de importacao). Base da fila de reindexacao (E5-5).</summary>
    Task<IReadOnlyList<SituacaoDoIndiceDoLivro>> ListarSituacoesAsync(CancellationToken ct);
}

/// <summary>
/// A linha do indice de um livro (<c>book_file</c>): situacao, causa (so em <c>ExtracaoFalhou</c>, ou paginas com erro) e as versoes com que foi feito
/// (nulas se nada foi lido ate o fim). Sem caminho nem texto.
/// </summary>
public sealed record SituacaoDoIndiceDoLivro(
    LivroId Id, SituacaoTexto Situacao, CausaDoIndice Causa, string? Extrator, string? VersaoDoExtrator, int? VersaoDoNormalizador);

/// <summary>Quantas ocorrencias a pagina tem (contadas pelo MESMO tokenizador do indice).</summary>
public sealed record ContagemDaPagina(int Pagina, int Ocorrencias);

/// <summary>Uma pagina com o texto normalizado e cada ocorrencia entre <see cref="OcorrenciasNoTexto.Inicio"/> e <see cref="OcorrenciasNoTexto.Fim"/> (o <c>highlight()</c> do FTS5).</summary>
public sealed record PaginaEncontrada(int Pagina, string TextoMarcado);

/// <summary>
/// O que a leitura achou. <see cref="Contagens"/> cobre TODAS as paginas que casam (em ordem de pagina); <see cref="Paginas"/> so as primeiras, ate somar o limite.
/// <see cref="Texto"/> (E5-4) traz os contadores que o indice ja guarda em <c>book_file</c> (nulo se o livro nao tem texto pesquisavel ou os contadores nao foram gravados).
/// </summary>
public sealed record PaginasEncontradas(SituacaoTexto Situacao, CausaDoIndice Causa, IReadOnlyList<ContagemDaPagina> Contagens, IReadOnlyList<PaginaEncontrada> Paginas, TextoDoLivro? Texto = null)
{
    /// <summary>O livro tem texto para buscar (Ok ou Parcial).</summary>
    public bool Pesquisavel => Situacao is SituacaoTexto.Ok or SituacaoTexto.Parcial;
}
