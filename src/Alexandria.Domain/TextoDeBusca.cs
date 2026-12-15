using System.Globalization;
using System.Text;

namespace Alexandria.Domain;

/// <summary>
/// Normalizacao de busca de titulo e autor (DATA-MODEL 4: NFD, sem marcas, minusculas, espacos colapsados).
/// A mesma funcao grava title_sort, author_sort e search_key e, no E2-6, normaliza o termo digitado.
/// </summary>
public static class TextoDeBusca
{
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var saida = new StringBuilder(decomposto.Length);
        var espacoPendente = false;
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                espacoPendente = saida.Length > 0;
                continue;
            }

            if (espacoPendente)
            {
                saida.Append(' ');
                espacoPendente = false;
            }

            saida.Append(char.ToLowerInvariant(c));
        }

        return saida.ToString();
    }
}
