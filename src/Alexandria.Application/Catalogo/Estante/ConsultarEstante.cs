using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// As leituras usam conexoes separadas (WAL); se uma importacao confirmar entre elas os totais podem divergir da lista por
/// um livro, e a proxima consulta corrige. A tela nao depende de a soma fechar.
/// </summary>
public sealed class ConsultarEstante : IConsultarEstante
{
    private readonly IConsultasDeLivros _consultas;
    private readonly ILogger<ConsultarEstante> _log;
    private readonly IVerificadorDePdfs? _pdfs;
    private readonly IVerificadorDeArquivosAlterados? _alterados;

    /// <param name="pdfs">Quando informado, marca <see cref="LivroResumo.PdfAusente"/> nos livros listados (E6-5); sem ele nenhum livro e marcado.</param>
    /// <param name="alterados">Quando informado, marca <see cref="LivroResumo.PdfAlterado"/> (E7-5, so metadados, sem hash); sem ele nenhum livro e marcado.</param>
    public ConsultarEstante(
        IConsultasDeLivros consultas, ILogger<ConsultarEstante> log, IVerificadorDePdfs? pdfs = null, IVerificadorDeArquivosAlterados? alterados = null)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _pdfs = pdfs;
        _alterados = alterados;
    }

    public async Task<Resultado<EstadoDaEstante>> ExecutarAsync(ConsultaLivros consulta, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        ct.ThrowIfCancellationRequested();
        try
        {
            var buscando = !string.IsNullOrWhiteSpace(TextoDeBusca.Normalizar(consulta.Texto));
            var livros = await _consultas.ListarResumosAsync(consulta, ct).ConfigureAwait(false);
            var total = await _consultas.ContarAsync(ct).ConfigureAwait(false);
            var correspondentes = buscando ? await _consultas.ContarCorrespondentesAsync(consulta.Texto, ct).ConfigureAwait(false) : total;
            var continuar = buscando || total == 0 ? null : await _consultas.ObterUltimoLidoAsync(ct).ConfigureAwait(false);
            var ids = livros.Select(l => l.Id).Concat(continuar is null ? [] : [continuar.Id]).Distinct().ToList();
            if (_pdfs is not null)
            {
                var ausentes = await _pdfs.AusentesEntreAsync(ids, ct).ConfigureAwait(false);
                if (ausentes.Count > 0)
                {
                    livros = livros.Select(l => ausentes.Contains(l.Id) ? l with { PdfAusente = true } : l).ToList();
                    continuar = continuar is not null && ausentes.Contains(continuar.Id) ? continuar with { PdfAusente = true } : continuar;
                }
            }

            if (_alterados is not null)
            {
                var alterados = await _alterados.AlteradosEntreAsync(ids, ct).ConfigureAwait(false);
                if (alterados.Count > 0)
                {
                    livros = livros.Select(l => alterados.Contains(l.Id) ? l with { PdfAlterado = true } : l).ToList();
                    continuar = continuar is not null && alterados.Contains(continuar.Id) ? continuar with { PdfAlterado = true } : continuar;
                }
            }

            return Resultado<EstadoDaEstante>.Ok(new EstadoDaEstante(livros, total, correspondentes, continuar, buscando));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Estante: o banco recusou a leitura.");
            return Resultado<EstadoDaEstante>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer));
        }
    }
}
