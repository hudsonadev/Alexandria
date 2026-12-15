using static Alexandria.Infrastructure.Tests.SqlAuxiliar;

namespace Alexandria.Infrastructure.Tests;

/// <summary>DATA-MODEL 9, T7: cada CHECK, UNIQUE, FK e gatilho do script recusa o que deve.</summary>
public sealed class EsquemaRestricoesTests : IDisposable
{
    private readonly BancoTemporario _banco = BancoTemporario.Migrado();

    public void Dispose() => _banco.Dispose();

    [Fact]
    public void Linhas_validas_minimas_sao_aceitas()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        var arquivo = Semente.Arquivo(c, livro);
        var destaque = Semente.Destaque(c, livro);
        Semente.Nota(c, livro, 10, destaque);
        Semente.Marcador(c, livro);
        Semente.Pagina(c, arquivo, 1, "texto");
        c.Executar("INSERT INTO reading_progress (book_id, page) VALUES (@b, 5)", ("@b", livro));

        Assert.Equal("filename", c.Escalar<string>("SELECT meta_source FROM book"));
        Assert.Equal("gold", c.Escalar<string>("SELECT color FROM highlight"));
        Assert.Equal("ok", c.Escalar<string>("SELECT anchor_status FROM highlight"));
        Assert.Equal("not_started", c.Escalar<string>("SELECT index_state FROM book_file"));
        Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z$", c.Escalar<string>("SELECT created_at FROM book")!);
    }

    [Theory]
    [InlineData("0197C0DE-0000-7000-8000-000000000001")] // maiuscula
    [InlineData("curto")]
    public void Id_fora_do_formato_uuid_minusculo_e_recusado(string id)
    {
        using var c = _banco.Abrir();
        AssertViolacao(() => c.Executar("INSERT INTO book (id, title, title_sort, search_key) VALUES (@id, 't', 't', 't')", ("@id", id)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Titulo_vazio_e_recusado(string titulo)
    {
        using var c = _banco.Abrir();
        AssertViolacao(() => c.Executar("INSERT INTO book (id, title, title_sort, search_key) VALUES (@id, @t, 't', 't')", ("@id", Semente.NovoId()), ("@t", titulo)));
    }

    [Theory]
    [InlineData("year", "0")]
    [InlineData("year", "10000")]
    [InlineData("meta_source", "'web'")]
    public void Metadado_invalido_do_livro_e_recusado(string coluna, string valor)
    {
        using var c = _banco.Abrir();
        AssertViolacao(() => c.Executar($"INSERT INTO book (id, title, title_sort, search_key, {coluna}) VALUES (@id, 't', 't', 't', {valor})", ("@id", Semente.NovoId())));
    }

    [Fact]
    public void Formato_de_tempo_fora_do_padrao_e_recusado()
    {
        using var c = _banco.Abrir();
        AssertViolacao(() => c.Executar(
            "INSERT INTO book (id, title, title_sort, search_key, created_at) VALUES (@id, 't', 't', 't', '2026-12-07 18:15:00')",
            ("@id", Semente.NovoId())));
    }

    [Theory]
    [InlineData("/livros/a.pdf")]
    [InlineData("C:/livros/a.pdf")]
    [InlineData("livros/../a.pdf")]
    [InlineData("../a.pdf")]
    [InlineData("livros\\a.pdf")]
    [InlineData("")]
    public void Caminho_relativo_invalido_e_recusado(string relPath)
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        AssertViolacao(() => Semente.Arquivo(c, livro, relPath));
    }

    [Fact]
    public void Nome_com_dois_pontos_seguidos_dentro_do_nome_passa()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        Semente.Arquivo(c, livro, "livros/x/Vol..1.pdf");
    }

    [Fact]
    public void Segundo_arquivo_no_mesmo_livro_e_recusado()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        Semente.Arquivo(c, livro, "livros/a/a.pdf");
        AssertViolacao(() => Semente.Arquivo(c, livro, "livros/b/b.pdf"));
    }

    [Fact]
    public void Mesmo_rel_path_em_dois_livros_e_recusado()
    {
        using var c = _banco.Abrir();
        Semente.Arquivo(c, Semente.Livro(c), "livros/a/a.pdf");
        AssertViolacao(() => Semente.Arquivo(c, Semente.Livro(c), "livros/a/a.pdf"));
    }

    [Fact]
    public void Mesmo_hash_em_dois_livros_e_aceito_importar_mesmo_assim_DEC_003()
    {
        using var c = _banco.Abrir();
        Semente.Arquivo(c, Semente.Livro(c), "livros/a/a.pdf", Semente.Hash('b'));
        Semente.Arquivo(c, Semente.Livro(c), "livros/b/b.pdf", Semente.Hash('b'));
    }

    [Theory]
    [InlineData("sha256", "'abc'")]
    [InlineData("sha256", "'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA'")]
    [InlineData("size_bytes", "0")]
    [InlineData("page_count", "0")]
    [InlineData("format", "'epub'")]
    [InlineData("index_state", "'error'")] // sem codigo de erro
    [InlineData("index_state", "'desconhecido'")]
    public void Arquivo_com_valor_invalido_e_recusado(string coluna, string valor)
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        // sobrescreve a coluna do INSERT valido por UPDATE, que e checado do mesmo modo
        Semente.Arquivo(c, livro);
        AssertViolacao(() => c.Executar($"UPDATE book_file SET {coluna} = {valor}"));
    }

    [Fact]
    public void Estado_error_com_codigo_e_aceito_e_codigo_com_estado_completed_e_recusado()
    {
        using var c = _banco.Abrir();
        Semente.Arquivo(c, Semente.Livro(c));

        c.Executar("UPDATE book_file SET index_state = 'error', index_error_code = 'extractor_crash'");
        AssertViolacao(() => c.Executar("UPDATE book_file SET index_state = 'completed'"));
        AssertViolacao(() => c.Executar("UPDATE book_file SET index_error_code = 'inventado'"));
    }

    [Fact]
    public void Arquivo_de_livro_inexistente_e_recusado_pela_FK()
    {
        using var c = _banco.Abrir();
        AssertViolacao(() => Semente.Arquivo(c, Semente.NovoId()));
    }

    [Fact]
    public void Marcador_duplicado_na_mesma_pagina_e_recusado_e_pagina_zero_tambem()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        Semente.Marcador(c, livro, 7);
        Semente.Marcador(c, livro, 8);
        AssertViolacao(() => Semente.Marcador(c, livro, 7));
        AssertViolacao(() => Semente.Marcador(c, livro, 0));
    }

    [Theory]
    [InlineData("page", "0")]
    [InlineData("page_fraction", "1.5")]
    [InlineData("page_fraction", "-0.1")]
    [InlineData("zoom", "0.2")]
    [InlineData("zoom", "5")]
    public void Progresso_invalido_e_recusado(string coluna, string valor)
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        c.Executar("INSERT INTO reading_progress (book_id, page) VALUES (@b, 1)", ("@b", livro));
        AssertViolacao(() => c.Executar($"UPDATE reading_progress SET {coluna} = {valor}"));
    }

    [Fact]
    public void Zoom_nulo_significa_ajustar_e_e_aceito()
    {
        using var c = _banco.Abrir();
        c.Executar("INSERT INTO reading_progress (book_id, page, zoom) VALUES (@b, 1, NULL)", ("@b", Semente.Livro(c)));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("nao e json")]
    [InlineData("{\"a\":1}")]
    public void Retangulos_invalidos_do_destaque_sao_recusados(string rects)
    {
        using var c = _banco.Abrir();
        AssertViolacao(() => Semente.Destaque(c, Semente.Livro(c), 1, rects));
    }

    [Fact]
    public void Limite_de_retangulos_do_SQL_implementado_e_500_DIVERGENCIA_com_DATA_MODEL_200()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        string Rects(int n) => "[" + string.Join(",", Enumerable.Repeat("[0.1,0.1,0.2,0.2]", n)) + "]";

        Semente.Destaque(c, livro, 1, Rects(500));
        AssertViolacao(() => Semente.Destaque(c, livro, 2, Rects(501)));
    }

    [Theory]
    [InlineData("quote", "''")]
    [InlineData("page_rotate", "45")]
    [InlineData("page_width_pt", "0")]
    [InlineData("anchor_file_hash", "'curto'")]
    [InlineData("anchor_status", "'talvez'")]
    [InlineData("color", "''")]
    [InlineData("page", "0")]
    public void Destaque_com_valor_invalido_e_recusado(string coluna, string valor)
    {
        using var c = _banco.Abrir();
        Semente.Destaque(c, Semente.Livro(c));
        AssertViolacao(() => c.Executar($"UPDATE highlight SET {coluna} = {valor}"));
    }

    [Theory]
    [InlineData("ok")]
    [InlineData("reanchored")]
    [InlineData("needs_review")]
    [InlineData("lost")]
    public void Estados_de_ancora_previstos_sao_aceitos(string estado)
    {
        using var c = _banco.Abrir();
        Semente.Destaque(c, Semente.Livro(c));
        c.Executar("UPDATE highlight SET anchor_status = @s", ("@s", estado));
    }

    [Fact]
    public void Segunda_nota_no_mesmo_destaque_e_recusada_mas_notas_soltas_se_repetem()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        var destaque = Semente.Destaque(c, livro, 10);
        Semente.Nota(c, livro, 10, destaque);
        AssertViolacao(() => Semente.Nota(c, livro, 10, destaque));

        Semente.Nota(c, livro, 10);
        Semente.Nota(c, livro, 10);
    }

    [Fact]
    public void Nota_ligada_a_destaque_de_outra_pagina_ou_outro_livro_e_recusada_na_insercao()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        var outroLivro = Semente.Livro(c, "Outro");
        var destaque = Semente.Destaque(c, livro, 10);

        AssertViolacao(() => Semente.Nota(c, livro, 11, destaque));
        AssertViolacao(() => Semente.Nota(c, outroLivro, 10, destaque));
    }

    [Fact]
    public void Nota_ligada_a_destaque_nao_pode_ser_movida_de_pagina_ou_livro()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        var outroLivro = Semente.Livro(c, "Outro");
        var destaque = Semente.Destaque(c, livro, 10);
        var nota = Semente.Nota(c, livro, 10, destaque);

        AssertViolacao(() => c.Executar("UPDATE note SET page = 11 WHERE id = @n", ("@n", nota)));
        AssertViolacao(() => c.Executar("UPDATE note SET book_id = @o WHERE id = @n", ("@o", outroLivro), ("@n", nota)));
    }

    [Fact]
    public void Nota_com_destaque_inexistente_e_recusada()
    {
        using var c = _banco.Abrir();
        AssertViolacao(() => Semente.Nota(c, Semente.Livro(c), 10, Semente.NovoId()));
    }

    [Fact]
    public void Pagina_de_texto_duplicada_no_mesmo_arquivo_e_recusada_e_status_invalido_tambem()
    {
        using var c = _banco.Abrir();
        var arquivo = Semente.Arquivo(c, Semente.Livro(c));
        Semente.Pagina(c, arquivo, 1, "a");
        AssertViolacao(() => Semente.Pagina(c, arquivo, 1, "b"));
        AssertViolacao(() => c.Executar("UPDATE document_page SET status = 'quebrado'"));
        AssertViolacao(() => Semente.Pagina(c, arquivo, 0, "c"));
    }

    [Fact]
    public void Gatilho_touch_atualiza_updated_at_quando_o_app_nao_o_altera()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        c.Executar("UPDATE book SET updated_at = '2020-01-01T00:00:00.000Z' WHERE id = @b", ("@b", livro));

        c.Executar("UPDATE book SET title = 'Novo titulo' WHERE id = @b", ("@b", livro));

        var atualizado = c.Escalar<string>("SELECT updated_at FROM book WHERE id = @b", ("@b", livro))!;
        Assert.True(string.CompareOrdinal(atualizado, "2020-01-01T00:00:00.000Z") > 0, atualizado);
    }

    [Fact]
    public void Gatilho_touch_respeita_updated_at_informado_pelo_app()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);

        c.Executar("UPDATE book SET title = 'x', updated_at = '2030-05-05T10:00:00.000Z' WHERE id = @b", ("@b", livro));

        Assert.Equal("2030-05-05T10:00:00.000Z", c.Escalar<string>("SELECT updated_at FROM book WHERE id = @b", ("@b", livro)));
    }

    [Theory]
    [InlineData("book_file", "size_bytes = 2000")]
    [InlineData("highlight", "color = 'blue'")]
    [InlineData("note", "body = 'editado'")]
    public void Gatilho_touch_existe_nas_demais_tabelas_mutaveis(string tabela, string alteracao)
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        Semente.Arquivo(c, livro);
        Semente.Destaque(c, livro);
        Semente.Nota(c, livro);
        c.Executar($"UPDATE {tabela} SET updated_at = '2020-01-01T00:00:00.000Z'");

        c.Executar($"UPDATE {tabela} SET {alteracao}");

        Assert.NotEqual("2020-01-01T00:00:00.000Z", c.Escalar<string>($"SELECT updated_at FROM {tabela}"));
    }
}
