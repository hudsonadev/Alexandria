using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// Lista e busca livros da Estante (RF-004). Falha esperada do banco volta como <see cref="Resultado"/>
/// (CodigosDeErro.Persistencia.FalhaAoLer); busca sem resultado e sucesso com lista vazia.
/// </summary>
public interface IListarLivros
{
    Task<Resultado<IReadOnlyList<LivroResumo>>> ExecutarAsync(ConsultaLivros consulta, CancellationToken ct);
}
