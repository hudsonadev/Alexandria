using System.Diagnostics;
using Alexandria.Application.Busca;
using Alexandria.Application.Catalogo;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Amostra;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>Importa os 16 livros reais UMA vez (por copia; livros/ nunca e tocado) e deixa o banco para os testes de busca da classe.</summary>
public sealed class BibliotecaDe16Livros : IDisposable
{
    internal AmbienteDeImportacao Ambiente { get; } = new();

    public Dictionary<string, Livro> PorNome { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool Pronta { get; private set; }

    internal async Task PrepararAsync(string pasta, ManifestoDaAmostra manifesto)
    {
        if (Pronta)
        {
            return;
        }

        var importar = Ambiente.ImportarComTexto();
        foreach (var entrada in manifesto.Arquivos)
        {
            var r = await importar.ExecutarAsync(Path.Combine(pasta, entrada.Nome), aceitarDuplicata: false, null, CancellationToken.None);
            Assert.True(r.Sucesso, entrada.Nome);
            PorNome[entrada.Nome] = r.Valor.Livro;
        }

        Pronta = true;
    }

    public void Dispose() => Ambiente.Dispose();
}

/// <summary>
/// E5-3, aceite com os 16 livros reais: golden (critero 5, &gt;= 97%), toda ocorrencia marca o termo, isolamento com termos em varios livros, tempo da busca
/// e consistencia contagem x palavras do PdfPig (R-11). A amostra e SO por copia; os hashes sao conferidos antes e depois.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class BuscaDaAmostraTests : IClassFixture<BibliotecaDe16Livros>
{
    private const double LimiarDoGolden = 0.97;

    private readonly AmostraFixture _amostra;
    private readonly BibliotecaDe16Livros _biblioteca;
    private readonly ITestOutputHelper _saida;
    private readonly BuscarNoLivro _busca;

    public BuscaDaAmostraTests(AmostraFixture amostra, BibliotecaDe16Livros biblioteca, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _biblioteca = biblioteca;
        _saida = saida;
        _busca = new BuscarNoLivro(new ConstrutorDeConsultaFts(), new ConsultasDoIndice(biblioteca.Ambiente.Fabrica), NullLogger<BuscarNoLivro>.Instance);
    }

    private async Task PrepararAsync()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        await _biblioteca.PrepararAsync(_amostra.Pasta, _amostra.Manifesto);
    }

    [FatoSeAmostra]
    public async Task Golden_as_consultas_dos_16_livros_devolvem_o_conjunto_de_paginas_esperado_em_97_por_cento_ou_mais()
    {
        await PrepararAsync();
        var goldens = GoldenDoLivro.Carregar();
        Assert.Equal(16, goldens.Count);

        int total = 0, iguais = 0;
        var divergentes = new List<string>();
        foreach (var g in goldens)
        {
            var livro = _biblioteca.PorNome[g.Livro];
            foreach (var q in g.Consultas)
            {
                total++;
                var r = await _busca.ExecutarAsync(livro.Id, q.Digitado, IBuscarNoLivro.LimiteMaximo, CancellationToken.None);
                Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
                var achadas = r.Ocorrencias.Select(o => o.Pagina).Distinct().Order().ToList();
                var completa = !q.Origem.StartsWith("poc2-parcial", StringComparison.Ordinal);
                var igual = completa ? achadas.SequenceEqual(q.Paginas) : (r.TotalPaginas == ParcialN(q) && achadas.Take(q.Paginas.Count).SequenceEqual(q.Paginas));
                if (igual)
                {
                    iguais++;
                }
                else
                {
                    divergentes.Add($"{g.Livro} [{q.Categoria}/{q.Variante}] '{q.Digitado}': golden {q.Paginas.Count} pag, codigo {r.TotalPaginas} pag; so no golden [{string.Join(',', q.Paginas.Except(achadas))}]; so no codigo [{string.Join(',', achadas.Except(q.Paginas).Take(12))}]; pdfpig={q.PdfPig}");
                }

                // Toda ocorrencia devolvida marca o termo digitado (frase ou palavra), nunca outra coisa.
                if (completa && r.TotalPaginas > 0 && !r.Truncado)
                {
                    var esperado = GeradorDoGolden.Tokens(q.Digitado.Trim('"')).ToArray();
                    foreach (var o in r.Ocorrencias)
                    {
                        var m = o.Trecho.Marcas[o.Trecho.IndiceDaMarcaPrincipal];
                        Assert.Equal(esperado, GeradorDoGolden.Tokens(o.Trecho.Texto.Substring(m.Inicio, m.Tamanho)).ToArray());
                    }
                }
            }
        }

        var taxa = (double)iguais / total;
        _saida.WriteLine($"GOLDEN: {iguais} de {total} consultas com conjunto igual ({taxa:P2}); limiar {LimiarDoGolden:P0}; 16 livros");
        foreach (var d in divergentes)
        {
            _saida.WriteLine("DIVERGIU: " + d);
        }

        Assert.Equal(384, total);
        Assert.True(taxa >= LimiarDoGolden, $"golden {taxa:P2} abaixo de {LimiarDoGolden:P0}; {divergentes.Count} divergentes");
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    [FatoSeAmostra]
    public async Task Isolamento_real_o_mesmo_termo_existe_em_varios_livros_e_cada_busca_devolve_so_as_paginas_do_seu()
    {
        await PrepararAsync();
        using var c = _biblioteca.Ambiente.AbrirBanco();
        var comOutros = 0;
        foreach (var g in GoldenDoLivro.Carregar())
        {
            var livro = _biblioteca.PorNome[g.Livro];
            foreach (var q in g.Consultas.Where(x => x.Variante == "como-no-texto" && x.Categoria != "frase"))
            {
                var r = await _busca.ExecutarAsync(livro.Id, q.Digitado, IBuscarNoLivro.LimiteMaximo, CancellationToken.None);
                var globais = c.Escalar<int>(
                    "SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH @q", ("@q", $"\"{q.Digitado}\""));
                Assert.InRange(r.TotalPaginas, 0, globais);
                Assert.All(r.Ocorrencias, o => Assert.InRange(o.Pagina, 1, livro.TotalPaginas));
                if (globais > r.TotalPaginas)
                {
                    comOutros++;
                }
            }
        }

        _saida.WriteLine($"ISOLAMENTO: {comOutros} consultas tem o mesmo termo em paginas de OUTROS livros (e nao as devolveram)");
        Assert.True(comOutros >= 5, "a amostra deveria ter termos em mais de um livro");
    }

    [FatoSeAmostra]
    public async Task Tempo_da_busca_no_livro_de_1214_paginas_p50_e_p95()
    {
        await PrepararAsync();
        var livro = _biblioteca.PorNome["os-irmaos-karamazov.pdf"];
        Assert.Equal(1214, livro.TotalPaginas);
        var tipicas = GoldenDoLivro.Carregar().Single(g => g.Livro == "os-irmaos-karamazov.pdf").Consultas
            .Where(q => q.Variante == "como-no-texto").Select(q => q.Digitado).ToList();
        string[] comuns = ["que", "a", "o rei", "alma", "\"de que\""];

        var medidas = new List<(string Rotulo, double P50, double P95, double Max, int Ocorrencias)>();
        foreach (var (rotulo, consultas) in new[] { ("tipica (golden)", tipicas), ("comum (palavra frequente)", comuns.ToList()) })
        {
            await _busca.ExecutarAsync(livro.Id, consultas[0], 500, CancellationToken.None); // aquece
            var tempos = new List<double>();
            var ocorrencias = 0;
            for (var rodada = 0; rodada < 25; rodada++)
            {
                foreach (var consulta in consultas)
                {
                    var t = Stopwatch.StartNew();
                    var r = await _busca.ExecutarAsync(livro.Id, consulta, IBuscarNoLivro.LimitePadrao, CancellationToken.None);
                    tempos.Add(t.Elapsed.TotalMilliseconds);
                    ocorrencias = Math.Max(ocorrencias, r.TotalOcorrencias);
                }
            }

            foreach (var consulta in consultas)
            {
                var t = Stopwatch.StartNew();
                var r = await _busca.ExecutarAsync(livro.Id, consulta, IBuscarNoLivro.LimitePadrao, CancellationToken.None);
                _saida.WriteLine($"  detalhe: {consulta} -> {t.Elapsed.TotalMilliseconds:F1} ms, {r.TotalPaginas} pag, {r.TotalOcorrencias} ocorr.");
            }

            tempos.Sort();
            medidas.Add((rotulo, tempos[tempos.Count / 2], tempos[(int)(tempos.Count * 0.95)], tempos[^1], ocorrencias));
        }

        foreach (var m in medidas)
        {
            _saida.WriteLine($"TEMPO busca em 1.214 paginas, {m.Rotulo}: p50 {m.P50:F1} ms, p95 {m.P95:F1} ms, max {m.Max:F1} ms (maior total {m.Ocorrencias} ocorrencias); meta p95 <= 50 ms, painel <= 200 ms");
        }

        Assert.True(medidas[0].P95 <= 200, $"busca tipica p95 {medidas[0].P95:F1} ms > 200 ms");
        Assert.True(medidas[1].P95 <= 500, $"busca comum p95 {medidas[1].P95:F1} ms > 500 ms");
    }

    [FatoSeAmostra]
    public async Task Consistencia_contagem_do_painel_x_palavras_do_PdfPig_por_pagina_R11()
    {
        await PrepararAsync();
        int paginasTotal = 0, paginasIguais = 0, consultas = 0;
        var diferentes = new List<string>();
        foreach (var g in GoldenDoLivro.Carregar())
        {
            var livro = _biblioteca.PorNome[g.Livro];
            var pdfpig = GeradorDoGolden.IndicePdfPig(Path.Combine(_amostra.Pasta, g.Livro), out _);
            foreach (var q in g.Consultas.Where(x => x.Variante == "como-no-texto" && x.Categoria is "raro-simples" or "raro-acento" or "nome-proprio"))
            {
                var r = await _busca.ExecutarAsync(livro.Id, q.Digitado, IBuscarNoLivro.LimiteMaximo, CancellationToken.None);
                if (r.Truncado)
                {
                    continue;
                }

                consultas++;
                var termo = GeradorDoGolden.Tokens(q.Digitado).Single();
                var nosso = r.Ocorrencias.GroupBy(o => o.Pagina).ToDictionary(x => x.Key, x => x.Count());
                var deles = new Dictionary<int, int>();
                for (var p = 0; p < pdfpig.Count; p++)
                {
                    var n = pdfpig[p].Count(t => t == termo);
                    if (n > 0)
                    {
                        deles[p + 1] = n;
                    }
                }

                foreach (var pagina in nosso.Keys.Union(deles.Keys))
                {
                    paginasTotal++;
                    nosso.TryGetValue(pagina, out var a);
                    deles.TryGetValue(pagina, out var b);
                    if (a == b)
                    {
                        paginasIguais++;
                    }
                    else
                    {
                        diferentes.Add($"{g.Livro} p.{pagina} '{q.Digitado}': painel {a} x PdfPig {b}");
                    }
                }
            }
        }

        var taxa = (double)paginasIguais / paginasTotal;
        _saida.WriteLine($"R-11: {consultas} consultas; contagem por pagina igual em {paginasIguais} de {paginasTotal} paginas ({taxa:P2}); {diferentes.Count} divergencias (hifenizacao em quebra de linha: o PDFium junta a palavra, o PdfPig nao)");
        foreach (var d in diferentes.Take(40))
        {
            _saida.WriteLine("R-11 DIVERGE: " + d);
        }

        Assert.True(taxa >= 0.95, $"consistencia {taxa:P2}");
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    private static int ParcialN(ConsultaGolden q)
    {
        var i = q.Origem.IndexOf("n=", StringComparison.Ordinal);
        return int.Parse(q.Origem[(i + 2)..^1], System.Globalization.CultureInfo.InvariantCulture);
    }
}
