using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>Banco real (esquema real, arquivo temporario) com livros semeados e as consultas que os testes do indice usam. Sem PDF: aqui so o banco.</summary>
internal sealed class BibliotecaDeIndice : IDisposable
{
    public static readonly DateTimeOffset Agora = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private int _sequencia;

    public BibliotecaDeIndice()
    {
        Banco = BancoTemporario.Migrado();
        Escrita = new FabricaDeUnidadeDeTrabalho(Banco.Fabrica);
        Consultas = new ConsultasDeLivros(Banco.Fabrica);
    }

    public BancoTemporario Banco { get; }

    public FabricaDeUnidadeDeTrabalho Escrita { get; }

    public ConsultasDeLivros Consultas { get; }

    public void Dispose() => Banco.Dispose();

    public Livro NovoLivro(int totalDePaginas = 1000)
    {
        _sequencia++;
        var instante = Agora.AddSeconds(_sequencia);
        var id = LivroId.Novo(instante);
        return new Livro(
            id, $"Livro {_sequencia}", null, null, null, null, FonteDosMetadados.NomeDoArquivo, $"livros/{id}/livro.pdf", "livro.pdf", 1000,
            new HashSha256(_sequencia.ToString("x").PadLeft(64, '0')), totalDePaginas, SituacaoTexto.NaoIndexado, 0, instante, null);
    }

    public async Task<Livro> SemearAsync(int totalDePaginas = 1000)
    {
        var livro = NovoLivro(totalDePaginas);
        await using var trabalho = await Escrita.CriarAsync(CancellationToken.None);
        await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
        await trabalho.ConfirmarAsync(CancellationToken.None);
        return livro;
    }

    public static IReadOnlyList<PaginaIndexada> Paginas(int quantas, string prefixo = "texto", int primeira = 1) =>
        [.. Enumerable.Range(primeira, quantas).Select(n => new PaginaIndexada(n, $"{prefixo} da pagina {n} com palavras suficientes para indexar"))];

    public static ResumoDoIndice Lido(int comTexto, int falhas = 0, SituacaoTexto situacao = SituacaoTexto.Ok) =>
        ResumoDoIndice.Lido(situacao, comTexto, falhas, "pdfium", "157.0.8100", 1, Agora.AddMinutes(5));

    /// <summary>Troca o indice do livro numa unidade propria, confirmada.</summary>
    public async Task<bool> IndexarAsync(Livro livro, IReadOnlyList<PaginaIndexada> paginas, ResumoDoIndice? resumo = null)
    {
        await using var trabalho = await Escrita.CriarAsync(CancellationToken.None);
        var achou = await trabalho.Indice.SubstituirLivroAsync(livro.Id, paginas, resumo ?? Lido(paginas.Count), CancellationToken.None);
        await trabalho.ConfirmarAsync(CancellationToken.None);
        return achou;
    }

    public SqliteConnection Abrir() => Banco.Abrir();

    public string ArquivoDe(Livro livro)
    {
        using var c = Abrir();
        return c.Escalar<string>("SELECT id FROM book_file WHERE book_id = @b", ("@b", livro.Id.ToString()))!;
    }

    public int TotalDePaginasGravadas()
    {
        using var c = Abrir();
        return c.Escalar<int>("SELECT count(*) FROM document_page");
    }

    public List<int> PaginasDo(Livro livro)
    {
        using var c = Abrir();
        return [.. c.Colunas("SELECT page FROM document_page WHERE book_file_id = @f ORDER BY page", ("@f", ArquivoDe(livro))).Select(int.Parse)];
    }

    public List<string> TextosDo(Livro livro)
    {
        using var c = Abrir();
        return c.Colunas("SELECT text_index FROM document_page WHERE book_file_id = @f ORDER BY page", ("@f", ArquivoDe(livro)));
    }

    /// <summary>
    /// A invariante do indice: o integrity-check do FTS5 compara o indice invertido com a tabela de conteudo (lanca se divergirem) e o numero de
    /// documentos do FTS (tabela sombra docsize) e igual ao de linhas de document_page.
    /// </summary>
    public void AssertIndiceIntegro()
    {
        using var c = Abrir();
        AssertIndiceIntegro(c);
    }

    public static void AssertIndiceIntegro(SqliteConnection c)
    {
        c.Executar("INSERT INTO document_page_fts (document_page_fts, rank) VALUES ('integrity-check', 1)");
        Assert.Equal(c.Escalar<long>("SELECT count(*) FROM document_page"), c.Escalar<long>("SELECT count(*) FROM document_page_fts_docsize"));
        Assert.Equal("ok", c.Escalar<string>("PRAGMA quick_check"));
        Assert.Empty(c.Colunas("PRAGMA foreign_key_check"));
    }

    /// <summary>Consulta FTS5 de BAIXO nivel (sem o construtor de consulta do E5-3): paginas do livro que casam com a expressao MATCH, na faixa de rowid do livro.</summary>
    public static List<int> Buscar(SqliteConnection c, string arquivoId, string expressao) =>
        [.. c.Colunas(
            "SELECT dp.page FROM document_page_fts JOIN document_page dp ON dp.id = document_page_fts.rowid " +
            "WHERE document_page_fts MATCH @q AND dp.book_file_id = @f ORDER BY dp.page", ("@q", expressao), ("@f", arquivoId)).Select(int.Parse)];

    public List<int> Buscar(Livro livro, string expressao)
    {
        using var c = Abrir();
        return Buscar(c, ArquivoDe(livro), expressao);
    }
}
