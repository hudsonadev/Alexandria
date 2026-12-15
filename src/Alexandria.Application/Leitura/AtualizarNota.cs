using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

public sealed class AtualizarNota : IAtualizarNota
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly TimeProvider _tempo;
    private readonly ILogger<AtualizarNota> _log;

    public AtualizarNota(IFabricaDeUnidadeDeTrabalho fabrica, TimeProvider tempo, ILogger<AtualizarNota> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _tempo = tempo ?? throw new ArgumentNullException(nameof(tempo));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<NotaDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, string corpo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!LimitesDeNota.CorpoValido(corpo, out var longoDemais))
        {
            // Nunca o texto no log: e pensamento do usuario (ARCHITECTURE 6, "nunca registrar").
            _log.LogWarning("Leitura: o corpo da nota do livro {LivroId} foi recusado ({Motivo}); a nota nao foi alterada.", livro, longoDemais ? "longo demais" : "invalido");
            return Falha(longoDemais ? CodigosDeErro.Notas.CorpoLongoDemais : CodigosDeErro.Notas.CorpoInvalido);
        }

        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            if (await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false) is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            var agora = SelecaoParaDestaques.AgoraEmMilissegundos(_tempo);
            if (!await trabalho.Notas.AtualizarCorpoAsync(livro, notaId, corpo, agora, ct).ConfigureAwait(false))
            {
                return Falha(CodigosDeErro.Notas.NaoEncontrada);
            }

            var atualizada = await trabalho.Notas.ObterAsync(livro, notaId, ct).ConfigureAwait(false);
            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return atualizada is null ? Falha(CodigosDeErro.Notas.NaoEncontrada) : Resultado<NotaDoLivro>.Ok(atualizada);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou o texto da nota do livro {LivroId}; nada foi gravado.", livro);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    private static Resultado<NotaDoLivro> Falha(CodigoErro codigo) => Resultado<NotaDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
