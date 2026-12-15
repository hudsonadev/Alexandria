using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class ListarMarcadores : IListarMarcadores
{
    private readonly IConsultasDeLivros _livros;
    private readonly IConsultasDeMarcadores _marcadores;
    private readonly ILogger<ListarMarcadores> _log;

    public ListarMarcadores(IConsultasDeLivros livros, IConsultasDeMarcadores marcadores, ILogger<ListarMarcadores> log)
    {
        _livros = livros ?? throw new ArgumentNullException(nameof(livros));
        _marcadores = marcadores ?? throw new ArgumentNullException(nameof(marcadores));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<MarcasDoLivro>> ExecutarAsync(LivroId livro, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            if (await _livros.ObterAsync(livro, ct).ConfigureAwait(false) is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            return Resultado<MarcasDoLivro>.Ok(await MarcadoresDoLivro.LerAsync(_marcadores, livro, ct).ConfigureAwait(false));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou a leitura dos marcadores do livro {LivroId}.", livro);
            return Falha(CodigosDeErro.Persistencia.FalhaAoLer);
        }
    }

    private static Resultado<MarcasDoLivro> Falha(CodigoErro codigo) => Resultado<MarcasDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
