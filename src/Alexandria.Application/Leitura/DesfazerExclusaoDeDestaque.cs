using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class DesfazerExclusaoDeDestaque : IDesfazerExclusaoDeDestaque
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly ILogger<DesfazerExclusaoDeDestaque> _log;

    public DesfazerExclusaoDeDestaque(IFabricaDeUnidadeDeTrabalho fabrica, ILogger<DesfazerExclusaoDeDestaque> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<DestaquesDoLivro>> ExecutarAsync(InstantaneoDeDestaque instantaneo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instantaneo);
        ct.ThrowIfCancellationRequested();
        if (instantaneo.TinhaNota)
        {
            return Falha(CodigosDeErro.Destaques.DesfazerIndisponivel);
        }

        var livro = instantaneo.Livro;
        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            if (await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false) is not { } existente)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            if (instantaneo.Destaque.Pagina.Valor > existente.TotalPaginas)
            {
                return Falha(CodigosDeErro.Destaques.PaginaInvalida);
            }

            var atuais = await trabalho.Destaques.ListarAsync(livro, ct).ConfigureAwait(false);
            if (atuais.All(d => d.Id != instantaneo.Id) && atuais.Count >= LimitesDeDestaque.PorLivro)
            {
                _log.LogWarning("Leitura: o livro {LivroId} atingiu o limite de {Limite} destaques; o desfazer nao gravou nada.", livro, LimitesDeDestaque.PorLivro);
                return Falha(CodigosDeErro.Destaques.LimiteDoLivro);
            }

            if (await trabalho.Destaques.ReinserirAsync(instantaneo, ct).ConfigureAwait(false) == ResultadoDaReinsercao.Conflito)
            {
                _log.LogWarning("Leitura: o id do destaque excluido do livro {LivroId} ja pertence a outro destaque; o desfazer nao gravou nada.", livro);
                return Falha(CodigosDeErro.Destaques.JaExiste);
            }

            var lista = await trabalho.Destaques.ListarAsync(livro, ct).ConfigureAwait(false);
            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<DestaquesDoLivro>.Ok(new DestaquesDoLivro(lista));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou desfazer a exclusao do destaque do livro {LivroId}; nada foi gravado.", livro);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    private static Resultado<DestaquesDoLivro> Falha(CodigoErro codigo) => Resultado<DestaquesDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
