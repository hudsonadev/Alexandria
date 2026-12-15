using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Catalogo;

public sealed class PrevisaoRemocao : IPrevisaoRemocao
{
    private readonly IConsultasDeLivros _consultas;
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly ILogger<PrevisaoRemocao> _log;

    public PrevisaoRemocao(IConsultasDeLivros consultas, IArmazenamentoArquivos armazenamento, ILogger<PrevisaoRemocao> log)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<PrevisaoDeRemocao>> ExecutarAsync(LivroId id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var livro = await _consultas.ObterAsync(id, ct).ConfigureAwait(false);
            if (livro is null)
            {
                return Resultado<PrevisaoDeRemocao>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Catalogo.LivroNaoEncontrado));
            }

            var contagem = await _consultas.ContarDependentesAsync(id, ct).ConfigureAwait(false);
            return Resultado<PrevisaoDeRemocao>.Ok(new PrevisaoDeRemocao(livro.Titulo, contagem, _armazenamento.Existe(livro.ArquivoRelativo)));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Previa de remocao: o banco recusou a leitura do livro {LivroId}.", id);
            return Resultado<PrevisaoDeRemocao>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer));
        }
    }
}
