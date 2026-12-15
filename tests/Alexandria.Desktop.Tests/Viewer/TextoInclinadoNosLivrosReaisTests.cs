using System.Globalization;
using System.Text;
using Alexandria.Desktop.Viewer;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E4-5 na amostra real: nas copias dos livros que tem letras com matriz nao horizontal (PdfPig: Karamazov, Frankenstein, 1984, Memorias do
/// Subsolo, A Republica), localiza as paginas, classifica cada trecho (capitular, numero, ornamento ou texto de verdade) e seleciona com o mouse real
/// os trechos de texto. livros/ nunca e origem direta (copias), hashes conferidos antes e depois.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class TextoInclinadoNosLivrosReaisTests : IClassFixture<AmbienteDoViewer>
{
    private static readonly string[] Livros = ["os-irmaos-karamazov.pdf", "frankenstein.pdf", "1984.pdf", "memorias-do-subsolo.pdf", "a-republica.pdf"];

    private readonly AmbienteDoViewer _amb;
    private readonly AjudanteDeSelecao _sel;
    private readonly ITestOutputHelper _saida;

    public TextoInclinadoNosLivrosReaisTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _sel = new AjudanteDeSelecao(ambiente);
        _saida = saida;
    }

    internal enum Classe
    {
        Capitular,
        Numero,
        Ornamento,
        Texto,
    }

    internal sealed record TrechoGirado(int Pagina, string Texto, double Corpo, double Graus, Classe Classe, int Rotate, bool Obliquo = false, bool Resolvido = true, double Cisalhamento = 0);

    /// <summary>
    /// Varre as paginas com o PdfPig. Dois tipos de item "nao horizontal": GIRADO (a linha de base nao e horizontal: Letter.StartBaseLine/EndBaseLine) e
    /// OBLIQUO (matriz de texto com cisalhamento, <c>Tm</c> com c diferente de 0: italico simulado; a linha de base e horizontal). Para cada um,
    /// o texto do trecho (letras contiguas na mesma linha de base a partir do ponto do Tm) e a classe.
    /// </summary>
    internal static List<TrechoGirado> Varrer(string caminho, int ate = int.MaxValue)
    {
        var achados = new List<TrechoGirado>();
        using var documento = PdfDocument.Open(caminho, new ParsingOptions { UseLenientParsing = true });
        var total = Math.Min(documento.NumberOfPages, ate);
        for (var n = 1; n <= total; n++)
        {
            Page p;
            List<Letter> letras;
            try
            {
                p = documento.GetPage(n);
                letras = p.Letters.ToList();
            }
            catch
            {
                continue;
            }

            var rotate = p.Rotation.Value;
            var corte = p.CropBox.Bounds;
            // Girados: letras cuja linha de base nao e horizontal.
            var atual = new List<Letter>();
            void Fechar()
            {
                if (atual.Count > 0)
                {
                    achados.Add(Classificar(n, atual, rotate, 0));
                    atual = [];
                }
            }

            foreach (var l in letras)
            {
                if (Math.Abs(Angulo(l)) < 0.05 || Math.Abs(Math.Abs(Angulo(l)) - 180) < 0.05)
                {
                    Fechar();
                    continue;
                }

                if (atual.Count > 0 && (Distancia(l.StartBaseLine, atual[^1].EndBaseLine) > 0.8 * Math.Max(l.PointSize, atual[^1].PointSize) || Math.Abs(Angulo(l) - Angulo(atual[^1])) > 2))
                {
                    Fechar();
                }

                atual.Add(l);
            }

            Fechar();

            // Obliquos: cada Tm com cisalhamento (c != 0) abre um trecho na posicao (e, f) levada pela CTM.
            var ctm = new double[] { 1, 0, 0, 1, 0, 0 };
            var pilha = new Stack<double[]>();
            foreach (var op in p.Operations)
            {
                switch (op)
                {
                    case UglyToad.PdfPig.Graphics.Operations.SpecialGraphicsState.Push:
                        pilha.Push((double[])ctm.Clone());
                        break;
                    case UglyToad.PdfPig.Graphics.Operations.SpecialGraphicsState.Pop when pilha.Count > 0:
                        ctm = pilha.Pop();
                        break;
                    case UglyToad.PdfPig.Graphics.Operations.SpecialGraphicsState.ModifyCurrentTransformationMatrix cm when cm.Value.Length >= 6:
                        var m = cm.Value;
                        ctm = [(m[0] * ctm[0]) + (m[1] * ctm[2]), (m[0] * ctm[1]) + (m[1] * ctm[3]), (m[2] * ctm[0]) + (m[3] * ctm[2]), (m[2] * ctm[1]) + (m[3] * ctm[3]),
                            (m[4] * ctm[0]) + (m[5] * ctm[2]) + ctm[4], (m[4] * ctm[1]) + (m[5] * ctm[3]) + ctm[5]];
                        break;
                    case UglyToad.PdfPig.Graphics.Operations.TextPositioning.SetTextMatrix tm when tm.Value.Length >= 6 && Math.Abs(tm.Value[1]) < 1e-6 && Math.Abs(tm.Value[2]) > 1e-6:
                        var x = (tm.Value[4] * ctm[0]) + (tm.Value[5] * ctm[2]) + ctm[4];
                        var y = (tm.Value[4] * ctm[1]) + (tm.Value[5] * ctm[3]) + ctm[5];
                        var i = letras.FindIndex(l => Math.Abs(l.StartBaseLine.X + corte.Left - x) < 1.0 && Math.Abs(l.StartBaseLine.Y + corte.Bottom - y) < 1.0);
                        if (i < 0)
                        {
                            achados.Add(new TrechoGirado(n, string.Empty, 0, 0, Classe.Ornamento, rotate, Obliquo: true, Resolvido: false));
                            break;
                        }

                        var run = new List<Letter> { letras[i] };
                        for (var k = i + 1; k < letras.Count && run.Count < 80; k++)
                        {
                            if (Math.Abs(letras[k].StartBaseLine.Y - letras[i].StartBaseLine.Y) > 0.3 || Distancia(letras[k].StartBaseLine, run[^1].EndBaseLine) > 0.8 * letras[k].PointSize)
                            {
                                break;
                            }

                            run.Add(letras[k]);
                        }

                        achados.Add(Classificar(n, run, rotate, tm.Value[2] / tm.Value[0]));
                        break;
                    default:
                        break;
                }
            }
        }

        return achados;
    }

    private static double Distancia(PdfPoint a, PdfPoint b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    private static double Angulo(Letter l) => Math.Atan2(l.EndBaseLine.Y - l.StartBaseLine.Y, l.EndBaseLine.X - l.StartBaseLine.X) * 180 / Math.PI;

    private static TrechoGirado Classificar(int pagina, List<Letter> letras, int rotate, double cisalhamento)
    {
        var texto = string.Concat(letras.Select(l => l.Value));
        var util = texto.Where(c => !char.IsWhiteSpace(c)).ToList();
        var corpo = letras.Average(l => l.PointSize);
        Classe classe;
        if (util.Count == 0 || !util.Any(char.IsLetterOrDigit))
        {
            classe = Classe.Ornamento;
        }
        else if (util.All(c => char.IsDigit(c) || char.IsPunctuation(c)))
        {
            classe = Classe.Numero;
        }
        else if (util.Count <= 2 && corpo >= 20)
        {
            classe = Classe.Capitular;
        }
        else if (util.Count >= 3 && util.Count(char.IsLetter) >= 3)
        {
            classe = Classe.Texto;
        }
        else
        {
            classe = Classe.Ornamento;
        }

        return new TrechoGirado(pagina, texto, corpo, Angulo(letras[0]), classe, rotate, cisalhamento != 0, true, cisalhamento);
    }

    private string Copia(string livro) => Path.Combine(_amb.PastaDasCopias, livro);

    /// <summary>Varredura completa (so com ALEXANDRIA_VARREDURA_INCLINADOS=1: leva minutos): quantas paginas e trechos, por classe.</summary>
    [FatoDoViewer]
    public Task Varredura_dos_cinco_livros_conta_e_classifica_os_trechos_nao_horizontais()
    {
        if (Environment.GetEnvironmentVariable("ALEXANDRIA_VARREDURA_INCLINADOS") != "1")
        {
            return Task.CompletedTask;
        }

        var sb = new StringBuilder("livro | letras nao horizontais | trechos | paginas | capitular | numero | ornamento | texto | paginas com texto (ate 40)\n");
        foreach (var livro in Livros)
        {
            var trechos = Varrer(Copia(livro));
            var texto = trechos.Where(t => t.Classe == Classe.Texto).ToList();
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{livro} | girados {trechos.Count(t => !t.Obliquo)} (letras {trechos.Where(t => !t.Obliquo).Sum(t => t.Texto.Length)}) | obliquos {trechos.Count(t => t.Obliquo)} (nao resolvidos {trechos.Count(t => !t.Resolvido)}) | paginas {trechos.Select(t => t.Pagina).Distinct().Count()} | capitular {trechos.Count(t => t.Classe == Classe.Capitular)} | numero {trechos.Count(t => t.Classe == Classe.Numero)} | ornamento {trechos.Count(t => t.Classe == Classe.Ornamento)} | texto {texto.Count} | paginas com texto: {texto.Select(t => t.Pagina).Distinct().Count()}"));
            foreach (var t in trechos.GroupBy(t => (t.Classe, Texto: t.Texto.Length > 24 ? t.Texto[..24] : t.Texto)).OrderByDescending(g => g.Count()).Take(12))
            {
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"    {t.Key.Classe} x{t.Count()} '{t.Key.Texto}' corpo~{t.Average(x => x.Corpo):F1} graus~{t.Average(x => x.Graus):F0} cisalhamento~{t.Average(x => x.Cisalhamento):F2}"));
            }
        }

        _saida.WriteLine(sb.ToString());
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_RESULTADOS_VIEWER");
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, "inclinado-livros-varredura.txt"), sb.ToString(), Encoding.UTF8);
        }

        _amb.VerificarOriginaisIntactos();
        return Task.CompletedTask;
    }

    private sealed record Sorteio(string Livro, int Pagina, string Alvo, string Resultado, bool Passou, double ErroXMaxPt, double ErroYMaxPt, double IouX);

    /// <summary>
    /// Nos cinco livros, seleciona com o mouse real (e por Range) trechos do texto OBLIQUO (Tm com cisalhamento: o "texto inclinado" real da amostra) e
    /// confere citacao e retangulos contra o PdfPig com o mesmo criterio do verificador do E4-1. Escolhe ate 3 trechos por livro (inicio, meio e fim).
    /// </summary>
    [FatoDoViewer]
    public async Task Texto_obliquo_dos_cinco_livros_reais_selecao_com_mouse_real_e_com_Range_confere_com_o_PdfPig()
    {
        var resultados = new List<Sorteio>();
        var contagens = new StringBuilder();
        foreach (var livro in Livros)
        {
            var relativo = "livros/" + livro;
            var trechos = Varrer(Copia(livro));
            var candidatos = trechos.Where(t => t.Obliquo && t.Classe == Classe.Texto && t.Rotate == 0).GroupBy(t => t.Pagina).Select(g => g.First()).ToList();
            contagens.AppendLine($"{livro}: {trechos.Count(t => t.Obliquo)} trechos obliquos em {trechos.Where(t => t.Obliquo).Select(t => t.Pagina).Distinct().Count()} paginas; {trechos.Count(t => !t.Obliquo)} trechos girados; candidatos (pagina sem /Rotate com texto) {candidatos.Count}");
            using var documento = PdfDocument.Open(Copia(livro), new ParsingOptions { UseLenientParsing = true });
            var meta = Math.Min(3, candidatos.Count);
            var feitos = 0;
            for (var k = 0; k < meta; k++)
            {
                var inicio = candidatos.Count * k / Math.Max(1, meta);
                for (var j = inicio; j < Math.Min(candidatos.Count, inicio + 8); j++)
                {
                    var t = candidatos[j];
                    var palavras = OraculoDePdf.SemEspacos(t.Texto);
                    if (palavras.Length < 5)
                    {
                        continue;
                    }

                    var alvo = palavras.Length > 28 ? palavras[..28] : palavras;
                    PaginaDoOraculo oraculo;
                    try
                    {
                        oraculo = OraculoDePdf.Ler(documento, t.Pagina);
                    }
                    catch (Exception e) when (e is not OutOfMemoryException)
                    {
                        continue;
                    }

                    if (OraculoDePdf.LinhasDoTrecho(oraculo, alvo) is not { } esperadas)
                    {
                        continue;
                    }

                    var r = await _amb.Executar(() => _amb.Controlador.AbrirAsync(new PedidoDeAbertura(relativo, t.Pagina)));
                    Assert.True(r.Sucesso, "abrir " + relativo);
                    await _sel.InstalarAsync();
                    Assert.True(await _amb.EsperarAsync(async () => (await _amb.JsAsync($"document.querySelector('.page[data-n=\"{t.Pagina}\"]')?.dataset.pronta === '1'")).GetBoolean(), TimeSpan.FromSeconds(20)));
                    if (await _sel.PrepararAsync(t.Pagina, alvo) != 1)
                    {
                        continue;
                    }

                    foreach (var metodo in new[] { "mouse", "range" })
                    {
                        await _sel.LimparAsync();
                        if (metodo == "mouse")
                        {
                            await _sel.SelecionarPorMouseAsync(0);
                        }
                        else
                        {
                            await _sel.SelecionarPorRangeAsync();
                        }

                        var s = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == alvo);
                        if (s is null)
                        {
                            resultados.Add(new Sorteio(livro, t.Pagina, alvo, metodo + ": citacao diferente do alvo", false, double.NaN, double.NaN, 0));
                            continue;
                        }

                        var p0 = s.Paginas.Count == 1 && !s.Incompleta ? s.Paginas[0] : null;
                        if (p0 is null)
                        {
                            resultados.Add(new Sorteio(livro, t.Pagina, alvo, metodo + ": selecao incompleta ou em mais de uma pagina", false, double.NaN, double.NaN, 0));
                            continue;
                        }

                        var m = Comparador.Comparar(oraculo, esperadas, p0.Retangulos);
                        resultados.Add(new Sorteio(livro, t.Pagina, alvo, metodo, m.Passou, m.ErroXMaxPt, m.ErroCentroYMaxPt, m.IouXMin));
                    }

                    feitos++;
                    break;
                }
            }

            contagens.AppendLine($"    {livro}: {feitos} trechos obliquos selecionados (meta {meta})");
            await _amb.Executar(() => _amb.Controlador.FecharAsync());
        }

        var texto = new StringBuilder(contagens.ToString());
        texto.AppendLine("livro | pagina | metodo | passou | erro X max (pt) | erro centro Y max (pt) | IoU X min | alvo");
        foreach (var r in resultados)
        {
            texto.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{r.Livro} | {r.Pagina} | {r.Resultado} | {r.Passou} | {r.ErroXMaxPt:F2} | {r.ErroYMaxPt:F2} | {r.IouX:F3} | {r.Alvo}"));
        }

        _saida.WriteLine(texto.ToString());
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_RESULTADOS_VIEWER");
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, "inclinado-livros-selecao.txt"), texto.ToString(), Encoding.UTF8);
        }

        _amb.VerificarOriginaisIntactos();
        Assert.True(resultados.Count >= 20, $"poucos trechos obliquos reais selecionados ({resultados.Count} medidas)");
        Assert.True(resultados.All(r => r.Passou), "falhas: " + string.Join(" || ", resultados.Where(r => !r.Passou).Select(r => $"{r.Livro} p{r.Pagina} {r.Resultado}")));
    }
}
