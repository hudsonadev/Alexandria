using System.Globalization;
using System.Text;
using Alexandria.Application.Extracao;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>
/// Casos de ouro (arquivo <c>Golden/normalizacao.golden.txt</c>) e propriedades do normalizador sobre entradas aleatorias com SEMENTE FIXA
/// (reprodutivel; sem pacote de propriedades, que a lista 7(d) nao tem). A falha de uma propriedade diz a semente e o indice do caso.
/// </summary>
public class NormalizadorGoldenEPropriedadesTests
{
    private const int Semente = 20261212;
    private const int Amostras = 30_000;

    private static readonly string[] Pecas =
    [
        "a", "e", "o", "z", "A", "Z", "\u00E1", "\u00E7", "\u00C3", "0", "7", " ", "  ", "\t", "\r\n", "\n", "\r", "-", "\u2010", ".", ",", "'",
        "\uFFFE", "\uFFFF", "\u00AD", "\uFFFD", "\0", "\u0001", "\u0085", "\u009F", "\u0091", "\u0094", "\u2028", "\u2029", "\u00A0", "\u2003",
        "\uFB00", "\uFB01", "\uFB03", "\uFB06", "\u0301", "\u0303", "\u0327", "\u200B", "\u2060", "\uFEFF", "\uFDD0",
        "\uD800", "\uDC00", "\uD83D\uDE00", "\uD83F\uDFFE", "\U0001D7D8", "\u4E2D",
    ];

    [Fact]
    public void Golden_cada_caso_do_arquivo_bate_e_a_versao_do_arquivo_e_a_do_normalizador()
    {
        var caminho = Path.Combine(AppContext.BaseDirectory, "Extracao", "Golden", "normalizacao.golden.txt");
        var normalizador = new NormalizadorDeTexto();
        var casos = 0;
        var versaoDoArquivo = -1;
        var erros = new List<string>();

        foreach (var linha in File.ReadAllLines(caminho, Encoding.UTF8))
        {
            if (linha.Length == 0 || linha[0] == '#')
            {
                continue;
            }

            var partes = linha.Split('\t');
            Assert.InRange(partes.Length, 1, 2); // sem tabulacao = saida esperada vazia
            if (partes[0] == "versao")
            {
                versaoDoArquivo = int.Parse(partes[1], CultureInfo.InvariantCulture);
                continue;
            }

            casos++;
            var obtido = normalizador.Normalizar(Desescapar(partes[0]));
            var esperado = partes.Length == 2 ? Desescapar(partes[1]) : string.Empty;
            if (obtido != esperado)
            {
                erros.Add($"caso {casos}: esperado [{Mostrar(esperado)}] obtido [{Mostrar(obtido)}]");
            }
        }

        Assert.Equal(NormalizadorDeTexto.Versao, versaoDoArquivo);
        Assert.True(casos >= 8, "O golden perdeu casos.");
        Assert.True(erros.Count == 0, string.Join(Environment.NewLine, erros));
    }

    [Fact]
    public void Propriedade_nunca_lanca_e_a_saida_e_sempre_valida_e_numa_linha()
    {
        var n = new NormalizadorDeTexto();
        Para(Amostras, (texto, indice) =>
        {
            var saida = n.Normalizar(texto);
            Assert.True(NormalizadorDeTextoTests.SaidaEhValida(saida), Contexto(indice, texto, saida));
            Assert.DoesNotContain('\n', saida);
            Assert.DoesNotContain('\r', saida);
        });
    }

    [Fact]
    public void Propriedade_idempotente_normalizar_duas_vezes_e_igual_a_uma()
    {
        var n = new NormalizadorDeTexto();
        Para(Amostras, (texto, indice) =>
        {
            var uma = n.Normalizar(texto);
            var duas = n.Normalizar(uma);
            Assert.True(uma == duas, Contexto(indice, texto, uma) + " | segunda: " + Mostrar(duas));
        });
    }

    [Fact]
    public void Propriedade_ruido_dentro_de_uma_palavra_nao_muda_a_saida()
    {
        // Marca de hifen, hifen condicional, U+FFFD, NUL e invisiveis no meio da palavra: some sem deixar rastro.
        var n = new NormalizadorDeTexto();
        string[] ruidos = ["\uFFFE", "\u00AD", "\uFFFD", "\0", "\u0001", "\u200B", "\uFEFF", "\uFFFF"];
        var rng = new Random(Semente + 1);
        for (var i = 0; i < 5_000; i++)
        {
            var palavra = PalavraAleatoria(rng, 2, 12);
            var suja = new StringBuilder(palavra);
            for (var k = rng.Next(1, 4); k > 0; k--)
            {
                suja.Insert(rng.Next(0, suja.Length + 1), ruidos[rng.Next(ruidos.Length)]);
            }

            Assert.True(n.Normalizar(suja.ToString()) == palavra, $"semente {Semente + 1}, caso {i}: [{Mostrar(suja.ToString())}] deveria virar [{palavra}]");
        }
    }

    [Fact]
    public void Propriedade_hifenizacao_duas_partes_minusculas_separadas_por_hifen_e_quebra_viram_uma_palavra()
    {
        var n = new NormalizadorDeTexto();
        string[] quebras = ["\n", "\r\n", " \n", "\n  ", "\r", "\u2028", " \r\n \t"];
        var rng = new Random(Semente + 2);
        for (var i = 0; i < 5_000; i++)
        {
            var a = PalavraAleatoria(rng, 2, 8);
            var b = PalavraAleatoria(rng, 2, 8);
            var entrada = a + (rng.Next(2) == 0 ? "-" : "\u2010") + quebras[rng.Next(quebras.Length)] + b;

            Assert.True(n.Normalizar(entrada) == a + b, $"semente {Semente + 2}, caso {i}: [{Mostrar(entrada)}]");
        }
    }

    [Fact]
    public void Propriedade_espaco_em_branco_de_qualquer_tipo_entre_palavras_vira_um_espaco()
    {
        var n = new NormalizadorDeTexto();
        string[] brancos = [" ", "  ", "\t", "\r\n", "\n\n", "\u00A0", "\u2003", "\u3000", " \r\n\t "];
        var rng = new Random(Semente + 3);
        for (var i = 0; i < 5_000; i++)
        {
            var palavras = Enumerable.Range(0, rng.Next(1, 8)).Select(_ => PalavraAleatoria(rng, 1, 9)).ToArray();
            var entrada = new StringBuilder(brancos[rng.Next(brancos.Length)]);
            foreach (var p in palavras)
            {
                entrada.Append(p).Append(brancos[rng.Next(brancos.Length)]);
            }

            Assert.True(n.Normalizar(entrada.ToString()) == string.Join(' ', palavras), $"semente {Semente + 3}, caso {i}: [{Mostrar(entrada.ToString())}]");
        }
    }

    [Fact]
    public void Propriedade_texto_ja_limpo_so_perde_o_excesso_de_espaco()
    {
        var n = new NormalizadorDeTexto();
        var rng = new Random(Semente + 4);
        string[] limpas = ["a", "bc", "Jo\u00E3o", "mar\u00E7o", "1914", "e", "x-y", "\u4E2D\u6587", "\"", ".", ","];
        for (var i = 0; i < 5_000; i++)
        {
            var texto = string.Join(' ', Enumerable.Range(0, rng.Next(0, 12)).Select(_ => limpas[rng.Next(limpas.Length)]));

            Assert.Equal(texto, n.Normalizar(texto));
        }
    }

    private static void Para(int quantidade, Action<string, int> verificar)
    {
        var rng = new Random(Semente);
        for (var i = 0; i < quantidade; i++)
        {
            var sb = new StringBuilder();
            for (var k = rng.Next(0, 40); k > 0; k--)
            {
                sb.Append(Pecas[rng.Next(Pecas.Length)]);
            }

            verificar(sb.ToString(), i);
        }
    }

    private static string PalavraAleatoria(Random rng, int minimo, int maximo)
    {
        const string letras = "abcdefghijklmnopqrstuvwxyz";
        var tamanho = rng.Next(minimo, maximo + 1);
        return new string(Enumerable.Range(0, tamanho).Select(_ => letras[rng.Next(letras.Length)]).ToArray());
    }

    private static string Contexto(int indice, string texto, string saida) =>
        $"semente {Semente}, caso {indice}: entrada [{Mostrar(texto)}] saida [{Mostrar(saida)}]";

    private static string Mostrar(string texto) =>
        string.Concat(texto.Select(c => c is >= ' ' and < '\u007F' ? c.ToString() : $"\\u{(int)c:X4}"));

    /// <summary>
    /// Escapes do arquivo de ouro: dois arrobas seguidos de u (4 hex), U (8 hex), n, r, t, 0, ou de um terceiro arroba (um arroba literal).
    /// Isto evita que o proprio arquivo carregue caracteres invisiveis ou invalidos em UTF-8 (substituto solto).
    /// </summary>
    private static string Desescapar(string texto)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < texto.Length; i++)
        {
            if (texto[i] != '@' || i + 2 >= texto.Length || texto[i + 1] != '@')
            {
                sb.Append(texto[i]);
                continue;
            }

            switch (texto[i + 2])
            {
                case 'u':
                    sb.Append((char)int.Parse(texto.AsSpan(i + 3, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 6;
                    break;
                case 'U':
                    sb.Append(char.ConvertFromUtf32(int.Parse(texto.AsSpan(i + 3, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
                    i += 10;
                    break;
                case 'n':
                    sb.Append('\n');
                    i += 2;
                    break;
                case 'r':
                    sb.Append('\r');
                    i += 2;
                    break;
                case 't':
                    sb.Append('\t');
                    i += 2;
                    break;
                case '0':
                    sb.Append('\0');
                    i += 2;
                    break;
                case '@':
                    sb.Append('@');
                    i += 2;
                    break;
                default:
                    sb.Append(texto[i]);
                    break;
            }
        }

        return sb.ToString();
    }
}
