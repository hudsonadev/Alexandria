using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Exclui o destaque. Implementa <see cref="IExcluirDestaque"/> (so a lista nova) e <see cref="IExcluirDestaqueComDesfazer"/> (a lista nova e a linha
/// excluida, lida antes, na mesma transacao): as duas fazem exatamente a mesma exclusao.
/// </summary>
public sealed class ExcluirDestaque : IExcluirDestaque, IExcluirDestaqueComDesfazer
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly ILogger<ExcluirDestaque> _log;

    public ExcluirDestaque(IFabricaDeUnidadeDeTrabalho fabrica, ILogger<ExcluirDestaque> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<DestaquesDoLivro>> ExecutarAsync(LivroId livro, Guid destaqueId, CancellationToken ct)
    {
        var resultado = await ExcluirAsync(livro, destaqueId, capturar: false, ct).ConfigureAwait(false);
        return resultado.Falhou ? Resultado<DestaquesDoLivro>.Falha(resultado.Erro) : Resultado<DestaquesDoLivro>.Ok(resultado.Valor.Restantes);
    }

    Task<Resultado<ExclusaoDeDestaque>> IExcluirDestaqueComDesfazer.ExecutarAsync(LivroId livro, Guid destaqueId, CancellationToken ct) =>
        ExcluirAsync(livro, destaqueId, capturar: true, ct);

    private async Task<Resultado<ExclusaoDeDestaque>> ExcluirAsync(LivroId livro, Guid destaqueId, bool capturar, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            if (await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false) is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            var instantaneo = capturar
                ? await trabalho.Destaques.ObterInstantaneoAsync(livro, destaqueId, ct).ConfigureAwait(false)
                : null;
            await trabalho.Destaques.ExcluirAsync(livro, destaqueId, ct).ConfigureAwait(false); // ja nao existir tambem e sucesso
            var restantes = await trabalho.Destaques.ListarAsync(livro, ct).ConfigureAwait(false);
            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<ExclusaoDeDestaque>.Ok(new ExclusaoDeDestaque(new DestaquesDoLivro(restantes), instantaneo));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou excluir o destaque do livro {LivroId}; nada foi gravado.", livro);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    private static Resultado<ExclusaoDeDestaque> Falha(CodigoErro codigo) => Resultado<ExclusaoDeDestaque>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
