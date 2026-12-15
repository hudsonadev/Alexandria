using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class ExcluirMarcador : IExcluirMarcador
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly ILogger<ExcluirMarcador> _log;

    public ExcluirMarcador(IFabricaDeUnidadeDeTrabalho fabrica, ILogger<ExcluirMarcador> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<MarcasDoLivro>> ExecutarAsync(LivroId livro, Guid marcadorId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            if (await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false) is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            await trabalho.Marcadores.ExcluirAsync(livro, marcadorId, ct).ConfigureAwait(false); // ja nao existir tambem e sucesso
            var marcas = await MarcadoresDoLivro.LerAsync(trabalho.Marcadores, livro, ct).ConfigureAwait(false);
            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<MarcasDoLivro>.Ok(marcas);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou excluir o marcador do livro {LivroId}; nada foi gravado.", livro);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    private static Resultado<MarcasDoLivro> Falha(CodigoErro codigo) => Resultado<MarcasDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
