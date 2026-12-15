using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E4-4 com os 16 LIVROS REAIS (copias temporarias; livros/ nunca e a origem; os hashes sao conferidos antes e depois). Em paginas de texto,
/// com o MOUSE REAL (Input.dispatchMouseEvent): 1 pagina, 2 adjacentes, 3 paginas e 8 de distancia (a roda rola com o botao apertado; e
/// tambem por Shift+clique). Opcao A (ARCHITECTURE 3.6): 1 e 2 sao completas e Ctrl+H grava 1 e 2 destaques no SQLite REAL; 3 e 8 sao
/// incompletas, a barra mostra o aviso e nenhum botao, e Ctrl+H e Ctrl+J nao gravam nada. O ViewModel real fala com o viewer real.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class SelecaoLongaNosLivrosReaisTests : IClassFixture<AmbienteDoViewer>
{
    private const string TextoDoAviso = "Selecione até 2 páginas por vez";

    private readonly AmbienteDoViewer _amb;
    private readonly ITestOutputHelper _saida;

    public SelecaoLongaNosLivrosReaisTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _saida = saida;
    }

    private sealed record Linha(string Livro, int Paginas, int N, string Caso, int PaginasComRetangulos, bool Incompleta, string Barra, bool PontasOk, string Banco, double Ms, int PassosDeRoda, bool Passou, string Detalhe, string Pags = "-");

    private static bool TemTexto(PdfDocument doc, int pagina)
    {
        try
        {
            return doc.GetPage(pagina).Letters.Count >= 400 && !doc.GetPage(pagina).Letters.Any(l => l.TextOrientation != UglyToad.PdfPig.Content.TextOrientation.Horizontal);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return false;
        }
    }

    private static int? EscolherPagina(string caminho, int total, int deslocamento = 0)
    {
        using var doc = PdfDocument.Open(caminho, new ParsingOptions { UseLenientParsing = true });
        var inicio = Math.Max(3, total / 3) + deslocamento;
        for (var n = inicio; n + 7 <= total && n <= inicio + 120; n++)
        {
            if (TemTexto(doc, n) && TemTexto(doc, n + 1) && TemTexto(doc, n + 2) && TemTexto(doc, n + 7))
            {
                return n;
            }
        }

        return null;
    }

    private static string Compacto(string s) => OraculoDePdf.SemEspacos(s);

    private static bool Contem(string citacao, string trecho)
    {
        var t = Compacto(trecho);
        t = t.Length > 12 ? t[..12] : t;
        return Compacto(citacao).Contains(t, StringComparison.Ordinal);
    }

    private async Task<JsonElement> BarraAsync() => await _amb.JsAsync("window.__alexDiag.barra()");

    [FatoDoViewer]
    public async Task Dezesseis_livros_x_1_2_3_e_8_paginas_com_mouse_real_so_1_e_2_gravam_e_3_e_8_avisam_sem_gravar()
    {
        _amb.VerificarOriginaisIntactos();
        var linhas = new List<Linha>();
        var semPagina = new List<string>();
        var cronometro = Stopwatch.StartNew();
        await using var leitor = new LeitorComBancoReal(_amb);
        var arrasto = new ArrastoDeSelecao(_amb);
        var filtro = Environment.GetEnvironmentVariable("ALEXANDRIA_LIVROS_FILTRO")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var casos = Environment.GetEnvironmentVariable("ALEXANDRIA_CASOS_FILTRO")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? ["1p", "2p", "3p", "8p", "8p-shift"];
        foreach (var relativo in _amb.Livros.Where(l => filtro is null || filtro.Any(f => l.Contains(f, StringComparison.OrdinalIgnoreCase))))
        {
            var nome = Path.GetFileName(relativo);
            var total = _amb.PaginasEsperadas[relativo];
            var escolhida = EscolherPagina(Path.Combine(_amb.PastaDasCopias, nome), total);
            if (escolhida is not { } n)
            {
                semPagina.Add(nome);
                continue;
            }

            await leitor.AbrirAsync(relativo, total);
            await _amb.Executar(() => leitor.Vm.DefinirZoomAsync(ZoomDoViewer.ComFator(0.5)));
            await arrasto.InstalarAsync();
            var destaquesAntes = leitor.Destaques;
            var notasAntes = leitor.Notas;
            foreach (var caso in casos)
            {
                Linha linha;
                try
                {
                    linha = await ExecutarCasoAsync(leitor, arrasto, nome, total, n, caso);
                    if (!linha.Passou && (linha.Pags.Contains("gesto NAO") || linha.Detalhe.StartsWith("sem ponto", StringComparison.Ordinal))
                        && EscolherPagina(Path.Combine(_amb.PastaDasCopias, nome), total, 12) is { } outra)
                    {
                        // O mouse sintetico nao conseguiu o gesto nessas paginas (layout daquela pagina, nao o produto): repete UMA vez em outro trecho do livro.
                        await _amb.JsAsync("getSelection().removeAllRanges(); true");
                        var segunda = await ExecutarCasoAsync(leitor, arrasto, nome, total, outra, caso);
                        linha = segunda with { Pags = segunda.Pags + $" [outro trecho: p.{n} nao deu o gesto]" };
                    }
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    linha = new Linha(nome, total, n, caso, -1, false, "?", false, "?", double.NaN, 0, false, "excecao: " + e.GetType().Name + ": " + e.Message[..Math.Min(200, e.Message.Length)]);
                }

                linhas.Add(linha);
                await _amb.JsAsync("getSelection().removeAllRanges(); true");
                await Task.Delay(250);
            }

            var gravados = leitor.Destaques - destaquesAntes;
            var esperadosNoLivro = (casos.Contains("1p") ? 1 : 0) + (casos.Contains("2p") ? 2 : 0);
            if (gravados != esperadosNoLivro || leitor.Notas != notasAntes)
            {
                linhas.Add(new Linha(nome, total, n, "total-do-livro", -1, false, "-", false, $"destaques={gravados} notas={leitor.Notas - notasAntes}", double.NaN, 0, false, $"esperado {esperadosNoLivro} destaques (1 + 2) e 0 notas"));
            }

            await leitor.FecharAsync();
        }

        _amb.VerificarOriginaisIntactos();
        var texto = Relatorio(linhas, semPagina, cronometro.Elapsed);
        _saida.WriteLine(texto);
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_RESULTADOS_VIEWER");
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, "selecao-longa-16-livros.txt"), texto, Encoding.UTF8);
        }

        Assert.Empty(semPagina);
        foreach (var caso in casos)
        {
            var doCaso = linhas.Where(l => l.Caso == caso).ToList();
            Assert.True(doCaso.Count == (filtro?.Length ?? 16) && doCaso.All(l => l.Passou), $"{caso}: {doCaso.Count(l => l.Passou)}/{doCaso.Count}. " + string.Join(" || ", doCaso.Where(l => !l.Passou).Select(l => $"{l.Livro}: {l.Detalhe}")));
        }

        Assert.DoesNotContain(linhas, l => l.Caso == "total-do-livro");
    }

    private async Task<Linha> ExecutarCasoAsync(LeitorComBancoReal leitor, ArrastoDeSelecao arrasto, string nome, int total, int n, string caso)
    {
        var distancia = caso switch { "1p" => 0, "2p" => 1, "3p" => 2, _ => 7 };
        // A 1a pagina e a N+2 (e nao a N): o "1p" destaca a pagina inteira e o "2p" usa a ultima linha da N; na mesma pagina o app ignoraria
        // a repeticao (>= 95% da area ja destacada) e o teste confundiria isso com perda.
        var primeira = caso == "1p" ? n + 2 : n;
        var ate = primeira + distancia;
        var destaquesAntes = leitor.Destaques;
        var notasAntes = leitor.Notas;
        ResultadoDoArrasto r;
        var tentativas = 0;
        var obs = string.Empty;
        try
        {
            while (true)
            {
                tentativas++;
                var linhaDeInicio = tentativas == 1 ? "baixo" : "baixo" + tentativas;
                if (distancia == 0)
                {
                    await arrasto.MostrarTopoAsync(primeira);
                }
                else
                {
                    await arrasto.MostrarBaseAsync(primeira, 150);
                }

                await arrasto.EsperarProntaAsync(primeira);
                if (distancia == 1)
                {
                    await arrasto.EsperarProntaAsync(ate);
                }

                destaquesAntes = leitor.Destaques;
                notasAntes = leitor.Notas;
                r = caso == "8p-shift" ? await arrasto.ShiftCliqueAsync(primeira, ate) : await arrasto.ArrastarAsync(primeira, ate, linhaDeInicio);
                await Task.Delay(300);
                // Conferencia do GESTO (nao do produto): o mouse sintetico as vezes nao inicia o arraste na ultima linha de uma pagina
                // (observado em livros reais, ver o relatorio); se o Range do DOM nao vai da 1a ate a ultima pagina pretendida, repete
                // uma vez a partir da penultima linha, e isso fica registrado.
                var tocadas = await arrasto.PaginasTocadasAsync();
                var gestoOk = tocadas.Count > 0 && tocadas[0] == primeira && tocadas[^1] == (distancia == 0 ? primeira : ate);
                if (gestoOk || tentativas >= 3)
                {
                    obs = tentativas > 1 ? (gestoOk ? "gesto repetido " + (tentativas - 1) + "x a partir de uma linha acima" : "gesto NAO atingiu as paginas pretendidas; o Range do DOM toca " + string.Join("+", tocadas)) : string.Empty;
                    break;
                }

                await _amb.JsAsync("getSelection().removeAllRanges(); true");
                await Task.Delay(500);
            }
        }
        catch (Xunit.Sdk.NotNullException)
        {
            return new Linha(nome, total, n, caso, 0, false, "-", false, "-", double.NaN, 0, false, "sem ponto de texto para apertar/soltar o mouse (camada sem span utilizavel na pagina de partida ou de destino)");
        }

        var assentado = await arrasto.AssentarAsync();
        var problemas = new List<string>();
        if (assentado is not { } a)
        {
            var dom = await _amb.JsAsync("(() => { const s = getSelection(); return { ranges: s.rangeCount, colapsada: s.isCollapsed, texto: s.toString().length }; })()");
            return new Linha(nome, total, n, caso, 0, false, "-", false, "-", double.NaN, r.PassosDeRoda, false, $"nenhum evento de selecao chegou ao host; DOM: {dom}; inicio=({r.Inicio.X:F0},{r.Inicio.Y:F0}) '{Corte(r.Inicio.Texto)}' fim=({r.Fim.X:F0},{r.Fim.Y:F0}) '{Corte(r.Fim.Texto)}'");
        }

        var s = a.Selecao;
        var ms = Math.Max(0, (a.TicksDoPrimeiroIgual - r.TicksDoSoltar) * 1000.0 / Stopwatch.Frequency);
        var barra = await BarraAsync();
        var modo = barra.GetProperty("modo").GetString() ?? "?";
        var botoes = barra.GetProperty("visivel").GetBoolean();
        var aviso = barra.GetProperty("aviso").GetString() ?? string.Empty;
        var avisoVisivel = barra.GetProperty("avisoVisivel").GetBoolean();
        var pontasOk = true;
        var paginasComRetangulos = s.Paginas.Count(p => p.Retangulos.Count > 0);

        if (distancia <= 1)
        {
            // Completa: 1 ou 2 paginas adjacentes, retangulos em cada uma, barra com os botoes, sem aviso.
            if (!s.TemSelecao || s.Incompleta || !s.PodeGravar)
            {
                problemas.Add($"deveria ser completa (tem={s.TemSelecao} incompleta={s.Incompleta})");
            }

            var esperadas = Enumerable.Range(primeira, distancia + 1).ToArray();
            if (!s.Paginas.Select(p => p.Pagina).SequenceEqual(esperadas))
            {
                problemas.Add($"paginas {string.Join(",", s.Paginas.Select(p => p.Pagina))} em vez de {string.Join(",", esperadas)}");
            }

            if (s.Paginas.Any(p => p.Retangulos.Count == 0))
            {
                problemas.Add("pagina sem retangulos");
            }

            if (s.Paginas.Count > 0)
            {
                pontasOk = Contem(s.Paginas[0].Citacao, r.Inicio.Texto) && Contem(s.Paginas[^1].Citacao, r.Fim.Texto);
                if (!pontasOk)
                {
                    problemas.Add($"citacao das pontas: inicio '{r.Inicio.Texto.Trim()}' / fim '{r.Fim.Texto.Trim()}' nao estao em '{string.Concat(s.Paginas.Select(p => Corte(p.Citacao)))}'");
                }
            }

            if (modo != "barra" || !botoes || aviso.Length > 0 || avisoVisivel)
            {
                problemas.Add($"barra: modo={modo} botoes={botoes} aviso='{aviso}'");
            }

            // Ctrl+H real: grava uma linha por pagina, com os mesmos retangulos, e a selecao some.
            await _amb.TeclaAsync("h", "KeyH", 72, 2);
            var gravou = await _amb.EsperarAsync(() => Task.FromResult(leitor.Destaques - destaquesAntes == esperadas.Length), TimeSpan.FromSeconds(6));
            var depois = leitor.Destaques - destaquesAntes;
            if (!gravou)
            {
                problemas.Add($"Ctrl+H gravou {depois} destaque(s), esperado {esperadas.Length}");
            }
            else
            {
                var gravadas = leitor.Vm.Destaques.TakeLast(esperadas.Length).OrderBy(d => d.Pagina.Valor).ToList();
                for (var i = 0; i < esperadas.Length; i++)
                {
                    if (gravadas[i].Pagina.Valor != esperadas[i] || gravadas[i].Retangulos.Count != s.Paginas[i].Retangulos.Count)
                    {
                        problemas.Add($"destaque gravado p.{gravadas[i].Pagina.Valor} com {gravadas[i].Retangulos.Count} ret. difere da selecao (p.{s.Paginas[i].Pagina}, {s.Paginas[i].Retangulos.Count} ret.)");
                    }
                }
            }

            return Fechar(nome, total, n, caso, paginasComRetangulos, s.Incompleta, modo + (botoes ? "+botoes" : string.Empty), pontasOk, $"+{depois} destaques", ms, r.PassosDeRoda, problemas, string.Join("+", s.Paginas.Select(p => p.Pagina)) + (obs.Length > 0 ? " [" + obs + "]" : string.Empty));
        }

        // 3 ou 8 paginas: incompleta, aviso e nenhum botao, e nada vai ao banco.
        if (!s.TemSelecao || !s.Incompleta || s.PodeGravar)
        {
            problemas.Add($"deveria ser incompleta (tem={s.TemSelecao} incompleta={s.Incompleta})");
        }

        if (s.Paginas.Count > 2 || s.Paginas.Any(p => p.Pagina < primeira || p.Pagina > ate))
        {
            problemas.Add("pontas fora do intervalo selecionado: " + string.Join(",", s.Paginas.Select(p => p.Pagina)));
        }

        if (modo != "aviso" || botoes || !avisoVisivel || aviso != TextoDoAviso)
        {
            problemas.Add($"barra: modo={modo} botoes={botoes} aviso='{aviso}' visivel={avisoVisivel}");
        }

        await _amb.TeclaAsync("h", "KeyH", 72, 2);
        await _amb.TeclaAsync("j", "KeyJ", 74, 2);
        await Task.Delay(500);
        var d = leitor.Destaques - destaquesAntes;
        var nt = leitor.Notas - notasAntes;
        if (d != 0 || nt != 0)
        {
            problemas.Add($"GRAVOU a partir de selecao incompleta: {d} destaque(s) e {nt} nota(s)");
        }

        return Fechar(nome, total, n, caso, paginasComRetangulos, s.Incompleta, modo + (botoes ? "+botoes" : "-sem-botao"), pontasOk, $"+{d} destaques +{nt} notas", ms, r.PassosDeRoda, problemas, string.Join("+", s.Paginas.Select(p => p.Pagina)) + (obs.Length > 0 ? " [" + obs + "]" : string.Empty));
    }

    private static string Corte(string s) => s.Length <= 60 ? s : s[..60] + "...";

    private static Linha Fechar(string nome, int total, int n, string caso, int paginasComRetangulos, bool incompleta, string barra, bool pontasOk, string banco, double ms, int passos, List<string> problemas, string pags) =>
        new(nome, total, n, caso, paginasComRetangulos, incompleta, barra, pontasOk, banco, ms, passos, problemas.Count == 0, string.Join("; ", problemas), pags);

    private static string Relatorio(List<Linha> linhas, List<string> semPagina, TimeSpan duracao)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Selecao longa (E4-4, opcao A): 16 livros reais (copias) x 1, 2, 3 e 8 paginas, mouse real, ViewModel real, SQLite real");
        sb.AppendLine("zoom 50% (para ver 2 a 3 paginas); 8 paginas: roda com o botao apertado ('8p') e Shift+clique ('8p-shift')");
        foreach (var caso in linhas.Select(l => l.Caso).Where(c => c != "total-do-livro").Distinct())
        {
            var c = linhas.Where(l => l.Caso == caso).ToList();
            var tempos = c.Where(l => !double.IsNaN(l.Ms)).Select(l => l.Ms).OrderBy(x => x).ToList();
            sb.AppendLine(CultureInfo.InvariantCulture, $"{caso}: {c.Count(l => l.Passou)}/{c.Count}; soltar->estado final no host: mediana {Mediana(tempos):F0} ms, max {(tempos.Count == 0 ? 0 : tempos[^1]):F0} ms");
        }

        if (semPagina.Count > 0)
        {
            sb.AppendLine("sem pagina de texto utilizavel: " + string.Join(", ", semPagina));
        }

        sb.AppendLine("livro | paginas | N | caso | paginas descritas | pag. c/ retangulos | incompleta | barra | pontas | banco | ms | roda | resultado");
        foreach (var l in linhas)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"{l.Livro} | {l.Paginas} | {l.N} | {l.Caso} | {l.Pags} | {l.PaginasComRetangulos} | {l.Incompleta} | {l.Barra} | {l.PontasOk} | {l.Banco} | {l.Ms:F0} | {l.PassosDeRoda} | {(l.Passou ? "ok" : l.Detalhe)}");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"duracao {duracao.TotalSeconds:F0} s");
        return sb.ToString();
    }

    private static double Mediana(List<double> v) => v.Count == 0 ? 0 : v.Count % 2 == 1 ? v[v.Count / 2] : (v[(v.Count / 2) - 1] + v[v.Count / 2]) / 2;
}
