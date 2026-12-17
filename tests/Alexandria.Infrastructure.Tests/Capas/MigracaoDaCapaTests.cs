using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;
using static Alexandria.Infrastructure.Tests.SqlAuxiliar;

namespace Alexandria.Infrastructure.Tests.Capas;

/// <summary>Migracao 0002 (DEC-055): colunas da capa em book, sem perda de dado de um banco 1.0.0, com CHECKs e gatilhos que impedem estado impossivel.</summary>
public sealed class MigracaoDaCapaTests : IDisposable
{
    private readonly BancoTemporario _banco = new();

    public void Dispose() => _banco.Dispose();

    private static IReadOnlyList<ScriptDeMigracao> SoOPrimeiro() => [.. ScriptsEmbutidos.Carregar().Take(1)];

    [Fact]
    public void O_script_2_existe_e_e_o_da_capa()
    {
        var scripts = ScriptsEmbutidos.Carregar();

        Assert.True(scripts.Count >= 2);
        Assert.Equal("capa_do_livro", scripts[1].Nome);
        Assert.Equal(2, scripts[1].Versao);
    }

    [Fact]
    public void Banco_novo_nasce_com_as_colunas_e_o_padrao_primeira()
    {
        BancoTemporario.NovoMigrador(_banco.Fabrica).Migrar();
        using var c = _banco.Abrir();

        var colunas = c.Colunas("SELECT name FROM pragma_table_info('book')");
        Assert.Contains("cover_mode", colunas);
        Assert.Contains("cover_page", colunas);
        var livro = Semente.Livro(c);
        Assert.Equal("first", c.Escalar<string>("SELECT cover_mode FROM book WHERE id = @i", ("@i", livro)));
        Assert.Null(c.Escalar<int?>("SELECT cover_page FROM book WHERE id = @i", ("@i", livro)));
    }

    [Fact]
    public void Banco_1_0_0_com_dados_migra_para_o_esquema_2_sem_perder_nada_e_tudo_vira_primeira()
    {
        BancoTemporario.NovoMigrador(_banco.Fabrica, SoOPrimeiro()).Migrar();
        string a, b;
        using (var c = _banco.Abrir())
        {
            Assert.Equal(1, c.Escalar<long>("PRAGMA user_version"));
            Assert.DoesNotContain("cover_mode", c.Colunas("SELECT name FROM pragma_table_info('book')"));
            a = Semente.Livro(c, "Livro A");
            b = Semente.Livro(c, "Livro B");
            var arquivoA = Semente.Arquivo(c, a, sha: Semente.Hash('a'));
            Semente.Arquivo(c, b, sha: Semente.Hash('b'));
            var destaque = Semente.Destaque(c, a);
            Semente.Nota(c, a, 10, destaque);
            Semente.Marcador(c, a);
            Semente.Pagina(c, arquivoA, 1, "texto da pagina um");
            c.Executar("INSERT INTO reading_progress (book_id, page) VALUES (@b, 7)", ("@b", a));
        }

        var resultado = BancoTemporario.NovoMigrador(_banco.Fabrica).Migrar();

        Assert.Equal(1, resultado.VersaoAnterior);
        Assert.Equal(ScriptsEmbutidos.Carregar().Count, resultado.VersaoAtual);
        using var depois = _banco.Abrir();
        Assert.Equal(2, depois.Escalar<long>("SELECT count(*) FROM book"));
        Assert.Equal(2, depois.Escalar<long>("SELECT count(*) FROM book_file"));
        Assert.Equal(1, depois.Escalar<long>("SELECT count(*) FROM highlight"));
        Assert.Equal(1, depois.Escalar<long>("SELECT count(*) FROM note"));
        Assert.Equal(1, depois.Escalar<long>("SELECT count(*) FROM bookmark"));
        Assert.Equal(1, depois.Escalar<long>("SELECT count(*) FROM document_page"));
        Assert.Equal(1, depois.Escalar<long>("SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'texto'"));
        Assert.Equal(7, depois.Escalar<long>("SELECT page FROM reading_progress WHERE book_id = @b", ("@b", a)));
        Assert.Equal(["Livro A", "Livro B"], depois.Colunas("SELECT title FROM book ORDER BY title"));
        Assert.Equal(["first", "first"], depois.Colunas("SELECT cover_mode FROM book"));
        Assert.Equal(0, depois.Escalar<long>("SELECT count(*) FROM book WHERE cover_page IS NOT NULL"));
        Assert.Empty(VerificadorDeBanco.IntegridadeCompleta(depois));
        Assert.Equal(2, depois.Escalar<long>("SELECT count(*) FROM schema_migration"));
        _ = b;
    }

    [Fact]
    public void Migrar_um_banco_1_0_0_gera_a_copia_pre_migracao_com_o_esquema_antigo_intacto()
    {
        BancoTemporario.NovoMigrador(_banco.Fabrica, SoOPrimeiro()).Migrar();
        using (var c = _banco.Abrir())
        {
            Semente.Livro(c, "Livro");
        }

        var copias = Path.Combine(Path.GetDirectoryName(_banco.Caminho)!, "migracoes");
        new MigradorDeBanco(_banco.Fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste", new CopiaPreMigracao(copias, TimeProvider.System)).Migrar();

        var copia = Assert.Single(Directory.GetFiles(copias));
        Assert.Matches(@"pre-migration-v1-to-v2-\d{8}T\d{6}Z\.db$", Path.GetFileName(copia));
        using var c2 = new SqliteConnection($"Data Source={copia};Mode=ReadOnly;Pooling=False");
        c2.Open();
        Assert.Equal(1, c2.Escalar<long>("PRAGMA user_version"));
        Assert.DoesNotContain("cover_mode", c2.Colunas("SELECT name FROM pragma_table_info('book')"));
        Assert.Equal(1, c2.Escalar<long>("SELECT count(*) FROM book"));
    }

    [Fact]
    public void Rodar_a_migracao_de_novo_nao_muda_nada()
    {
        BancoTemporario.NovoMigrador(_banco.Fabrica).Migrar();
        using (var c = _banco.Abrir())
        {
            var livro = Semente.Livro(c);
            c.Executar("UPDATE book SET cover_mode = 'page', cover_page = 9 WHERE id = @i", ("@i", livro));
        }

        var segunda = BancoTemporario.NovoMigrador(_banco.Fabrica).Migrar();

        Assert.Equal(segunda.VersaoAnterior, segunda.VersaoAtual);
        using var depois = _banco.Abrir();
        Assert.Equal(9, depois.Escalar<long>("SELECT cover_page FROM book"));
    }

    [Theory]
    [InlineData("'page'", "5", true)]
    [InlineData("'page'", "1", true)]
    [InlineData("'first'", "NULL", true)]
    [InlineData("'drawn'", "NULL", true)]
    [InlineData("'page'", "NULL", false)] // pagina sem numero
    [InlineData("'page'", "0", false)]
    [InlineData("'page'", "-4", false)]
    [InlineData("'first'", "5", false)] // numero fora do modo pagina
    [InlineData("'drawn'", "5", false)]
    [InlineData("'outro'", "NULL", false)] // modo desconhecido
    [InlineData("''", "NULL", false)]
    [InlineData("NULL", "NULL", false)] // NOT NULL
    public void Gravacao_direta_so_aceita_os_pares_validos_de_modo_e_pagina(string modo, string pagina, bool aceita)
    {
        BancoTemporario.NovoMigrador(_banco.Fabrica).Migrar();
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);

        var atualizar = () => c.Executar($"UPDATE book SET cover_mode = {modo}, cover_page = {pagina} WHERE id = @i", ("@i", livro));
        var inserir = () => c.Executar(
            $"INSERT INTO book (id, title, title_sort, search_key, cover_mode, cover_page) VALUES (@id, 't', 't', 't', {modo}, {pagina})",
            ("@id", Semente.NovoId()));

        if (aceita)
        {
            atualizar();
            inserir();
        }
        else
        {
            AssertViolacao(() => atualizar());
            AssertViolacao(() => inserir());
        }
    }

    [Fact]
    public void Mudar_so_o_modo_ou_so_a_pagina_para_um_par_invalido_e_recusado()
    {
        BancoTemporario.NovoMigrador(_banco.Fabrica).Migrar();
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        c.Executar("UPDATE book SET cover_mode = 'page', cover_page = 4 WHERE id = @i", ("@i", livro));

        AssertViolacao(() => c.Executar("UPDATE book SET cover_mode = 'first' WHERE id = @i", ("@i", livro))); // sobraria a pagina 4
        AssertViolacao(() => c.Executar("UPDATE book SET cover_page = NULL WHERE id = @i", ("@i", livro))); // modo pagina sem numero
        Assert.Equal("page", c.Escalar<string>("SELECT cover_mode FROM book"));
        Assert.Equal(4, c.Escalar<long>("SELECT cover_page FROM book"));
    }

    [Fact]
    public void Editar_outras_colunas_do_livro_nao_toca_na_escolha_da_capa()
    {
        BancoTemporario.NovoMigrador(_banco.Fabrica).Migrar();
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        c.Executar("UPDATE book SET cover_mode = 'page', cover_page = 12 WHERE id = @i", ("@i", livro));

        c.Executar("UPDATE book SET title = 'Novo', title_sort = 'novo', search_key = 'novo', author = 'X' WHERE id = @i", ("@i", livro));

        Assert.Equal("page", c.Escalar<string>("SELECT cover_mode FROM book"));
        Assert.Equal(12, c.Escalar<long>("SELECT cover_page FROM book"));
    }

    [Fact]
    public void Trocar_o_PDF_do_livro_mantem_a_escolha_mesmo_com_menos_paginas()
    {
        BancoTemporario.NovoMigrador(_banco.Fabrica).Migrar();
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        Semente.Arquivo(c, livro);
        c.Executar("UPDATE book SET cover_mode = 'page', cover_page = 200 WHERE id = @i", ("@i", livro));

        c.Executar("UPDATE book_file SET page_count = 10, sha256 = @h WHERE book_id = @i", ("@i", livro), ("@h", Semente.Hash('f')));

        Assert.Equal("page", c.Escalar<string>("SELECT cover_mode FROM book"));
        Assert.Equal(200, c.Escalar<long>("SELECT cover_page FROM book")); // a leitura trata como pagina 1; o valor fica
    }

    [Fact]
    public void Remover_o_livro_leva_a_escolha_junto_e_nao_deixa_resto()
    {
        BancoTemporario.NovoMigrador(_banco.Fabrica).Migrar();
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        Semente.Arquivo(c, livro);
        c.Executar("UPDATE book SET cover_mode = 'page', cover_page = 3 WHERE id = @i", ("@i", livro));

        c.Executar("DELETE FROM book WHERE id = @i", ("@i", livro));

        Assert.Equal(0, c.Escalar<long>("SELECT count(*) FROM book"));
        Assert.Equal(0, c.Escalar<long>("SELECT count(*) FROM book_file"));
    }
}
