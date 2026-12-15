using System.Globalization;
using System.Text;

namespace Alexandria.Infrastructure.Armazenamento;

/// <summary>
/// Regras de nome de arquivo do Windows aplicadas ao que vem do usuario (ARCHITECTURE 4.1 e 6.5):
/// so o nome final, sem caracteres invalidos, sem nome de dispositivo, sem ponto/espaco no fim, NFC e limite de tamanho.
/// </summary>
internal static class NomeDeArquivoSeguro
{
    public const int LimiteDoNome = 80;
    public const string Extensao = ".pdf";
    public const string NomePadrao = "livro";
    private const int LimiteDoSistema = 255;

    private static readonly char[] Invalidos = ['"', '<', '>', ':', '|', '?', '*', '/', '\\'];

    private static readonly HashSet<string> Dispositivos = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
    };

    /// <summary>Transforma qualquer texto em um nome valido terminado em .pdf. Nunca falha.</summary>
    public static string Sanitizar(string? nomeOriginal)
    {
        var texto = nomeOriginal ?? string.Empty;
        texto = texto[(texto.LastIndexOfAny(['/', '\\']) + 1)..];
        texto = Limpar(texto).Normalize(NormalizationForm.FormC);
        texto = texto.TrimEnd(' ', '.');
        if (texto.EndsWith(Extensao, StringComparison.OrdinalIgnoreCase))
        {
            texto = Aparar(texto[..^Extensao.Length]);
        }

        texto = Aparar(Truncar(texto));
        if (texto.Length == 0)
        {
            texto = NomePadrao;
        }

        if (EhNomeReservado(texto))
        {
            texto = "_" + texto;
        }

        return texto + Extensao;
    }

    /// <summary>Confere um nome ja gravado (terceiro segmento do rel_path), sem reescreve-lo.</summary>
    public static bool EhSeguro(string? nome)
    {
        if (string.IsNullOrEmpty(nome) || nome.Length > LimiteDoSistema)
        {
            return false;
        }

        if (nome[^1] is ' ' or '.' || nome[0] == ' ' || EhNomeReservado(nome))
        {
            return false;
        }

        for (var i = 0; i < nome.Length; i++)
        {
            if (Classificar(nome, ref i) != ClasseDeCaractere.Aceito)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Nome de dispositivo do Windows (CON, NUL, COM1...), com ou sem extensao, em qualquer caixa.</summary>
    public static bool EhNomeReservado(string nome)
    {
        var ponto = nome.IndexOf('.');
        var raiz = (ponto >= 0 ? nome[..ponto] : nome).TrimEnd(' ');
        if (Dispositivos.Contains(raiz))
        {
            return true;
        }

        return raiz.Length == 4
            && (raiz.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || raiz.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
            && (raiz[3] is >= '0' and <= '9' or '\u00B9' or '\u00B2' or '\u00B3');
    }

    private enum ClasseDeCaractere
    {
        Aceito,
        Descartar,
        Substituir,
    }

    private static string Limpar(string texto)
    {
        var resultado = new StringBuilder(texto.Length);
        for (var i = 0; i < texto.Length; i++)
        {
            var inicio = i;
            switch (Classificar(texto, ref i))
            {
                case ClasseDeCaractere.Aceito:
                    resultado.Append(texto, inicio, i - inicio + 1);
                    break;
                case ClasseDeCaractere.Substituir:
                    resultado.Append('_');
                    break;
            }
        }

        return resultado.ToString();
    }

    /// <summary>Classifica o caractere em <paramref name="i"/> (avanca i se for par substituto valido).</summary>
    private static ClasseDeCaractere Classificar(string texto, ref int i)
    {
        var c = texto[i];
        if (char.IsHighSurrogate(c) && i + 1 < texto.Length && char.IsLowSurrogate(texto[i + 1]))
        {
            i++;
            return ClasseDeCaractere.Aceito;
        }

        if (char.IsSurrogate(c) || Array.IndexOf(Invalidos, c) >= 0)
        {
            return ClasseDeCaractere.Substituir;
        }

        return CharUnicodeInfo.GetUnicodeCategory(c) switch
        {
            UnicodeCategory.Control or UnicodeCategory.Format => ClasseDeCaractere.Descartar,
            UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => ClasseDeCaractere.Substituir,
            _ => ClasseDeCaractere.Aceito,
        };
    }

    private static string Aparar(string texto) => texto.Trim(' ', '.');

    private static string Truncar(string texto)
    {
        if (texto.Length <= LimiteDoNome)
        {
            return texto;
        }

        var resultado = new StringBuilder();
        var elementos = StringInfo.GetTextElementEnumerator(texto);
        while (elementos.MoveNext())
        {
            var elemento = (string)elementos.Current;
            if (resultado.Length + elemento.Length > LimiteDoNome)
            {
                break;
            }

            resultado.Append(elemento);
        }

        return resultado.ToString();
    }
}
