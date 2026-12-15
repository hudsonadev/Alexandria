using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class ConferirArquivoDoLivro : IConferirArquivoDoLivro
{
    private readonly IConsultasDeReferenciaDosArquivos _referencias;
    private readonly IInspetorDeArquivoDoLivro _arquivos;
    private readonly IRegistroDeArquivosConferidos _registro;
    private readonly ILogger<ConferirArquivoDoLivro> _log;

    public ConferirArquivoDoLivro(
        IConsultasDeReferenciaDosArquivos referencias,
        IInspetorDeArquivoDoLivro arquivos,
        IRegistroDeArquivosConferidos registro,
        ILogger<ConferirArquivoDoLivro> log)
    {
        _referencias = referencias ?? throw new ArgumentNullException(nameof(referencias));
        _arquivos = arquivos ?? throw new ArgumentNullException(nameof(arquivos));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<ResultadoDaConferencia>> ExecutarAsync(LivroId livro, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ReferenciaDoArquivo? referencia;
        try
        {
            referencia = await _referencias.ObterAsync(livro, ct).ConfigureAwait(false);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Arquivo alterado: o banco recusou a leitura do livro {LivroId}.", livro);
            return Resultado<ResultadoDaConferencia>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer));
        }

        if (referencia is null)
        {
            return Resultado<ResultadoDaConferencia>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Catalogo.LivroNaoEncontrado));
        }

        // A olhada nos metadados tambem sai da thread de quem chamou (disco adormecido ou de rede nao pode travar a interface).
        var observado = await Task.Run(() => _arquivos.Observar(referencia.ArquivoRelativo), CancellationToken.None).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (observado is null)
        {
            return Ok(ResultadoDaConferencia.NaoSeSabe); // ausente/ilegivel: o A-01 e o A-02 cuidam disso
        }

        if (observado.TamanhoBytes == referencia.TamanhoBytes && observado.ModificadoEmUtc == referencia.ModificadoEmUtc)
        {
            return Ok(ResultadoDaConferencia.Igual);
        }

        var guardada = _registro.Obter(livro);
        HashSha256 atual;
        if (guardada is not null && guardada.ValeParaOArquivo(observado))
        {
            atual = guardada.HashObservado;
        }
        else
        {
            var calculado = await _arquivos.CalcularHashAsync(referencia.ArquivoRelativo, ct).ConfigureAwait(false);
            if (calculado.Falhou)
            {
                _log.LogInformation("Arquivo alterado: o hash do livro {LivroId} nao pode ser calculado ({Codigo}).", livro, calculado.Erro.Codigo.Valor);
                return Ok(ResultadoDaConferencia.NaoSeSabe);
            }

            // O arquivo pode ter sido gravado enquanto era lido: o hash nao descreve nenhuma versao conhecida, entao nada e guardado nem afirmado.
            var depois = await Task.Run(() => _arquivos.Observar(referencia.ArquivoRelativo), CancellationToken.None).ConfigureAwait(false);
            if (depois != observado)
            {
                _log.LogInformation("Arquivo alterado: o arquivo do livro {LivroId} mudou durante a conferencia; nada foi concluido.", livro);
                return Ok(ResultadoDaConferencia.NaoSeSabe);
            }

            atual = calculado.Valor;
            _registro.GuardarConferencia(livro, observado, atual);
        }

        if (atual == referencia.Hash)
        {
            return Ok(new ResultadoDaConferencia(ArquivoAlterado.Nao, atual, false));
        }

        var dispensado = _registro.Obter(livro) is { } entrada && entrada.DispensadoParaOHash == atual;
        return Ok(new ResultadoDaConferencia(ArquivoAlterado.Sim, atual, dispensado));
    }

    private static Resultado<ResultadoDaConferencia> Ok(ResultadoDaConferencia valor) => Resultado<ResultadoDaConferencia>.Ok(valor);
}
