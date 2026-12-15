using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class ListarDestaquesDoLivro : IListarDestaquesDoLivro
{
    private readonly IConsultasDeLivros _livros;
    private readonly IConsultasDeDestaques _destaques;
    private readonly ILogger<ListarDestaquesDoLivro> _log;

    public ListarDestaquesDoLivro(IConsultasDeLivros livros, IConsultasDeDestaques destaques, ILogger<ListarDestaquesDoLivro> log)
    {
        _livros = livros ?? throw new ArgumentNullException(nameof(livros));
        _destaques = destaques ?? throw new ArgumentNullException(nameof(destaques));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<DestaquesDoLivro>> ExecutarAsync(LivroId livro, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            if (await _livros.ObterAsync(livro, ct).ConfigureAwait(false) is null)
            {
                return Resultado<DestaquesDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Catalogo.LivroNaoEncontrado));
            }

            return Resultado<DestaquesDoLivro>.Ok(new DestaquesDoLivro(await _destaques.ListarAsync(livro, ct).ConfigureAwait(false)));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou a leitura dos destaques do livro {LivroId}.", livro);
            return Resultado<DestaquesDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer));
        }
    }
}
