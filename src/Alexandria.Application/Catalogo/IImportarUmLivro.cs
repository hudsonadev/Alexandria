using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// Importa UM PDF (ARCHITECTURE 4.1). Falha esperada volta como <see cref="Resultado"/> com codigo do catalogo
/// (<c>CodigosDeErro</c>); nunca deixa livro sem arquivo nem arquivo sem livro. O cancelamento lanca
/// <see cref="OperationCanceledException"/> depois de limpar tudo. Duplicata e SUCESSO com
/// <see cref="DesfechoDaImportacao.Duplicata"/> (a escolha do usuario e do lote, E2-4).
/// </summary>
public interface IImportarUmLivro
{
    /// <summary>Importa recusando duplicata (devolve <see cref="DesfechoDaImportacao.Duplicata"/>).</summary>
    Task<Resultado<ResultadoDaImportacao>> ExecutarAsync(string caminhoOrigem, CancellationToken ct);

    /// <summary>
    /// Igual ao anterior, com o andamento do livro (fase e bytes copiados) e a escolha "importar outra copia"
    /// (DEC-003): com <paramref name="aceitarDuplicata"/> o livro entra mesmo que o hash ja exista. O andamento e
    /// reportado de forma sincrona, na ordem em que acontece.
    /// </summary>
    Task<Resultado<ResultadoDaImportacao>> ExecutarAsync(
        string caminhoOrigem, bool aceitarDuplicata, IProgress<AndamentoDoLivro>? andamento, CancellationToken ct);
}
