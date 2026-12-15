using Alexandria.Application.Persistencia;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>INSERT de varias linhas por lote de 250 (E5-3): paginas-limite dos lotes dao as mesmas linhas, na ordem, com o FTS integro.</summary>
public sealed class LoteDoIndiceTests : IDisposable
{
    private readonly BibliotecaDeIndice _b = new();

    public void Dispose() => _b.Dispose();

    [Theory]
    [InlineData(1)]
    [InlineData(249)]
    [InlineData(250)]
    [InlineData(251)]
    [InlineData(499)]
    [InlineData(500)]
    [InlineData(501)]
    [InlineData(1205)]
    public async Task Paginas_limite_dos_lotes_gravam_as_mesmas_linhas_em_ordem_com_o_FTS_integro(int total)
    {
        var livro = await _b.SemearAsync(total);
        var paginas = Enumerable.Range(1, total).Select(n => new PaginaIndexada(n, $"página n{n} çao unica{n} comum")).ToList();

        Assert.True(await _b.IndexarAsync(livro, paginas));

        using var c = _b.Abrir();
        var arquivo = _b.ArquivoDe(livro);
        Assert.Equal(total, c.Escalar<int>("SELECT count(*) FROM document_page WHERE book_file_id = @f", ("@f", arquivo)));
        Assert.Equal(paginas.Select(p => p.TextoNormalizado), _b.TextosDo(livro));
        Assert.Equal(Enumerable.Range(1, total), _b.PaginasDo(livro));
        Assert.Equal(total, c.Escalar<long>("SELECT max(id) - min(id) + 1 FROM document_page WHERE book_file_id = @f", ("@f", arquivo)));
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM (SELECT page, id, lag(id) OVER (ORDER BY page) a FROM document_page) WHERE a IS NOT NULL AND id <> a + 1"));
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page WHERE text_raw IS NOT NULL OR status <> 'ok' OR char_count <> length(text_index)"));
        Assert.Equal(total, c.Escalar<int>("SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'comum'"));
        Assert.Equal([total.ToString()], c.Colunas("SELECT page FROM document_page_fts f JOIN document_page dp ON dp.id = f.rowid WHERE document_page_fts MATCH @q", ("@q", $"\"unica{total}\"")));
        _b.AssertIndiceIntegro();

        // Reindexar com outro tamanho troca tudo (DELETE antes do INSERT) e continua integro.
        Assert.True(await _b.IndexarAsync(livro, [.. paginas.Take(Math.Max(1, total / 2))]));
        Assert.Equal(Math.Max(1, total / 2), _b.PaginasDo(livro).Count);
        _b.AssertIndiceIntegro();
    }
}
