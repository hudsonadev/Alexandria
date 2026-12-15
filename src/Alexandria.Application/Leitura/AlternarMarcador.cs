using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class AlternarMarcador : IAlternarMarcador
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly TimeProvider _tempo;
    private readonly ILogger<AlternarMarcador> _log;

    public AlternarMarcador(IFabricaDeUnidadeDeTrabalho fabrica, TimeProvider tempo, ILogger<AlternarMarcador> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _tempo = tempo ?? throw new ArgumentNullException(nameof(tempo));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<EstadoDoMarcador>> ExecutarAsync(LivroId livro, NumeroPagina pagina, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            // Transacao curta: conferir o livro, alternar e reler o conjunto na mesma unidade, sem nada lento no meio.
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            var existente = await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false);
            if (existente is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            if (pagina.Valor > existente.TotalPaginas)
            {
                _log.LogWarning("Leitura: pagina {Pagina} fora do livro {LivroId} ({Total} paginas); marcador nao alterado.", pagina, livro, existente.TotalPaginas);
                return Falha(CodigosDeErro.Marcadores.PaginaInvalida);
            }

            var criado = await trabalho.Marcadores.AlternarAsync(livro, pagina, _tempo.GetUtcNow(), ct).ConfigureAwait(false);
            var marcas = await MarcadoresDoLivro.LerAsync(trabalho.Marcadores, livro, ct).ConfigureAwait(false);
            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<EstadoDoMarcador>.Ok(new EstadoDoMarcador(pagina, criado is not null, marcas));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou alternar o marcador do livro {LivroId}; nada foi gravado.", livro);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    private static Resultado<EstadoDoMarcador> Falha(CodigoErro codigo) => Resultado<EstadoDoMarcador>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
