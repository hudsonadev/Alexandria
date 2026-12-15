using System.Text.RegularExpressions;

namespace Alexandria.Extractor;

/// <summary>
/// Validacao sintatica do caminho recebido por stdin, antes de tocar o disco. O cliente ja manda um caminho resolvido pelo
/// armazenamento (ARCHITECTURE 6.5); isto e a segunda barreira, dentro do processo que le o arquivo. So aceita caminho
/// absoluto de unidade local (X:\...): recusa relativo, UNC, prefixos de dispositivo (barra invertida dupla seguida de ? ou .), fluxos alternativos,
/// ".." , nomes de dispositivo do Windows e caracteres de controle ou invalidos.
/// </summary>
internal static partial class ValidadorDeCaminho
{
    public const int TamanhoMaximo = 4096;
    private const int TamanhoMaximoDoSegmento = 255;

    public static bool EhValido(string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho) || caminho.Length > TamanhoMaximo || !UnidadeLocal().IsMatch(caminho))
        {
            return false;
        }

        if (caminho.Any(c => c < ' ' || c is '<' or '>' or '"' or '|' or '?' or '*') || caminho.IndexOf(':', 2) >= 0)
        {
            return false;
        }

        var segmentos = caminho[3..].Split('\\', '/');
        return segmentos.Where(s => s.Length > 0).All(SegmentoValido);
    }

    private static bool SegmentoValido(string segmento) =>
        segmento.Length <= TamanhoMaximoDoSegmento
        && segmento != ".."
        && segmento != "."
        && !segmento.EndsWith(' ')
        && !segmento.EndsWith('.')
        && !NomeDeDispositivo().IsMatch(segmento);

    [GeneratedRegex(@"^[A-Za-z]:[\\/]")]
    private static partial Regex UnidadeLocal();

    // CON, PRN, AUX, NUL, COM1-9, LPT1-9 (inclusive com expoente), CONIN$, CONOUT$: valem com qualquer extensao (nul.pdf).
    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM[0-9\u00B9\u00B2\u00B3]|LPT[0-9\u00B9\u00B2\u00B3]|CONIN\$|CONOUT\$)(\..*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NomeDeDispositivo();
}
