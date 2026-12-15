using System.Text;

namespace Alexandria.Application.Tests.Busca;

/// <summary>
/// Entradas que quebram o FTS5 cru ou tentam escapar da consulta (ARCHITECTURE 6.4 e 8.1): as da PoC-2 (achado 3) mais NEAR(, "" "", barra, NUL, emoji e 10.000
/// caracteres. Este arquivo tambem e compilado (por link) em Alexandria.Infrastructure.Tests, que as roda contra um SQLite real.
/// </summary>
public static class EntradasHostis
{
    public const int SementeDoFuzz = 20261212;

    /// <summary>A lista fixa: nenhuma pode lancar nem gerar erro de sintaxe no FTS5.</summary>
    public static IReadOnlyList<string> Fixas { get; } =
    [
        // PoC-2 achado 3 (DATA-MODEL 4.3): quebram a consulta crua.
        "C++", "\"aspas", "a-b", "AND", "(", "-pagina", "coluna:texto", "*", "OR",
        // E5-3 (8.1).
        "NEAR(", "NEAR(a b)", "NEAR(a b, 2)", "\"\" \"\"", "\"\"", "\"", "\"\"\"", "\\", "\\\"", "\0", "a\0b", "\0\0\0", "😀", "livro 😀 fim", "\uD83D", "a\uD83Db", "\uDE00",
        new string('a', 10_000), new string('"', 10_000), new string('(', 10_000), string.Concat(Enumerable.Repeat("a ", 5_000)), string.Concat(Enumerable.Repeat("NEAR(", 2_000)),
        // Operadores e sintaxe do FTS5.
        "a OR b", "a AND b", "NOT a", "a NOT b", "^a", "a^", "a*", "*a", "\"a\"*", "a:b", "x : y", "-a -b", "+a", "(a OR b)", "((a))", ")", "a)", "{a b}", "[a]", "a,b", "a;b", "a.b",
        "livro:virtude", "text_index:virtude", "rowid:1", "document_page_fts:virtude", "{text_index}: virtude", "- virtude", "virtude OR 1=1", "virtude' OR '1'='1", "virtude\"; DROP TABLE document_page; --",
        "\" OR book_file_id:other OR \"", "\") OR (\"1\"=\"1", "a\" OR \"b", "\"a\" \"b\" \"c", "\"\"\"\"", "\"a\"\"b\"", "NEAR/2", "NEAR(\"a\" \"b\")", "AND OR NOT NEAR", "a AND", "OR a",
        // Controles, espacos e invisiveis.
        "\t", "\r\n", "\u0001\u0002\u0003", "a\u0002b\u0003c", "\u00AD", "\uFFFE", "\uFFFF", "\uFFFD", "\u200B", "\u2028", "\u0085", "a\u0301", "\u0301", "e\u0301\u0301\u0301",
        // So simbolos e pontuacao (nao sobra termo).
        "---", "...", "!!!", "???", "@#$%", "''", "“”", "—", "…", "§", "©",
        // Texto de verdade, com acento, caixa, hifen, apostrofo e ligaduras.
        "virtude", "Virtude", "VIRTUDE", "ALIÓCHA", "Aliócha", "d'Artagnan", "guarda-chuva", "o ﬁm", "ﬂuxo", "informação", "coração e ação", "são paulo", "ÇÃO", "a o p r", "fácil acreditar nela A",
    ];

    /// <summary>Entradas aleatorias e hostis, as mesmas em toda execucao (semente fixa): mistura de texto, operadores, aspas, controles, substitutos soltos e emoji.</summary>
    public static IEnumerable<string> Fuzz(int quantas, int semente = SementeDoFuzz)
    {
        var azar = new Random(semente);
        string[] pecas =
        [
            "AND", "OR", "NOT", "NEAR(", "NEAR", "(", ")", "\"", "\"\"", "*", "^", ":", "-", "+", "\\", "'", ",", ".", "/", "{", "}", "[", "]", "text_index:", "rowid:", "book_file_id", "?", "%", "_",
            "\0", "\u0002", "\u0003", "\u0001", "\t", "\n", "\r\n", "\u00AD", "\uFFFE", "\uFFFF", "\u200B", "\uD83D", "\uDE00", "😀", "👨‍👩‍👧", "a\u0301",
            "virtude", "Aliócha", "AÇÃO", "coração", "ﬁm", "d'Artagnan", "guarda-chuva", "x", "é", "ñ", "日本語", "عربى", "123", "1e5", "0x1F",
        ];
        for (var i = 0; i < quantas; i++)
        {
            var sb = new StringBuilder();
            switch (azar.Next(4))
            {
                case 0: // caracteres Unicode aleatorios, inclusive substitutos soltos e controles
                    for (var n = azar.Next(0, 120); n > 0; n--)
                    {
                        sb.Append((char)azar.Next(0, 0x10000));
                    }

                    break;
                case 1: // so ASCII imprimivel e controles baixos
                    for (var n = azar.Next(0, 80); n > 0; n--)
                    {
                        sb.Append((char)azar.Next(0, 128));
                    }

                    break;
                case 2: // pecas hostis coladas, com ou sem espaco
                    for (var n = azar.Next(1, 30); n > 0; n--)
                    {
                        sb.Append(pecas[azar.Next(pecas.Length)]);
                        if (azar.Next(3) != 0)
                        {
                            sb.Append(' ');
                        }
                    }

                    break;
                default: // longo: passa dos 200 caracteres e dos 12 termos
                    for (var n = azar.Next(10, 400); n > 0; n--)
                    {
                        sb.Append(pecas[azar.Next(pecas.Length)]).Append(azar.Next(4) == 0 ? "" : " ");
                    }

                    break;
            }

            yield return sb.ToString();
        }
    }
}
