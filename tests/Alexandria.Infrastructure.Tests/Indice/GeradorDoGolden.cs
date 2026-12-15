using System.Globalization;
using System.Text;
using System.Text.Json;
using Alexandria.Infrastructure.Tests.Amostra;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>
/// GERADOR (nao e teste de regressao): so roda com ALEXANDRIA_GERAR_GOLDEN=1. Le os resultados da PoC-2 (PDFium 157, real-d05/busca-docnet-pdfium.txt: termo e paginas,
/// SEM tocar no codigo do produto) e confere cada consulta por um segundo motor independente (PdfPig GetWords, nunca page.Text). A PoC lista so as 8 primeiras
/// paginas quando ha mais; nesses casos o conjunto e completado com o PdfPig SO se a contagem (n) e as 8 primeiras baterem com a PoC; senao fica parcial e o teste so
/// confere contagem e prefixo. Nenhum trecho de livro e gravado: so o termo digitado e numeros de pagina.
/// </summary>
public sealed class GeradorDoGolden(ITestOutputHelper saida)
{
    [Fact]
    public void Gerar()
    {
        if (Environment.GetEnvironmentVariable("ALEXANDRIA_GERAR_GOLDEN") != "1" || !LocalizadorDaAmostra.Disponivel)
        {
            return;
        }

        var raiz = LocalizadorDaAmostra.RaizDoRepositorio();
        var fonte = Path.Combine(raiz, "poc", "poc2-extracao-fts5", "real-d05", "busca-docnet-pdfium.txt");
        var porLivro = new Dictionary<string, List<ConsultaGolden>>();
        var truncadas = new Dictionary<string, (int N, List<int> Primeiras)>();
        foreach (var linha in File.ReadLines(fonte).Where(l => l.StartsWith("Q|", StringComparison.Ordinal)))
        {
            var c = linha.Split('|');
            var livro = c[2];
            var termo = c[5];
            var frase = c[3] == "frase";
            var digitado = frase ? termo : termo.Trim('"');
            var lista = c[6]["paginas=".Length..];
            var n = int.Parse(c[7]["n=".Length..], CultureInfo.InvariantCulture);
            var truncada = lista.EndsWith("...", StringComparison.Ordinal);
            var paginas = lista.Replace("...", "", StringComparison.Ordinal).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
            var itens = porLivro.TryGetValue(livro, out var l) ? l : porLivro[livro] = [];
            var item = new ConsultaGolden
            {
                Id = $"{livro}-{c[3]}-{itens.Count / 3 + 1}-{c[4]}",
                Categoria = c[3],
                Variante = c[4],
                Digitado = digitado,
                Paginas = paginas,
                Origem = "poc2",
            };
            if (truncada)
            {
                truncadas[item.Id] = (n, paginas);
            }

            itens.Add(item);
        }

        Directory.CreateDirectory(GoldenDoLivro.Pasta);
        foreach (var (livro, consultas) in porLivro)
        {
            var pdf = Path.Combine(LocalizadorDaAmostra.Pasta, livro + ".pdf");
            var indice = IndicePdfPig(pdf, out var total);
            foreach (var q in consultas)
            {
                var achadas = Achar(indice, q.Digitado);
                if (truncadas.TryGetValue(q.Id, out var t))
                {
                    var prefixoBate = achadas.Count == t.N && achadas.Take(t.Primeiras.Count).SequenceEqual(t.Primeiras);
                    if (prefixoBate)
                    {
                        q.Paginas = achadas;
                        q.Origem = "poc2+pdfpig";
                    }
                    else
                    {
                        q.Origem = $"poc2-parcial(n={t.N})";
                    }
                }

                var golden = q.Paginas;
                q.SoNoGolden = [.. golden.Except(achadas)];
                q.SoNoPdfPig = q.Origem.StartsWith("poc2-parcial", StringComparison.Ordinal) ? [] : [.. achadas.Except(golden)];
                q.PdfPig = q.SoNoGolden.Count == 0 && q.SoNoPdfPig.Count == 0 ? "igual" : "diferente";
            }

            var arquivo = new GoldenDoLivro
            {
                Livro = livro + ".pdf",
                TotalPaginas = total,
                Fonte = "poc/poc2-extracao-fts5/real-d05/busca-docnet-pdfium.txt (PDFium 157); conferencia: PdfPig GetWords",
                Consultas = consultas,
            };
            File.WriteAllText(Path.Combine(GoldenDoLivro.Pasta, livro + ".json"), JsonSerializer.Serialize(arquivo, GoldenDoLivro.Opcoes) + "\n", new UTF8Encoding(false));
            saida.WriteLine($"{livro}: {consultas.Count} consultas, {consultas.Count(q => q.PdfPig == "igual")} iguais ao PdfPig");
        }
    }

    /// <summary>Tokens (sem acento, minusculos, letras e digitos) de cada pagina, a partir das palavras do PdfPig.</summary>
    internal static List<string[]> IndicePdfPig(string pdf, out int total)
    {
        using var doc = PdfDocument.Open(pdf);
        total = doc.NumberOfPages;
        var paginas = new List<string[]>(total);
        for (var p = 1; p <= total; p++)
        {
            paginas.Add([.. doc.GetPage(p).GetWords().SelectMany(w => Tokens(w.Text))]);
        }

        return paginas;
    }

    internal static List<int> Achar(List<string[]> paginas, string digitado)
    {
        var termos = Tokens(digitado.Trim('"')).ToArray();
        var achadas = new List<int>();
        if (termos.Length == 0)
        {
            return achadas;
        }

        for (var i = 0; i < paginas.Count; i++)
        {
            var t = paginas[i];
            for (var j = 0; j + termos.Length <= t.Length; j++)
            {
                if (t.AsSpan(j, termos.Length).SequenceEqual(termos))
                {
                    achadas.Add(i + 1);
                    break;
                }
            }
        }

        return achadas;
    }

    internal static IEnumerable<string> Tokens(string texto)
    {
        var atual = new StringBuilder();
        foreach (var ch in texto.Normalize(NormalizationForm.FormD))
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat is UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(ch))
            {
                atual.Append(char.ToLowerInvariant(ch));
            }
            else if (atual.Length > 0)
            {
                yield return atual.ToString();
                atual.Clear();
            }
        }

        if (atual.Length > 0)
        {
            yield return atual.ToString();
        }
    }
}
