using System.Globalization;
using System.Text;

namespace Alexandria.Application.Catalogo.Metadados;

/// <summary>Texto de titulo/autor higienizado e se o original tinha sinais de lixo (controle ou codificacao quebrada).</summary>
internal readonly record struct TextoHigienizado(string Texto, bool Suspeito);

/// <summary>
/// Higiene comum de titulo e autor (importacao e edicao manual): NFC, espacos colapsados, sem caracteres de formatacao
/// invisiveis (controles bidirecionais, largura zero, BOM). Espacos "de verdade" (tab, quebra de linha, NBSP, U+2028)
/// viram um espaco; controles sem valor de espaco e U+FFFD (texto que nao decodificou) sao removidos e marcam o texto
/// como suspeito: quem importa do PDF rejeita o campo, quem edita a mao so ganha o texto limpo.
/// </summary>
internal static class HigieneDeTexto
{
    public static TextoHigienizado Higienizar(string? bruto)
    {
        if (string.IsNullOrEmpty(bruto))
        {
            return new TextoHigienizado(string.Empty, false);
        }

        var saida = new StringBuilder(Math.Min(bruto.Length, 1024));
        var suspeito = false;
        var espacoPendente = false;
        foreach (var simbolo in bruto.EnumerateRunes())
        {
            if (simbolo == Rune.ReplacementChar)
            {
                suspeito = true; // U+FFFD real ou par substituto solto (a enumeracao o troca por U+FFFD)
            }
            else if (Rune.IsWhiteSpace(simbolo))
            {
                espacoPendente = saida.Length > 0;
            }
            else if (Rune.IsControl(simbolo))
            {
                suspeito = true;
            }
            else if (Rune.GetUnicodeCategory(simbolo) == UnicodeCategory.Format)
            {
                // invisivel (RLO, ZWSP, BOM...): descartado sem acusar, pois e ruido comum e inofensivo depois de removido
            }
            else
            {
                if (espacoPendente)
                {
                    saida.Append(' ');
                    espacoPendente = false;
                }

                saida.Append(simbolo.ToString());
            }
        }

        return new TextoHigienizado(saida.ToString().Normalize(NormalizationForm.FormC), suspeito);
    }

    /// <summary>Corta em <paramref name="limite"/> caracteres sem partir par substituto nem separar marca combinante.</summary>
    public static string Truncar(string texto, int limite)
    {
        if (texto.Length <= limite)
        {
            return texto;
        }

        var fim = 0;
        var elementos = StringInfo.GetTextElementEnumerator(texto);
        while (elementos.MoveNext())
        {
            var proximo = elementos.ElementIndex + ((string)elementos.Current).Length;
            if (proximo > limite)
            {
                break;
            }

            fim = proximo;
        }

        return texto[..fim].TrimEnd();
    }
}
