using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Extracao;

/// <summary>Implementacao de <see cref="IExtrairEIndexarLivro"/>: a extracao fica fora do banco (segundos), e so o resultado entra, numa transacao curta.</summary>
public sealed class ExtrairEIndexarLivro : IExtrairEIndexarLivro
{
    private readonly IConsultasDeLivros _consultas;
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly IExtrairTextoDoPdf _extrair;
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly ILogger<ExtrairEIndexarLivro> _log;

    public ExtrairEIndexarLivro(
        IConsultasDeLivros consultas,
        IArmazenamentoArquivos armazenamento,
        IExtrairTextoDoPdf extrair,
        IFabricaDeUnidadeDeTrabalho fabrica,
        ILogger<ExtrairEIndexarLivro> log)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
        _extrair = extrair ?? throw new ArgumentNullException(nameof(extrair));
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<ResultadoDaIndexacao>> ExecutarAsync(LivroId id, IProgress<ProgressoExtracao>? progresso, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        Livro? livro;
        try
        {
            livro = await _consultas.ObterAsync(id, ct).ConfigureAwait(false);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Indexacao: o banco recusou ler o livro {LivroId}.", id);
            return Falha(CodigosDeErro.Persistencia.FalhaAoLer);
        }

        if (livro is null)
        {
            return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
        }

        var caminho = _armazenamento.ResolverCaminho(livro.ArquivoRelativo);
        if (caminho.Falhou)
        {
            return Resultado<ResultadoDaIndexacao>.Falha(caminho.Erro);
        }

        if (!_armazenamento.Existe(livro.ArquivoRelativo))
        {
            return Falha(CodigosDeErro.Armazenamento.ArquivoAusente);
        }

        var texto = await _extrair.ExecutarAsync(caminho.Valor, livro.TotalPaginas, progresso, ct).ConfigureAwait(false);

        // Um extrator que falha agora nao pode estragar o indice que ja funcionava (ARCHITECTURE 4.7).
        // Vale para a queda do extrator (sem contagens) e para a falha de TODAS as paginas (PaginasComTexto = 0, nao nulo).
        if (texto.Resumo.Situacao == SituacaoTexto.ExtracaoFalhou
            && livro.SituacaoTexto is SituacaoTexto.Ok or SituacaoTexto.Parcial)
        {
            _log.LogWarning("Indexacao: o extrator falhou no livro {LivroId}; o indice anterior foi mantido.", id);
            return Resultado<ResultadoDaIndexacao>.Ok(new ResultadoDaIndexacao(
                texto.Resumo.Situacao, 0, 0, livro.TotalPaginas, texto.Reinicios, IndiceAnteriorMantido: true));
        }

        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            if (!await trabalho.Indice.SubstituirLivroAsync(id, texto.Paginas, texto.Resumo, ct).ConfigureAwait(false))
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Indexacao: o banco recusou gravar o indice do livro {LivroId}; o indice anterior foi mantido.", id);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }

        return Resultado<ResultadoDaIndexacao>.Ok(new ResultadoDaIndexacao(
            texto.Resumo.Situacao,
            texto.Resumo.PaginasComTexto ?? 0,
            texto.Resumo.PaginasFalhas ?? 0,
            livro.TotalPaginas,
            texto.Reinicios,
            IndiceAnteriorMantido: false));
    }

    private static Resultado<ResultadoDaIndexacao> Falha(CodigoErro codigo) =>
        Resultado<ResultadoDaIndexacao>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
