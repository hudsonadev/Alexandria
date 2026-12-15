using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class SalvarPosicao : ISalvarPosicao
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly TimeProvider _tempo;
    private readonly ILogger<SalvarPosicao> _log;

    public SalvarPosicao(IFabricaDeUnidadeDeTrabalho fabrica, TimeProvider tempo, ILogger<SalvarPosicao> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _tempo = tempo ?? throw new ArgumentNullException(nameof(tempo));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado> ExecutarAsync(LivroId livro, PontoDeLeitura ponto, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            // Transacao curta: ler o total de paginas e gravar na mesma unidade, sem nada lento no meio.
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            var existente = await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false);
            if (existente is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            if (ponto.Pagina.Valor > existente.TotalPaginas)
            {
                _log.LogWarning("Leitura: pagina {Pagina} fora do livro {LivroId} ({Total} paginas); posicao nao salva.", ponto.Pagina, livro, existente.TotalPaginas);
                return Falha(CodigosDeErro.Leitor.PosicaoInvalida);
            }

            // last_read_at >= imported_at: um relogio que voltou nao pode gerar uma leitura anterior a importacao.
            var agora = _tempo.GetUtcNow();
            var leituraEm = agora < existente.ImportadoEm ? existente.ImportadoEm : agora;
            await trabalho.Posicoes.SalvarAsync(new PosicaoLeitura(livro, ponto.Pagina, ponto.Fracao, ponto.Zoom, leituraEm), ct).ConfigureAwait(false);
            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado.Ok();
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou gravar a posicao do livro {LivroId}; nada foi gravado.", livro);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    private static Resultado Falha(CodigoErro codigo) => Resultado.Falha(CodigosDeErro.ErroPadrao(codigo));
}
