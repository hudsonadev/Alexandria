using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class ExcluirNota : IExcluirNota
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly ILogger<ExcluirNota> _log;

    public ExcluirNota(IFabricaDeUnidadeDeTrabalho fabrica, ILogger<ExcluirNota> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<NotasDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            if (await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false) is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            await trabalho.Notas.ExcluirAsync(livro, notaId, ct).ConfigureAwait(false); // ja nao existir tambem e sucesso
            var restantes = await trabalho.Notas.ListarAsync(livro, ct).ConfigureAwait(false);
            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<NotasDoLivro>.Ok(new NotasDoLivro(restantes));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou excluir a nota do livro {LivroId}; nada foi alterado.", livro);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    private static Resultado<NotasDoLivro> Falha(CodigoErro codigo) => Resultado<NotasDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
