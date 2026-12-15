using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Politica de repeticao e sobreposicao (decidida no E4-2, simples de proposito):
/// <list type="bullet">
/// <item>REPETIDO = pelo menos <see cref="LimiteDeRepeticao"/> da area do trecho novo ja esta coberta pelos destaques da MESMA pagina. Nao
/// grava nada para essa pagina e conta em <see cref="ResultadoDoDestaque.Repetidos"/> (idempotente: destacar o mesmo trecho duas vezes, ou um
/// pedaco de um trecho ja destacado, nao duplica).</item>
/// <item>SOBREPOSTO (cobertura abaixo do limite) = grava um destaque novo. Dois destaques podem se tocar; cada um tem a sua vida
/// (excluir um nao mexe no outro). Nao ha fusao nem divisao de destaques.</item>
/// </list>
/// A comparacao e geometrica (os retangulos sao a ancora, DATA-MODEL 3.3), nao pelo texto da citacao.
/// </summary>
public sealed class CriarDestaque : ICriarDestaque
{
    /// <summary>Cobertura minima para considerar o trecho "o mesmo": 95% da area (folga para diferencas de arredondamento da selecao).</summary>
    public const double LimiteDeRepeticao = 0.95;

    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly TimeProvider _tempo;
    private readonly ILogger<CriarDestaque> _log;

    public CriarDestaque(IFabricaDeUnidadeDeTrabalho fabrica, TimeProvider tempo, ILogger<CriarDestaque> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _tempo = tempo ?? throw new ArgumentNullException(nameof(tempo));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<ResultadoDoDestaque>> ExecutarAsync(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!SelecaoParaDestaques.Valida(trechos))
        {
            _log.LogWarning("Leitura: selecao recusada ao destacar no livro {LivroId}; nada foi gravado.", livro);
            return Falha(CodigosDeErro.Destaques.SelecaoInvalida);
        }

        try
        {
            // Transacao curta: conferir o livro, comparar com o que ja existe, gravar uma linha por pagina e confirmar.
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            var existente = await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false);
            if (existente is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            if (trechos.Any(t => t.Pagina.Valor > existente.TotalPaginas))
            {
                _log.LogWarning("Leitura: pagina fora do livro {LivroId} ({Total} paginas); nada foi destacado.", livro, existente.TotalPaginas);
                return Falha(CodigosDeErro.Destaques.PaginaInvalida);
            }

            var jaExistentes = await trabalho.Destaques.ListarAsync(livro, ct).ConfigureAwait(false);
            var plano = SelecaoParaDestaques.Planejar(livro, trechos, jaExistentes, SelecaoParaDestaques.AgoraEmMilissegundos(_tempo));
            var novos = plano.Novos;
            var repetidos = plano.Repetidos;

            if (jaExistentes.Count + novos.Count > LimitesDeDestaque.PorLivro)
            {
                _log.LogWarning("Leitura: o livro {LivroId} atingiu o limite de {Limite} destaques; nada foi gravado.", livro, LimitesDeDestaque.PorLivro);
                return Falha(CodigosDeErro.Destaques.LimiteDoLivro);
            }

            foreach (var destaque in novos)
            {
                await trabalho.Destaques.InserirAsync(destaque, existente.Hash, ct).ConfigureAwait(false);
            }

            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<ResultadoDoDestaque>.Ok(new ResultadoDoDestaque(novos, repetidos, jaExistentes.Count + novos.Count));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou o destaque do livro {LivroId}; nada foi gravado.", livro);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    private static Resultado<ResultadoDoDestaque> Falha(CodigoErro codigo) => Resultado<ResultadoDoDestaque>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
