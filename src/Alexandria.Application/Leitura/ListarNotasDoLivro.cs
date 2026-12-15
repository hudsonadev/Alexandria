using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class ListarNotasDoLivro : IListarNotasDoLivro
{
    private readonly IConsultasDeLivros _livros;
    private readonly IConsultasDeNotas _notas;
    private readonly ILogger<ListarNotasDoLivro> _log;

    public ListarNotasDoLivro(IConsultasDeLivros livros, IConsultasDeNotas notas, ILogger<ListarNotasDoLivro> log)
    {
        _livros = livros ?? throw new ArgumentNullException(nameof(livros));
        _notas = notas ?? throw new ArgumentNullException(nameof(notas));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<NotasDoLivro>> ExecutarAsync(LivroId livro, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            if (await _livros.ObterAsync(livro, ct).ConfigureAwait(false) is null)
            {
                return Resultado<NotasDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Catalogo.LivroNaoEncontrado));
            }

            return Resultado<NotasDoLivro>.Ok(new NotasDoLivro(await _notas.ListarAsync(livro, ct).ConfigureAwait(false)));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou a leitura das notas do livro {LivroId}.", livro);
            return Resultado<NotasDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer));
        }
    }
}
