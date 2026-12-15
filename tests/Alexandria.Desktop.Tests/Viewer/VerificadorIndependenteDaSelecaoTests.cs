using System.Diagnostics;
using System.Globalization;
using System.Text;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// VERIFICADOR INDEPENDENTE do E4-1 (ARCHITECTURE 8.3 e 8.5: "48/48"). Para os 16 livros da amostra (copias; livros/ nunca e a origem), 3 casos
/// cada: uma palavra na 1a pagina com texto, uma linha no meio, um trecho multilinha mais adiante. A selecao e criada como um usuario faria
/// (arrastando o mouse real por Input.dispatchMouseEvent) e tambem por Range do DOM; o que o viewer diz (retangulos normalizados + citacao)
/// e comparado com a geometria dos MESMOS caracteres lida pelo PdfPig, um leitor de PDF que nao e o PDF.js. A escolha do alvo tambem vem do PdfPig.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class VerificadorIndependenteDaSelecaoTests : IClassFixture<AmbienteDoViewer>
{
    private const string PontuacaoPermitida = ".,;:!?'\"()-–—“”‘’«»";
    private const int MaximoDePaginasTentadas = 40;
    private const int MaximoDeAlvosPorPagina = 30;

    private readonly AmbienteDoViewer _amb;
    private readonly AjudanteDeSelecao _sel;
    private readonly ITestOutputHelper _saida;

    public VerificadorIndependenteDaSelecaoTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _sel = new AjudanteDeSelecao(ambiente);
        _saida = saida;
    }

    private enum Tipo
    {
        Palavra,
        Linha,
        Multilinha,
    }

    private sealed record Resultado(string Livro, Tipo Tipo, string Metodo, int Pagina, bool Passou, string Detalhe, double IouXMin, double ErroXMax, double ErroYMax, double ErroXRelativo, double ErroYRelativo, int Tentativas);

    // ---------- alvos (escolhidos pelo PdfPig) ----------

    private static bool Comum(string t) => t.All(c => char.IsLetterOrDigit(c) || PontuacaoPermitida.Contains(c, StringComparison.Ordinal));

    private static IEnumerable<AlvoDeSelecao> Alvos(Tipo tipo, PaginaDoOraculo pagina)
    {
        var centro = (pagina.Caixa[1] + pagina.Caixa[3]) / 2;
        var linhas = pagina.Linhas.OrderBy(l => Math.Abs(l.Base - centro)).ToList();
        switch (tipo)
        {
            case Tipo.Palavra:
                foreach (var l in linhas)
                {
                    foreach (var p in l.Palavras.Where(p => p.Texto.Length >= 6 && p.Texto.All(char.IsLetter)))
                    {
                        if (OraculoDePdf.LinhasDoTrecho(pagina, p.Texto) is { } esperadas)
                        {
                            yield return new AlvoDeSelecao(p.Texto, esperadas, "palavra '" + p.Texto + "'");
                        }
                    }
                }

                break;
            case Tipo.Linha:
                foreach (var l in linhas.Where(l => l.Palavras.Count >= 7))
                {
                    var texto = string.Concat(l.Palavras.Skip(1).Take(5).Select(p => p.Texto));
                    if (Comum(texto) && OraculoDePdf.LinhasDoTrecho(pagina, texto) is { } esperadas)
                    {
                        yield return new AlvoDeSelecao(texto, esperadas, "linha de 5 palavras");
                    }
                }

                break;
            default:
                var ordem = pagina.Linhas.OrderByDescending(l => l.Base).ToList();
                var porProximidade = Enumerable.Range(0, Math.Max(0, ordem.Count - 2)).OrderBy(i => Math.Abs(ordem[i + 1].Base - centro));
                foreach (var i in porProximidade)
                {
                    var (a, b, c) = (ordem[i], ordem[i + 1], ordem[i + 2]);
                    if (a.Palavras.Count < 4 || b.Palavras.Count < 4 || c.Palavras.Count < 4
                        || a.Base - b.Base > 2.5 * a.Fonte || b.Base - c.Base > 2.5 * a.Fonte)
                    {
                        continue;
                    }

                    var texto = string.Concat(a.Palavras.Skip(1).Select(p => p.Texto)) + string.Concat(b.Palavras.Select(p => p.Texto)) + string.Concat(c.Palavras.Take(c.Palavras.Count - 1).Select(p => p.Texto));
                    if (Comum(texto) && OraculoDePdf.LinhasDoTrecho(pagina, texto) is { } esperadas && esperadas.Count == 3)
                    {
                        yield return new AlvoDeSelecao(texto, esperadas, "3 linhas");
                    }
                }

                break;
        }
    }

    // ---------- o verificador ----------

    [FatoDoViewer]
    public async Task Verificador_independente_16_livros_x_3_casos_48_de_48_com_mouse_real_e_com_Range()
    {
        var resultados = new List<Resultado>();
        var cronometro = Stopwatch.StartNew();
        foreach (var relativo in _amb.Livros)
        {
            var nome = Path.GetFileName(relativo);
            var total = _amb.PaginasEsperadas[relativo];
            using var documento = PdfDocument.Open(Path.Combine(_amb.PastaDasCopias, nome), new ParsingOptions { UseLenientParsing = true });
            foreach (var (tipo, inicio) in new[] { (Tipo.Palavra, 1), (Tipo.Linha, Math.Max(1, total / 2)), (Tipo.Multilinha, Math.Max(1, total * 3 / 4)) })
            {
                resultados.AddRange(await VerificarAsync(relativo, nome, documento, total, tipo, inicio));
            }
        }

        var texto = Relatorio(resultados, cronometro.Elapsed);
        _saida.WriteLine(texto);
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_RESULTADOS_VIEWER");
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, "selecao-verificador.txt"), texto, Encoding.UTF8);
        }

        _amb.VerificarOriginaisIntactos();
        foreach (var metodo in new[] { "mouse", "range" })
        {
            var doMetodo = resultados.Where(r => r.Metodo == metodo).ToList();
            Assert.True(doMetodo.Count == 48 && doMetodo.All(r => r.Passou), $"{metodo}: {doMetodo.Count(r => r.Passou)}/{doMetodo.Count}. " + string.Join(" || ", doMetodo.Where(r => !r.Passou).Select(r => $"{r.Livro}/{r.Tipo}: {r.Detalhe}")));
        }
    }

    private async Task<List<Resultado>> VerificarAsync(string relativo, string nome, PdfDocument documento, int total, Tipo tipo, int inicio)
    {
        var tentativas = 0;
        for (var pagina = inicio; pagina <= Math.Min(total, inicio + MaximoDePaginasTentadas); pagina++)
        {
            PaginaDoOraculo oraculo;
            try
            {
                oraculo = OraculoDePdf.Ler(documento, pagina);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                continue;   // pagina que o PdfPig nao le: proxima (a falha fica no total de tentativas)
            }

            var alvos = Alvos(tipo, oraculo).Take(MaximoDeAlvosPorPagina).ToList();
            if (alvos.Count == 0)
            {
                continue;
            }

            var r = await _amb.Executar(() => _amb.Controlador.AbrirAsync(new PedidoDeAbertura(relativo, pagina)));
            Assert.True(r.Sucesso, "abrir " + relativo);
            await _sel.InstalarAsync();
            Assert.True(await _amb.EsperarAsync(async () => (await _amb.JsAsync($"document.querySelector('.page[data-n=\"{pagina}\"]')?.dataset.pronta === '1'")).GetBoolean(), TimeSpan.FromSeconds(20)));
            try
            {
                foreach (var alvo in alvos)
                {
                    tentativas++;
                    if (await _sel.PrepararAsync(pagina, alvo.Texto) != 1)
                    {
                        continue;   // o texto nao e unico (ou nao existe) na camada do PDF.js: outro alvo
                    }

                    var saida = new List<Resultado>();
                    foreach (var metodo in new[] { "range", "mouse" })
                    {
                        await _sel.LimparAsync();
                        if (metodo == "range")
                        {
                            await _sel.SelecionarPorRangeAsync();
                        }
                        else
                        {
                            await _sel.SelecionarPorMouseAsync(0);
                        }

                        var s = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == alvo.Texto);
                        if (s is null)
                        {
                            var vistas = string.Join("|", _amb.Selecoes.Select(x => x.TemSelecao ? string.Concat(x.Paginas.Select(p => p.Citacao)) : "(vazia)"));
                            saida.Add(new Resultado(nome, tipo, metodo, pagina, false, $"citacao diferente do alvo '{alvo.Texto}': '{vistas}'", 0, double.NaN, double.NaN, double.NaN, double.NaN, tentativas));
                            continue;
                        }

                        var p0 = s.Paginas.Count == 1 && s.Paginas[0].Pagina == pagina && !s.Incompleta ? s.Paginas[0] : null;
                        if (p0 is null)
                        {
                            saida.Add(new Resultado(nome, tipo, metodo, pagina, false, "selecao fora da pagina ou incompleta", 0, double.NaN, double.NaN, double.NaN, double.NaN, tentativas));
                            continue;
                        }

                        var m = Comparador.Comparar(oraculo, alvo.Linhas, p0.Retangulos);
                        var fonte = alvo.Linhas.Average(l => l.Fonte);
                        saida.Add(new Resultado(nome, tipo, metodo, pagina, m.Passou, m.Problema ?? "ok", m.IouXMin, m.ErroXMaxPt, m.ErroCentroYMaxPt,
                            m.Linhas.Count == 0 ? double.NaN : m.ErroXMaxPt / fonte, m.Linhas.Count == 0 ? double.NaN : m.ErroCentroYMaxPt / fonte, tentativas));
                    }

                    return saida;
                }
            }
            finally
            {
                await _sel.LimparAsync();
                Assert.True((await _amb.Executar(() => _amb.Controlador.FecharAsync())).Sucesso);
            }
        }

        return [.. new[] { "range", "mouse" }.Select(m => new Resultado(nome, tipo, m, 0, false, "nenhum alvo utilizavel nas paginas tentadas", 0, double.NaN, double.NaN, double.NaN, double.NaN, tentativas))];
    }

    private static string Relatorio(List<Resultado> resultados, TimeSpan duracao)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Verificador independente da selecao (E4-1): viewer REAL x PdfPig, 16 livros x 3 casos");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Tolerancia: borda horizontal <= max({Comparador.ToleranciaXMinimaPt} pt; {Comparador.ToleranciaXRelativa} x corpo); centro vertical <= {Comparador.ToleranciaYRelativa} x corpo; citacao igual ao alvo (sem espacos)");
        foreach (var metodo in new[] { "mouse", "range" })
        {
            var r = resultados.Where(x => x.Metodo == metodo).ToList();
            var v = r.Where(x => !double.IsNaN(x.ErroXMax)).ToList();
            sb.AppendLine($"{metodo}: acertos {r.Count(x => x.Passou)}/{r.Count}; por tipo: " + string.Join(", ", r.GroupBy(x => x.Tipo).Select(g => $"{g.Key} {g.Count(x => x.Passou)}/{g.Count()}")));
            sb.AppendLine($"   com a referencia estrita de {Comparador.ToleranciaXEstritaRelativa} x corpo: {r.Count(x => x.Passou && x.ErroXRelativo <= Comparador.ToleranciaXEstritaRelativa)}/{r.Count}");
            if (v.Count > 0)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"   iouX min {v.Min(x => x.IouXMin):F3}; erro de borda max {v.Max(x => x.ErroXMax):F2} pt ({v.Max(x => x.ErroXRelativo):F3} corpo); erro de centro Y max {v.Max(x => x.ErroYMax):F2} pt ({v.Max(x => x.ErroYRelativo):F3} corpo)");
                sb.AppendLine("   piores (erro X relativo): " + string.Join("; ", v.OrderByDescending(x => x.ErroXRelativo).Take(3).Select(x => $"{x.Livro} {x.Tipo} p{x.Pagina}: {x.ErroXMax:F2} pt ({x.ErroXRelativo:F3})")));
                sb.AppendLine("   piores (erro Y relativo): " + string.Join("; ", v.OrderByDescending(x => x.ErroYRelativo).Take(3).Select(x => $"{x.Livro} {x.Tipo} p{x.Pagina}: {x.ErroYMax:F2} pt ({x.ErroYRelativo:F3})")));
            }
        }

        sb.AppendLine("livro | caso | metodo | pagina | tentativas | resultado | iouX | erroX pt | erroY pt");
        foreach (var x in resultados)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{x.Livro} | {x.Tipo} | {x.Metodo} | {x.Pagina} | {x.Tentativas} | {(x.Passou ? "ok" : x.Detalhe)} | {x.IouXMin:F3} | {x.ErroXMax:F2} | {x.ErroYMax:F2}");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"duracao {duracao.TotalSeconds:F0} s");
        return sb.ToString();
    }
}
