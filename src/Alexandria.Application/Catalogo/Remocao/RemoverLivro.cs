using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Catalogo;

public sealed class RemoverLivro : IRemoverLivro
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly ILogger<RemoverLivro> _log;

    public RemoverLivro(IFabricaDeUnidadeDeTrabalho fabrica, IArmazenamentoArquivos armazenamento, ILogger<RemoverLivro> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<RelatorioRemocao>> ExecutarAsync(LivroId id, ModoRemocao modo, CancellationToken ct)
    {
        if (!Enum.IsDefined(modo))
        {
            throw new ArgumentOutOfRangeException(nameof(modo), modo, null);
        }

        ct.ThrowIfCancellationRequested();

        // 1. Banco, numa transacao: o livro, o arquivo e tudo que depende dele saem juntos ou nao saem.
        Livro livro;
        ContagemRemocao contagem;
        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            var existente = await trabalho.Livros.ObterAsync(id, ct).ConfigureAwait(false);
            if (existente is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            livro = existente;
            contagem = await trabalho.Livros.ContarDependentesAsync(id, ct).ConfigureAwait(false);
            if (!await trabalho.Livros.RemoverAsync(id, ct).ConfigureAwait(false))
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Remocao: o banco recusou remover o livro {LivroId}; nada mudou.", id);
            return Falha(CodigosDeErro.Remocao.FalhaAoRemover);
        }

        // 2. So agora, com o commit feito e a conexao de escrita liberada, o arquivo.
        if (modo == ModoRemocao.SoDaBiblioteca)
        {
            // PDF apagado por fora (A-01): nao ha o que "continuar na pasta"; o aviso final nao pode dizer que ele continua la.
            var destino = _armazenamento.Existe(livro.ArquivoRelativo) ? DestinoDoPdf.ContinuaNaPasta : DestinoDoPdf.JaNaoEstavaNaPasta;
            return Ok(livro, contagem, modo, destino, null, null);
        }

        return await EnviarPdfParaLixeiraAsync(livro, contagem, modo).ConfigureAwait(false);
    }

    /// <summary>
    /// O livro ja saiu do banco: qualquer problema aqui vira aviso, nunca falha da remocao, e nada e apagado em definitivo.
    /// Nao usa o token do chamador (ver <see cref="IRemoverLivro"/>).
    /// </summary>
    private async Task<Resultado<RelatorioRemocao>> EnviarPdfParaLixeiraAsync(Livro livro, ContagemRemocao contagem, ModoRemocao modo)
    {
        Resultado envio;
        try
        {
            envio = await _armazenamento.EnviarParaLixeiraAsync(livro.ArquivoRelativo, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogWarning(e, "Remocao: o livro {LivroId} saiu da biblioteca, mas o envio do PDF para a Lixeira lancou excecao.", livro.Id);
            return Ok(livro, contagem, modo, DestinoDoPdf.NaoFoiParaALixeira, AvisoDeLixeira(), null);
        }

        if (envio.Sucesso)
        {
            return Ok(livro, contagem, modo, DestinoDoPdf.EnviadoParaLixeira, null, null);
        }

        if (envio.Erro.Codigo == CodigosDeErro.Armazenamento.ArquivoAusente)
        {
            return Ok(livro, contagem, modo, DestinoDoPdf.JaNaoEstavaNaPasta, null, null);
        }

        _log.LogWarning("Remocao: o livro {LivroId} saiu da biblioteca, mas o PDF nao foi para a Lixeira ({Codigo}).", livro.Id, envio.Erro.Codigo);
        return Ok(livro, contagem, modo, DestinoDoPdf.NaoFoiParaALixeira, AvisoDeLixeira(), envio.Erro.Codigo);
    }

    private static Erro AvisoDeLixeira() => CodigosDeErro.ErroPadrao(CodigosDeErro.Remocao.PdfNaoFoiParaALixeira);

    private static Resultado<RelatorioRemocao> Ok(
        Livro livro, ContagemRemocao contagem, ModoRemocao modo, DestinoDoPdf pdf, Erro? aviso, CodigoErro? causa) =>
        Resultado<RelatorioRemocao>.Ok(new RelatorioRemocao(livro.Titulo, contagem, modo, pdf, aviso, causa));

    private static Resultado<RelatorioRemocao> Falha(CodigoErro codigo) =>
        Resultado<RelatorioRemocao>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
