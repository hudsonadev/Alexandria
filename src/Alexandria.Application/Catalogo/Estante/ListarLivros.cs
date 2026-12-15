using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Catalogo;

public sealed class ListarLivros : IListarLivros
{
    private readonly IConsultasDeLivros _consultas;
    private readonly ILogger<ListarLivros> _log;

    public ListarLivros(IConsultasDeLivros consultas, ILogger<ListarLivros> log)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<IReadOnlyList<LivroResumo>>> ExecutarAsync(ConsultaLivros consulta, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        ct.ThrowIfCancellationRequested();
        try
        {
            return Resultado<IReadOnlyList<LivroResumo>>.Ok(await _consultas.ListarResumosAsync(consulta, ct).ConfigureAwait(false));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Listagem da estante: o banco recusou a leitura.");
            return Resultado<IReadOnlyList<LivroResumo>>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer));
        }
    }
}
