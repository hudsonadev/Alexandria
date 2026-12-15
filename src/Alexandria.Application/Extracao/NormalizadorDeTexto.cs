using System.Text;
using System.Text.RegularExpressions;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Normalizacao do texto de indexacao (ARCHITECTURE 4.6; PoC-2 A4 e A8.5). Regras, na ordem em que valem:
/// <list type="number">
/// <item>Antes de qualquer <c>Normalize</c> (que lanca <see cref="ArgumentException"/> com U+FFFE, U+FFFF e substitutos soltos): remover U+FFFE e U+00AD (marcas de hifen de
/// quebra; levam junto uma quebra de linha logo depois, se houver, para a palavra fechar), U+FFFF e todos os nao-caracteres Unicode, substitutos soltos, U+FFFD,
/// NUL e demais controles (C0 e C1), e os invisiveis U+200B, U+2060 e U+FEFF.</item>
/// <item>Ligaduras U+FB00 a U+FB06 viram letras comuns; aspas C1 U+0091 a U+0094 viram aspas ASCII (' e "). Tudo isto ainda antes da forma NFC,
/// para a forma final ser estavel (NFC depois de trocar a ligadura por letras poderia compor com um acento seguinte).</item>
/// <item>Dobra de letras sem decomposicao Unicode (versao 2, DEC-045), que o tokenizador do FTS5 nao dobra sozinho: U+00F8 e U+00D8 (o barrado) viram o e O; U+0142 e U+0141 viram l e L;
/// U+0111 e U+0110 viram d e D; U+0127 e U+0126 viram h e H; U+0167 e U+0166 viram t e T; U+0131 (i sem ponto) vira i. A caixa e preservada (a caixa e do tokenizador). Vale tambem para a consulta
/// (o construtor de consulta usa esta mesma funcao). Feita antes da forma NFC (nenhuma delas tem decomposicao, entao a ordem nao muda o resultado).</item>
/// <item>Forma NFC (nao NFKC: NFKC mexeria em ordinais, fracoes e formas de compatibilidade que o usuario digita e le).</item>
/// <item>Hifenizacao: letra, hifen (U+002D ou U+2010), quebra de linha, letra minuscula: remove o hifen e a quebra ("mami-\nfero" vira "mamifero"; compostos
/// legitimos quebrados na linha tambem se juntam, aceito na PoC-2).</item>
/// <item>Quebras de linha e espacos repetidos viram um unico espaco; as pontas sao aparadas.</item>
/// </list>
/// NAO faz: colar letras espacadas, excluir cabecalhos e rodapes, stemming (ARCHITECTURE 4.6, linhas 7 a 9: fora do MVP, DEC de 7(j)).
/// Idempotente: <c>Normalizar(Normalizar(t)) == Normalizar(t)</c> (um teste de propriedade confere).
/// </summary>
public sealed partial class NormalizadorDeTexto : INormalizadorDeTexto
{
    /// <summary>Versao 2: regras acima (a 1 nao dobrava as letras do passo de dobra, DEC-045). Sobe a cada mudanca que altere a saida de algum texto.</summary>
    public const int Versao = 2;

    private const int ProximaQuebraNaoEncontrada = -1;

    public int VersaoDoNormalizador => Versao;

    public string Normalizar(string? textoBruto)
    {
        if (string.IsNullOrEmpty(textoBruto))
        {
            return string.Empty;
        }

        var limpo = Limpar(textoBruto);
        var composto = limpo.Normalize(NormalizationForm.FormC);
        var semHifenDeQuebra = HifenDeFimDeLinha().Replace(composto, string.Empty);
        return EspacosEQuebras().Replace(semHifenDeQuebra, " ").Trim();
    }

    /// <summary>Passo 1 e 2: uma varredura que remove o que faria <c>Normalize</c> lancar ou o que nao e texto, e troca ligaduras e aspas C1.</summary>
    private static string Limpar(string texto)
    {
        var saida = new StringBuilder(texto.Length);
        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];

            if (char.IsHighSurrogate(c) && i + 1 < texto.Length && char.IsLowSurrogate(texto[i + 1]))
            {
                var ponto = char.ConvertToUtf32(c, texto[i + 1]);
                if ((ponto & 0xFFFE) != 0xFFFE)
                {
                    saida.Append(c).Append(texto[i + 1]);
                }

                i++;
                continue;
            }

            if (char.IsSurrogate(c))
            {
                continue; // substituto solto: faria Normalize lancar
            }

            switch (c)
            {
                case '\uFFFE' or '\u00AD':
                    i = PularQuebraDepoisDaMarca(texto, i);
                    continue;
                case '\uFFFF' or '\uFFFD' or '\u200B' or '\u2060' or '\uFEFF':
                    continue;
                case >= '\uFDD0' and <= '\uFDEF':
                    continue; // nao-caracteres Unicode
                case '\r' or '\u0085' or '\u2028' or '\u2029':
                    saida.Append('\n');
                    if (c == '\r' && i + 1 < texto.Length && texto[i + 1] == '\n')
                    {
                        i++;
                    }

                    continue;
                case '\t' or '\f' or '\v':
                    saida.Append(' ');
                    continue;
                case '\u0091' or '\u0092':
                    saida.Append('\'');
                    continue;
                case '\u0093' or '\u0094':
                    saida.Append('"');
                    continue;
                case >= '\uFB00' and <= '\uFB06':
                    saida.Append(Ligadura(c));
                    continue;
                case '\u00F8' or '\u00D8' or '\u0142' or '\u0141' or '\u0111' or '\u0110' or '\u0127' or '\u0126' or '\u0167' or '\u0166' or '\u0131':
                    saida.Append(Dobrar(c));
                    continue;
            }

            if (char.IsControl(c) && c != '\n')
            {
                continue; // NUL e demais C0/C1
            }

            saida.Append(c);
        }

        return saida.ToString();
    }

    /// <summary>
    /// Depois de uma marca de hifen (U+FFFE ou U+00AD): se vier espaco/tab e uma quebra de linha, engole tudo, junto com o recuo da linha seguinte.
    /// Devolve o indice do ultimo caractere consumido (a propria marca, se nao houver quebra).
    /// </summary>
    private static int PularQuebraDepoisDaMarca(string texto, int indiceDaMarca)
    {
        var j = indiceDaMarca + 1;
        while (j < texto.Length && texto[j] is ' ' or '\t')
        {
            j++;
        }

        var quebra = QuebraEmDiante(texto, j);
        if (quebra == ProximaQuebraNaoEncontrada)
        {
            return indiceDaMarca;
        }

        j = quebra;
        while (j < texto.Length && texto[j] is ' ' or '\t')
        {
            j++;
        }

        return j - 1;
    }

    /// <summary>Se em <paramref name="j"/> ha uma quebra de linha (LF, CR, CRLF, NEL, LS, PS), devolve o indice logo depois dela.</summary>
    private static int QuebraEmDiante(string texto, int j)
    {
        if (j >= texto.Length)
        {
            return ProximaQuebraNaoEncontrada;
        }

        return texto[j] switch
        {
            '\r' => j + 1 < texto.Length && texto[j + 1] == '\n' ? j + 2 : j + 1,
            '\n' or '\u0085' or '\u2028' or '\u2029' => j + 1,
            _ => ProximaQuebraNaoEncontrada,
        };
    }

    /// <summary>A tabela exata da dobra (contrato que o viewer espelha): ø/Ø, ł/Ł, đ/Đ, ħ/Ħ, ŧ/Ŧ e ı.</summary>
    internal static char Dobrar(char c) => c switch
    {
        '\u00F8' => 'o',
        '\u00D8' => 'O',
        '\u0142' => 'l',
        '\u0141' => 'L',
        '\u0111' => 'd',
        '\u0110' => 'D',
        '\u0127' => 'h',
        '\u0126' => 'H',
        '\u0167' => 't',
        '\u0166' => 'T',
        _ => 'i', // U+0131
    };

    private static string Ligadura(char c) => c switch
    {
        '\uFB00' => "ff",
        '\uFB01' => "fi",
        '\uFB02' => "fl",
        '\uFB03' => "ffi",
        '\uFB04' => "ffl",
        '\uFB05' => "st",
        _ => "st", // U+FB06
    };

    // Letra, hifen, [espacos], quebra, [espacos], letra minuscula. Os espacos sao qualquer um menos a propria quebra.
    [GeneratedRegex(@"(?<=\p{L})[-\u2010][^\S\n]*\n[^\S\n]*(?=\p{Ll})", RegexOptions.CultureInvariant)]
    private static partial Regex HifenDeFimDeLinha();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex EspacosEQuebras();
}
