using Alexandria.Domain;

namespace Alexandria.Infrastructure.Armazenamento;

/// <summary>
/// Formato unico do rel_path (DATA-MODEL 2.8): <c>livros/&lt;livroId&gt;/&lt;nome&gt;.pdf</c>, relativo a dados\, com '/'.
/// A pasta do livro e o GUID gerado pelo app, nunca texto do usuario.
/// </summary>
internal static class CaminhoRelativoDeLivro
{
    public const string PastaDeLivros = "livros";

    public static string Montar(LivroId id, string nomeSeguro) => $"{PastaDeLivros}/{id}/{nomeSeguro}";

    /// <summary>Aceita so o formato exato acima; qualquer outra coisa (..., unidade, UNC, \\?\, ':' ...) e invalida.</summary>
    public static bool TentarSeparar(string? caminho, out string[] segmentos)
    {
        segmentos = [];
        if (string.IsNullOrEmpty(caminho))
        {
            return false;
        }

        var partes = caminho.Split('/');
        if (partes.Length != 3
            || partes[0] != PastaDeLivros
            || !LivroId.TentarConverter(partes[1], out var id)
            || id.ToString() != partes[1]
            || !NomeDeArquivoSeguro.EhSeguro(partes[2]))
        {
            return false;
        }

        segmentos = partes;
        return true;
    }
}
