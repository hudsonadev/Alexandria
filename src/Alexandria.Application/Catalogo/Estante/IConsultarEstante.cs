using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>Carrega de uma vez o que a Estante mostra: livros, totais e a faixa Continuar (ver <see cref="EstadoDaEstante"/>).</summary>
public interface IConsultarEstante
{
    Task<Resultado<EstadoDaEstante>> ExecutarAsync(ConsultaLivros consulta, CancellationToken ct);
}
