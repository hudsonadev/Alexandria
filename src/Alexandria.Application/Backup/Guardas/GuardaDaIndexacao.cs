using Alexandria.Application.Extracao;
using Alexandria.Domain;

namespace Alexandria.Application.Backup.Guardas;

/// <summary>
/// Guarda (decorador) da reindexacao de um livro (E5-5). Decisao: conta como escrita ESTRUTURAL, como a importacao (que tambem extrai e indexa): refaz o
/// indice inteiro do livro (milhares de linhas e o FTS) e e longa, entao nao disputa disco com um backup nem grava durante o preparo ou a espera de uma
/// restauracao (o que fosse gravado seria substituido ao reiniciar). Recusado = falha <c>operacao_bloqueada_pelo_backup</c>, sem abrir o PDF nem o banco;
/// <see cref="IReindexarBiblioteca"/> trata essa recusa como "espera e tenta de novo", nunca como falha do livro. Uma operacao que comeca no meio de uma
/// reindexacao ja em andamento nao a interrompe: a troca do indice e uma transacao so e o snapshot do backup e consistente de qualquer jeito.
/// </summary>
public sealed class ExtrairEIndexarLivroGuardado : IExtrairEIndexarLivro
{
    private readonly IExtrairEIndexarLivro _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public ExtrairEIndexarLivroGuardado(IExtrairEIndexarLivro interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<ResultadoDaIndexacao>> ExecutarAsync(LivroId id, IProgress<ProgressoExtracao>? progresso, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Estrutural) is { } erro
            ? Task.FromResult(Resultado<ResultadoDaIndexacao>.Falha(erro))
            : _interno.ExecutarAsync(id, progresso, ct);
}
