using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Exclui um marcador pelo id (item do painel). Idempotente: se o marcador ja nao existe (ou e de outro livro) o resultado e sucesso
/// e nada muda. Devolve o conjunto de marcadores ja atualizado. Falhas esperadas: <c>livro_nao_encontrado</c> e <c>falha_ao_gravar</c>.
/// </summary>
public interface IExcluirMarcador
{
    Task<Resultado<MarcasDoLivro>> ExecutarAsync(LivroId livro, Guid marcadorId, CancellationToken ct);
}
