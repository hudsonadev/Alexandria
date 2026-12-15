using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class AbrirLivroParaLeitura : IAbrirLivroParaLeitura
{
    private readonly IConsultasDeLivros _livros;
    private readonly IConsultasDePosicoes _posicoes;
    private readonly IConsultasDeMarcadores _marcadores;
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly ILogger<AbrirLivroParaLeitura> _log;

    public AbrirLivroParaLeitura(
        IConsultasDeLivros livros,
        IConsultasDePosicoes posicoes,
        IConsultasDeMarcadores marcadores,
        IArmazenamentoArquivos armazenamento,
        ILogger<AbrirLivroParaLeitura> log)
    {
        _livros = livros ?? throw new ArgumentNullException(nameof(livros));
        _posicoes = posicoes ?? throw new ArgumentNullException(nameof(posicoes));
        _marcadores = marcadores ?? throw new ArgumentNullException(nameof(marcadores));
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<SessaoDeLeitura>> ExecutarAsync(LivroId id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var livro = await _livros.ObterAsync(id, ct).ConfigureAwait(false);
            if (livro is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            var posicao = await _posicoes.ObterAsync(id, ct).ConfigureAwait(false);

            // O usuario pode ter apagado o PDF por fora (ARCHITECTURE 2.2): o livro continua no banco, o leitor mostra o erro.
            if (!_armazenamento.Existe(livro.ArquivoRelativo))
            {
                _log.LogWarning("Leitura: o PDF do livro {LivroId} nao esta mais na pasta da biblioteca.", id);
                return Falha(CodigosDeErro.Armazenamento.ArquivoAusente);
            }

            var marcas = await MarcadoresDoLivro.LerAsync(_marcadores, id, ct).ConfigureAwait(false);
            return Resultado<SessaoDeLeitura>.Ok(new SessaoDeLeitura(livro, posicao, marcas));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou a leitura do livro {LivroId}.", id);
            return Falha(CodigosDeErro.Persistencia.FalhaAoLer);
        }
    }

    private static Resultado<SessaoDeLeitura> Falha(CodigoErro codigo) => Resultado<SessaoDeLeitura>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
