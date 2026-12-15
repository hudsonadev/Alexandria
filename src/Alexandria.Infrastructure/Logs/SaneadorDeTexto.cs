using System.Text.RegularExpressions;

namespace Alexandria.Infrastructure.Logs;

/// <summary>
/// Troca caminhos por marcador antes de o texto ir para o log (ARCHITECTURE 6.6). Prefere apagar demais a vazar:
/// um caminho sem aspas vai ate o fim da linha, e um nome ".pdf" leva junto as palavras do mesmo trecho.
/// Cobre: URI file://, UNC, unidade (C:\ ou C:/), relativo com barra invertida (livros\id\nome) e nome ".pdf" solto.
/// Nao pega titulo escrito "a mao" numa mensagem: isso se evita por regra (nao registrar) e pela lista de
/// propriedades sensiveis do <see cref="SaneadorDeEventosDeLog"/>.
/// </summary>
public static partial class SaneadorDeTexto
{
    public const string MarcadorDeCaminho = "<caminho>";
    public const string MarcadorDeArquivo = "<arquivo>";

    public static string Sanear(string texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return texto;
        }

        try
        {
            texto = UriDeArquivo().Replace(texto, MarcadorDeCaminho);
            texto = CaminhoUnc().Replace(texto, MarcadorDeCaminho);
            texto = CaminhoComUnidade().Replace(texto, MarcadorDeCaminho);
            texto = CaminhoRelativo().Replace(texto, MarcadorDeCaminho);
            return NomeDePdf().Replace(texto, MarcadorDeArquivo);
        }
        catch (RegexMatchTimeoutException)
        {
            // Entrada patologica: sem poder garantir o saneamento, nao grava o texto.
            return "<texto omitido: saneamento excedeu o tempo>";
        }
    }

    private const int Tempo = 2000;

    [GeneratedRegex(@"file:/{2,3}[^\s""'<>]*", RegexOptions.IgnoreCase, Tempo)]
    private static partial Regex UriDeArquivo();

    [GeneratedRegex(@"\\\\[^\\/\s""'<>|*?]+[\\/](?:(?!:line \d)[^\r\n""'<>|*?])*", RegexOptions.None, Tempo)]
    private static partial Regex CaminhoUnc();

    // Cada caractere so e consumido se nao iniciar ":line N" (sufixo das linhas de pilha), que fica de fora.
    [GeneratedRegex(@"(?<![A-Za-z0-9_])[A-Za-z]:[\\/](?:(?!:line \d)[^\r\n""'<>|*?])*", RegexOptions.None, Tempo)]
    private static partial Regex CaminhoComUnidade();

    [GeneratedRegex(@"(?<![\w.<>\-])(?:[\w.\-]+\\)+[^\\/\r\n""'<>|*?:]*", RegexOptions.None, Tempo)]
    private static partial Regex CaminhoRelativo();

    [GeneratedRegex(@"[^\\/\r\n""'<>|*?:]*\.pdf\b", RegexOptions.IgnoreCase, Tempo)]
    private static partial Regex NomeDePdf();
}
