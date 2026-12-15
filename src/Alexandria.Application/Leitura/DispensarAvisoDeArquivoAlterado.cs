using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class DispensarAvisoDeArquivoAlterado : IDispensarAvisoDeArquivoAlterado
{
    private readonly IConsultasDeReferenciaDosArquivos _referencias;
    private readonly IRegistroDeArquivosConferidos _registro;
    private readonly ILogger<DispensarAvisoDeArquivoAlterado> _log;

    public DispensarAvisoDeArquivoAlterado(
        IConsultasDeReferenciaDosArquivos referencias, IRegistroDeArquivosConferidos registro, ILogger<DispensarAvisoDeArquivoAlterado> log)
    {
        _referencias = referencias ?? throw new ArgumentNullException(nameof(referencias));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado> ExecutarAsync(LivroId livro, HashSha256 versaoDoArquivo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ReferenciaDoArquivo? referencia;
        try
        {
            referencia = await _referencias.ObterAsync(livro, ct).ConfigureAwait(false);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Arquivo alterado: o banco recusou a leitura do livro {LivroId} ao dispensar o aviso.", livro);
            return Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer));
        }

        if (referencia is null)
        {
            return Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Catalogo.LivroNaoEncontrado));
        }

        if (versaoDoArquivo == referencia.Hash)
        {
            return Resultado.Ok(); // essa versao e a importada: nao ha aviso a dispensar
        }

        return _registro.GuardarDispensa(livro, versaoDoArquivo)
            ? Resultado.Ok()
            : Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Conferencia.FalhaAoDispensar));
    }
}
