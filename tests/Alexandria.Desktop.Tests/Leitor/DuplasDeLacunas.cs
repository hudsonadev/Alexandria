using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Conferencia do arquivo que responde o que o teste manda (e pode ficar no ar segurando a resposta). E7-5.</summary>
internal sealed class ConferirArquivoFalso : IConferirArquivoDoLivro
{
    public Func<CancellationToken, Task<Resultado<ResultadoDaConferencia>>> Resposta { get; set; } =
        _ => Task.FromResult(Resultado<ResultadoDaConferencia>.Ok(ResultadoDaConferencia.Igual));

    public Task<Resultado<ResultadoDaConferencia>> ExecutarAsync(LivroId livro, CancellationToken ct) => Resposta(ct);

    public void Responder(ArquivoAlterado alterado, bool dispensado = false) =>
        Resposta = _ => Task.FromResult(Resultado<ResultadoDaConferencia>.Ok(new ResultadoDaConferencia(alterado, new HashSha256(new string('b', 64)), dispensado)));
}

/// <summary>Registra a dispensa do aviso de arquivo alterado (e pode falhar).</summary>
internal sealed class DispensarAvisoFalso : IDispensarAvisoDeArquivoAlterado
{
    public List<(LivroId Livro, HashSha256 Hash)> Chamadas { get; } = [];

    public bool Falha { get; set; }

    public Task<Resultado> ExecutarAsync(LivroId livro, HashSha256 hash, CancellationToken ct)
    {
        Chamadas.Add((livro, hash));
        return Task.FromResult(Falha ? Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar)) : Resultado.Ok());
    }
}

/// <summary>Decorador do desfazer de exclusao de destaque que falha quando o teste pede.</summary>
internal sealed class DesfazerExclusaoQueFalha(IDesfazerExclusaoDeDestaque interna) : IDesfazerExclusaoDeDestaque
{
    public bool Falha { get; set; }

    public Task<Resultado<DestaquesDoLivro>> ExecutarAsync(InstantaneoDeDestaque instantaneo, CancellationToken ct) =>
        Falha ? Task.FromResult(Resultado<DestaquesDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar))) : interna.ExecutarAsync(instantaneo, ct);
}
