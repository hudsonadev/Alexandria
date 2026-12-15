using Alexandria.Application.Persistencia;
using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>Monta a fotografia lista + contagens a partir de uma fonte de leitura (a unidade de trabalho ou a conexao de leitura).</summary>
internal static class MarcadoresDoLivro
{
    public static async Task<MarcasDoLivro> LerAsync(IConsultasDeMarcadores fonte, LivroId livro, CancellationToken ct)
    {
        var marcadores = await fonte.ListarAsync(livro, ct).ConfigureAwait(false);
        var contagens = await fonte.ContarAsync(livro, ct).ConfigureAwait(false);
        return new MarcasDoLivro(marcadores, contagens);
    }
}
