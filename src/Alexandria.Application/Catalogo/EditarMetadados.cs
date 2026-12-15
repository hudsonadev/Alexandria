using Alexandria.Application.Catalogo.Metadados;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// Edicao manual de titulo e autor numa unica transacao: grava, le o livro gravado e confirma. Sem confirmar, nada muda.
/// O texto do gestor e respeitado (nao passa pela heuristica de lixo: "Untitled" pode ser o titulo que ele quer), mas recebe
/// a mesma higiene da importacao (NFC, espacos colapsados, sem controles invisiveis) e o mesmo limite de tamanho.
/// </summary>
public sealed class EditarMetadados : IEditarMetadados
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly ILogger<EditarMetadados> _log;

    public EditarMetadados(IFabricaDeUnidadeDeTrabalho fabrica, ILogger<EditarMetadados> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<Livro>> ExecutarAsync(LivroId id, MetadadosEditaveis novos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(novos);
        ct.ThrowIfCancellationRequested();

        var titulo = HigieneDeTexto.Higienizar(novos.Titulo).Texto;
        if (titulo.Length == 0)
        {
            return Falha(CodigosDeErro.Metadados.TituloVazio);
        }

        if (titulo.Length > HeuristicaDeMetadados.TamanhoMaximo)
        {
            return Falha(CodigosDeErro.Metadados.TituloLongoDemais);
        }

        var autor = HigieneDeTexto.Higienizar(novos.Autor).Texto;
        if (autor.Length > HeuristicaDeMetadados.TamanhoMaximo)
        {
            return Falha(CodigosDeErro.Metadados.AutorLongoDemais);
        }

        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            var existe = await trabalho.Livros.AtualizarMetadadosManuaisAsync(id, titulo, autor.Length == 0 ? null : autor, ct).ConfigureAwait(false);
            if (!existe)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            var gravado = await trabalho.Livros.ObterAsync(id, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException("O livro atualizado nao foi encontrado na mesma transacao.");
            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<Livro>.Ok(gravado);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Edicao de metadados: o banco recusou a gravacao do livro {LivroId}.", id);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    private static Resultado<Livro> Falha(CodigoErro codigo) => Resultado<Livro>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
