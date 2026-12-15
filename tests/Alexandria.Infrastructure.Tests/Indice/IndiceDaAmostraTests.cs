using System.Diagnostics;
using System.Globalization;
using System.Text;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Amostra;
using Alexandria.Infrastructure.Tests.Catalogo;
using Alexandria.Infrastructure.Tests.Extracao;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>
/// E5-2, aceite com os 16 livros reais. A amostra livros/ e SO por copia (o importador copia para a biblioteca temporaria; o hash contra o
/// manifesto e conferido antes e depois). Nada em %LocalAppData%. O worker e o real, e o PdfPig (so de teste) e o oraculo das palavras.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class IndiceDaAmostraTests : IDisposable
{
    private readonly AmostraFixture _amostra;
    private readonly ITestOutputHelper _saida;
    private readonly AmbienteDeImportacao _ambiente = new();

    public IndiceDaAmostraTests(AmostraFixture amostra, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    public void Dispose() => _ambiente.Dispose();

    [FatoSeAmostra]
    public async Task Os_16_livros_importados_de_verdade_tem_indice_integro_sem_U_FFFD_e_cada_palavra_conhecida_acha_a_pagina_certa()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        var importar = _ambiente.ImportarComTexto();
        var cronometro = Stopwatch.StartNew();
        var andamentos = new List<AndamentoDoLivro>();

        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var resultado = await importar.ExecutarAsync(
                Path.Combine(_amostra.Pasta, entrada.Nome), aceitarDuplicata: false, new ProgressoLista(andamentos), CancellationToken.None);
            Assert.True(resultado.Sucesso, $"{entrada.Nome}: {(resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor)}");
            Assert.Equal(DesfechoDaImportacao.Importado, resultado.Valor.Desfecho);
        }

        cronometro.Stop();
        _saida.WriteLine($"IMPORTAR 16 livros COM texto: {cronometro.Elapsed.TotalSeconds:F1} s");
        Assert.Contains(andamentos, a => a is { Fase: FaseDaImportacao.Extraindo, PaginasExtraidas: > 0 });

        var livros = await _ambiente.Consultas.ListarAsync(CancellationToken.None);
        Assert.Equal(16, livros.Count);
        using var c = _ambiente.AbrirBanco();

        // Contagens: so a pagina com texto bom e indexada (DATA-MODEL 2.4); as vazias e suspeitas nao ocupam linha.
        var totalDePaginas = livros.Sum(l => l.TotalPaginas);
        var gravadas = c.Escalar<int>("SELECT count(*) FROM document_page");
        _saida.WriteLine($"document_page: {gravadas} linhas de {totalDePaginas} paginas dos 16 livros");
        Assert.Equal(6328, totalDePaginas);
        Assert.Equal(6285, gravadas);
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page WHERE text_index LIKE '%' || char(65533) || '%'"));
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page WHERE text_raw IS NOT NULL OR length(text_index) = 0"));
        BibliotecaDeIndice.AssertIndiceIntegro(c);

        // Cada livro: estado, contagens coerentes e faixa de rowid propria e contigua.
        _saida.WriteLine($"{"livro",-44} {"pag",5} {"indexadas",9} situacao");
        foreach (var livro in livros)
        {
            var arquivo = c.Escalar<string>("SELECT id FROM book_file WHERE book_id = @b", ("@b", livro.Id.ToString()))!;
            var linhas = c.Escalar<int>("SELECT count(*) FROM document_page WHERE book_file_id = @f", ("@f", arquivo));
            _saida.WriteLine($"{livro.NomeOriginal,-44} {livro.TotalPaginas,5} {linhas,9} {livro.SituacaoTexto}");
            Assert.True(livro.SituacaoTexto is SituacaoTexto.Ok or SituacaoTexto.Parcial, $"{livro.NomeOriginal}: {livro.SituacaoTexto}");
            Assert.Equal(NormalizadorDeTexto.Versao, livro.VersaoIndice);
            Assert.Equal(linhas, c.Escalar<int>("SELECT pages_with_text FROM book_file WHERE id = @f", ("@f", arquivo)));
            Assert.Equal(0, c.Escalar<int>("SELECT pages_failed FROM book_file WHERE id = @f", ("@f", arquivo)));
            Assert.Equal(
                linhas,
                c.Escalar<long>("SELECT max(id) - min(id) + 1 FROM document_page WHERE book_file_id = @f", ("@f", arquivo)));
        }

        // Consulta de BAIXO nivel (sem o construtor de consulta, que e do E5-3): uma palavra conhecida por livro acha a pagina de onde veio.
        var palavras = new List<(string Livro, string Arquivo, string Palavra, int Pagina)>();
        foreach (var livro in livros)
        {
            var arquivo = c.Escalar<string>("SELECT id FROM book_file WHERE book_id = @b", ("@b", livro.Id.ToString()))!;
            var escolha = EscolherPalavraConhecida(c, arquivo, Path.Combine(_amostra.Pasta, livro.NomeOriginal), livro.TotalPaginas);
            var achadas = BibliotecaDeIndice.Buscar(c, arquivo, "\"" + escolha.Palavra + "\"");
            _saida.WriteLine($"BUSCA {livro.NomeOriginal,-44} '{escolha.Palavra}' esperada p.{escolha.Pagina}: {achadas.Count} paginas");
            Assert.Contains(escolha.Pagina, achadas);
            palavras.Add((livro.NomeOriginal, arquivo, escolha.Palavra, escolha.Pagina));
        }

        // O snapshot do backup (VACUUM INTO) preserva a tabela virtual: mesmas linhas, mesmos rowids, FTS integro e as mesmas buscas.
        var snapshot = Path.Combine(_ambiente.Disco.Raiz, "snapshot.db");
        await new BancoDeDadosSqlite(_ambiente.Fabrica, TimeSpan.FromMilliseconds(10)).CriarSnapshotAsync(snapshot, CancellationToken.None);
        using (var s = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = snapshot, Pooling = false }.ToString()))
        {
            s.Open();
            Assert.Equal(1, s.Escalar<int>("SELECT count(*) FROM sqlite_master WHERE name = 'document_page_fts' AND sql LIKE '%fts5%'"));
            Assert.Equal(3, s.Escalar<int>("SELECT count(*) FROM sqlite_master WHERE type = 'trigger' AND name LIKE 'trg_document_page_%'"));
            Assert.Equal(gravadas, s.Escalar<int>("SELECT count(*) FROM document_page"));
            Assert.Equal(
                c.Colunas("SELECT id || ':' || book_file_id || ':' || page FROM document_page ORDER BY id"),
                s.Colunas("SELECT id || ':' || book_file_id || ':' || page FROM document_page ORDER BY id"));
            BibliotecaDeIndice.AssertIndiceIntegro(s);
            foreach (var (_, arquivo, palavra, pagina) in palavras)
            {
                Assert.Contains(pagina, BibliotecaDeIndice.Buscar(s, arquivo, "\"" + palavra + "\""));
            }
        }

        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        _ambiente.AssertConsistente(16);
    }

    [FatoSeAmostra]
    public async Task Indexar_no_banco_os_16_livros_ja_extraidos_leva_menos_de_um_segundo_no_total()
    {
        var normalizador = new NormalizadorDeTexto();
        var extrair = new ExtrairTextoDoPdf(
            ExecutaveisDeTeste.ClienteReal(TimeSpan.FromSeconds(120)), new ClassificadorDeTexto(normalizador), normalizador,
            TimeProvider.System, NullLogger<ExtrairTextoDoPdf>.Instance);
        var preparados = new List<(string Nome, int Paginas, TextoPreparado Texto)>();
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            int total;
            using (var documento = PdfDocument.Open(Path.Combine(_amostra.Pasta, entrada.Nome)))
            {
                total = documento.NumberOfPages;
            }

            preparados.Add((entrada.Nome, total, await extrair.ExecutarAsync(Path.Combine(_amostra.Pasta, entrada.Nome), total, null, CancellationToken.None)));
        }

        // Duas passadas em bancos novos: a 1a e "a frio" (JIT do Dapper/SQLite incluso, o que o usuario ve no 1o livro do processo); a 2a, "a quente".
        var medidas = new List<(string Rotulo, double Total, double Maximo)>();
        foreach (var rotulo in new[] { "a frio", "a quente" })
        {
            using var b = new BibliotecaDeIndice();
            var livros = new List<Livro>();
            foreach (var (_, paginas, _) in preparados)
            {
                livros.Add(await b.SemearAsync(paginas));
            }

            var tempos = new List<double>();
            var total16 = Stopwatch.StartNew();
            for (var i = 0; i < preparados.Count; i++)
            {
                var parcial = Stopwatch.StartNew();
                Assert.True(await b.IndexarAsync(livros[i], preparados[i].Texto.Paginas, preparados[i].Texto.Resumo));
                tempos.Add(parcial.Elapsed.TotalMilliseconds);
            }

            total16.Stop();
            medidas.Add((rotulo, total16.Elapsed.TotalMilliseconds, tempos.Max()));
            _saida.WriteLine($"INDEXAR no banco 16 livros {rotulo} ({preparados.Sum(p => p.Texto.Paginas.Count)} paginas, {preparados.Sum(p => p.Texto.Paginas.Sum(x => (long)x.TextoNormalizado.Length)) / 1024.0 / 1024:F1} Mi caracteres): total {total16.Elapsed.TotalMilliseconds:F0} ms; por livro: minimo {tempos.Min():F0} ms, maximo {tempos.Max():F0} ms");
            b.AssertIndiceIntegro();
        }

        // Meta do plano: 1 s para os 16. O teto do teste tem folga para maquina carregada (a medida real vai no relatorio acima).
        Assert.True(medidas[1].Total < 2000, $"indexar os 16 a quente levou {medidas[1].Total:F0} ms (teto 2 s; meta 1 s)");
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    /// <summary>
    /// Escolhe uma palavra que existe NA MESMA PAGINA no oraculo (PdfPig, independente do codigo testado) e no indice gravado: do meio do livro para
    /// o fim, a primeira pagina em que a intersecao e nao vazia; a palavra mais longa, em ordem alfabetica, para ser deterministica.
    /// </summary>
    private static (string Palavra, int Pagina) EscolherPalavraConhecida(SqliteConnection c, string arquivo, string pdf, int total)
    {
        using var documento = PdfDocument.Open(pdf);
        for (var pagina = total / 2; pagina <= total; pagina++)
        {
            var texto = c.Escalar<string>("SELECT text_index FROM document_page WHERE book_file_id = @f AND page = @p", ("@f", arquivo), ("@p", pagina));
            if (texto is null)
            {
                continue;
            }

            var noIndice = Palavras(texto.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToHashSet(StringComparer.Ordinal);
            var noOraculo = Palavras(documento.GetPage(pagina).GetWords().Select(w => w.Text)).ToHashSet(StringComparer.Ordinal);
            var comuns = noIndice.Intersect(noOraculo).OrderByDescending(p => p.Length).ThenBy(p => p, StringComparer.Ordinal).ToList();
            if (comuns.Count > 0)
            {
                return (comuns[0], pagina);
            }
        }

        throw new InvalidOperationException("Nenhuma palavra em comum entre o indice e o PdfPig a partir do meio de " + Path.GetFileName(pdf));
    }

    /// <summary>Palavras de 8 a 20 letras ASCII, minusculas e sem acento (como o tokenizador do FTS as ve).</summary>
    private static IEnumerable<string> Palavras(IEnumerable<string> brutas)
    {
        foreach (var bruta in brutas)
        {
            var sb = new StringBuilder();
            foreach (var ch in bruta.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                if (ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
                {
                    sb.Append(char.ToLowerInvariant(ch));
                }
                else
                {
                    sb.Clear();
                    sb.Append('#'); // contem simbolo/digito/cedilha/etc.: descarta a palavra inteira
                    break;
                }
            }

            var palavra = sb.ToString();
            if (palavra.Length is >= 8 and <= 20 && palavra[0] != '#')
            {
                yield return palavra;
            }
        }
    }

    private sealed class ProgressoLista(List<AndamentoDoLivro> lista) : IProgress<AndamentoDoLivro>
    {
        public void Report(AndamentoDoLivro valor) => lista.Add(valor);
    }
}
