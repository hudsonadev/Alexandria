using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class IdentificarLivro : IIdentificarLivro
{
    private readonly IConsultasDeLivros _livros;
    private readonly IConsultasDePosicoes _posicoes;
    private readonly ILogger<IdentificarLivro> _log;

    public IdentificarLivro(IConsultasDeLivros livros, IConsultasDePosicoes posicoes, ILogger<IdentificarLivro> log)
    {
        _livros = livros ?? throw new ArgumentNullException(nameof(livros));
        _posicoes = posicoes ?? throw new ArgumentNullException(nameof(posicoes));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<IdentificacaoDoLivro>> ExecutarAsync(LivroId id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var livro = await _livros.ObterAsync(id, ct).ConfigureAwait(false);
            if (livro is null)
            {
                return Resultado<IdentificacaoDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Catalogo.LivroNaoEncontrado));
            }

            var posicao = await _posicoes.ObterAsync(id, ct).ConfigureAwait(false);
            return Resultado<IdentificacaoDoLivro>.Ok(IdentificacaoDoLivro.De(livro, posicao?.Pagina.Valor));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou a leitura da identificacao do livro {LivroId}.", id);
            return Resultado<IdentificacaoDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer));
        }
    }
}
