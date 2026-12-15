using System.Text;

namespace Alexandria.Infrastructure.Tests;

/// <summary>DATA-MODEL 9, T9: FTS5 com unicode61 remove_diacritics 2 no build real do pacote nativo.</summary>
public sealed class BuscaFts5Tests : IDisposable
{
    private readonly BancoTemporario _banco = BancoTemporario.Migrado();

    public void Dispose() => _banco.Dispose();

    private (Microsoft.Data.Sqlite.SqliteConnection Conexao, string Arquivo) Preparar(params string[] paginas)
    {
        var c = _banco.Abrir();
        var arquivo = Semente.Arquivo(c, Semente.Livro(c));
        for (var i = 0; i < paginas.Length; i++)
        {
            Semente.Pagina(c, arquivo, i + 1, paginas[i]);
        }

        return (c, arquivo);
    }

    private static List<string> Paginas(Microsoft.Data.Sqlite.SqliteConnection c, string consulta) =>
        c.Colunas(
            "SELECT dp.page FROM document_page_fts f JOIN document_page dp ON dp.id = f.rowid " +
            "WHERE document_page_fts MATCH @q ORDER BY dp.page", ("@q", consulta));

    [Fact]
    public void O_build_do_provedor_nativo_tem_FTS5_e_JSON()
    {
        using var c = _banco.Abrir();

        Assert.Equal(1, c.Escalar<long>("SELECT json_valid('[]')"));
        var opcoes = c.Colunas("PRAGMA compile_options");
        Assert.Contains("ENABLE_FTS5", opcoes);
        Assert.StartsWith("3.", c.Escalar<string>("SELECT sqlite_version()"));
    }

    [Fact]
    public void Acento_e_caixa_sao_ignorados_nos_dois_sentidos()
    {
        var (c, _) = Preparar("O CORAÇÃO da ação humana", "texto sem relacao", "coracao simples aliocha", "Aliócha Karamázov");
        using var _c = c;

        Assert.Equal(["1", "3"], Paginas(c, "coracao"));
        Assert.Equal(["1", "3"], Paginas(c, "CORAÇÃO"));
        Assert.Equal(["1"], Paginas(c, "acao"));
        Assert.Equal(["1"], Paginas(c, "AÇÃO"));
        Assert.Equal(["3", "4"], Paginas(c, "aliocha"));
        Assert.Equal(["3", "4"], Paginas(c, "ALIÓCHA"));
        Assert.Equal(["4"], Paginas(c, "karamazov"));
    }

    [Fact]
    public void Texto_em_NFD_casa_com_a_consulta_sem_acento()
    {
        var nfd = "informac\u0327a\u0303o".Normalize(NormalizationForm.FormD); // informação decomposta
        var (c, _) = Preparar(nfd);
        using var _c = c;

        Assert.Equal(["1"], Paginas(c, "informacao"));
        Assert.Equal(["1"], Paginas(c, "informação"));
    }

    [Fact]
    public void Prefixo_frase_e_zero_resultados()
    {
        var (c, _) = Preparar("informação e comunicação", "a informática", "nada a ver");
        using var _c = c;

        Assert.Equal(["1", "2"], Paginas(c, "\"informac\"* OR \"inform\"*"));
        Assert.Equal(["1"], Paginas(c, "\"informacao e comunicacao\""));
        Assert.Empty(Paginas(c, "\"comunicacao e informacao\""));
        Assert.Empty(Paginas(c, "inexistente"));
    }

    [Fact]
    public void Snippet_devolve_marcadores_e_le_do_texto_da_tabela_de_conteudo()
    {
        var (c, _) = Preparar("no principio era o Verbo e o verbo estava com Deus");
        using var _c = c;

        var trecho = c.Escalar<string>(
            "SELECT snippet(document_page_fts, 0, char(2), char(3), '...', 12) FROM document_page_fts WHERE document_page_fts MATCH 'verbo'");

        Assert.Contains("\u0002Verbo\u0003", trecho);
    }

    [Fact]
    public void Gatilhos_mantem_o_indice_em_insercao_atualizacao_e_exclusao()
    {
        var (c, arquivo) = Preparar("alfa beta");
        using var _c = c;
        Assert.Equal(["1"], Paginas(c, "alfa"));

        c.Executar("UPDATE document_page SET text_index = 'gama delta' WHERE book_file_id = @f", ("@f", arquivo));
        Assert.Empty(Paginas(c, "alfa"));
        Assert.Equal(["1"], Paginas(c, "gama"));

        c.Executar("DELETE FROM document_page WHERE book_file_id = @f", ("@f", arquivo));
        Assert.Empty(Paginas(c, "gama"));
        Assert.Empty(VerificadorDeBancoAjuda.Fts(c));
    }

    [Fact]
    public void Rebuild_reproduz_o_mesmo_resultado_e_o_integrity_check_passa()
    {
        var (c, _) = Preparar("coração", "ação", "emoção");
        using var _c = c;
        var antes = Paginas(c, "\"o\"* OR coracao OR acao OR emocao");

        c.Executar("INSERT INTO document_page_fts (document_page_fts) VALUES ('rebuild')");

        Assert.Equal(antes, Paginas(c, "\"o\"* OR coracao OR acao OR emocao"));
        Assert.Empty(VerificadorDeBancoAjuda.Fts(c));
    }

    [Fact]
    public void Busca_dentro_do_livro_devolve_so_paginas_do_livro_com_faixa_de_rowid_4_4()
    {
        using var c = _banco.Abrir();
        var arquivoA = Semente.Arquivo(c, Semente.Livro(c, "A"));
        var arquivoB = Semente.Arquivo(c, Semente.Livro(c, "B"));
        // paginas intercaladas: a faixa fica larga mas o resultado continua correto
        Semente.Pagina(c, arquivoA, 1, "tema comum a");
        Semente.Pagina(c, arquivoB, 1, "tema comum b");
        Semente.Pagina(c, arquivoA, 2, "tema comum a de novo");

        var paginas = c.Colunas(
            "SELECT dp.page FROM document_page_fts JOIN document_page dp ON dp.id = document_page_fts.rowid " +
            "WHERE document_page_fts MATCH @q " +
            "AND document_page_fts.rowid BETWEEN (SELECT min(id) FROM document_page WHERE book_file_id = @f) " +
            "AND (SELECT max(id) FROM document_page WHERE book_file_id = @f) AND dp.book_file_id = @f ORDER BY dp.page",
            ("@q", "tema"), ("@f", arquivoA));

        Assert.Equal(["1", "2"], paginas);
    }

    private static class VerificadorDeBancoAjuda
    {
        public static IReadOnlyList<string> Fts(Microsoft.Data.Sqlite.SqliteConnection c) => Persistencia.VerificadorDeBanco.IndiceFts(c);
    }
}
