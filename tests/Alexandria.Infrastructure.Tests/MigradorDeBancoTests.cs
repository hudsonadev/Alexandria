using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests;

public sealed class MigradorDeBancoTests
{
    private const long ApplicationIdAlexandria = 0x414C4558;

    private static readonly ScriptDeMigracao Antigo = new(1, "antigo", "CREATE TABLE livro_antigo (id INTEGER PRIMARY KEY, titulo TEXT NOT NULL);");
    private static readonly ScriptDeMigracao Novo = new(2, "nova_coluna", "ALTER TABLE livro_antigo ADD COLUMN autor TEXT NOT NULL DEFAULT 'desconhecido';");

    [Fact]
    public void Banco_novo_chega_a_versao_atual_com_identidade_WAL_e_historico()
    {
        using var banco = new BancoTemporario();
        var scripts = ScriptsEmbutidos.Carregar();

        var resultado = BancoTemporario.NovoMigrador(banco.Fabrica).Migrar();

        Assert.True(resultado.BancoCriado);
        Assert.Equal(0, resultado.VersaoAnterior);
        Assert.Equal(scripts.Count, resultado.VersaoAtual);

        using var c = banco.Abrir();
        Assert.Equal(ApplicationIdAlexandria, c.Escalar<long>("PRAGMA application_id"));
        Assert.Equal(1095517528, c.Escalar<long>("PRAGMA application_id"));
        Assert.Equal(scripts.Count, c.Escalar<long>("PRAGMA user_version"));
        Assert.Equal("wal", c.Escalar<string>("PRAGMA journal_mode"));
        Assert.Equal(scripts.Count, c.Escalar<long>("SELECT count(*) FROM schema_migration"));
        Assert.Equal(scripts.Count, c.Escalar<long>("SELECT max(version) FROM schema_migration"));
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
    }

    [Fact]
    public void Migracao_1_cria_as_tabelas_do_DATA_MODEL()
    {
        using var banco = BancoTemporario.Migrado();
        using var c = banco.Abrir();

        var tabelas = c.Colunas("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE '%\\_fts\\_%' ESCAPE '\\' ORDER BY name");

        foreach (var esperada in new[]
                 {
                     "book", "book_file", "reading_progress", "bookmark", "highlight", "note",
                     "document_page", "document_page_fts", "schema_migration",
                 })
        {
            Assert.Contains(esperada, tabelas);
        }

        Assert.DoesNotContain("setting", tabelas);
    }

    [Fact]
    public void Migrar_de_novo_nao_aplica_nada()
    {
        using var banco = new BancoTemporario();
        var migrador = BancoTemporario.NovoMigrador(banco.Fabrica);
        var primeira = migrador.Migrar();

        var segunda = migrador.Migrar();

        Assert.False(segunda.BancoCriado);
        Assert.Equal(primeira.VersaoAtual, segunda.VersaoAnterior);
        Assert.Equal(primeira.VersaoAtual, segunda.VersaoAtual);
        using var c = banco.Abrir();
        Assert.Equal(primeira.VersaoAtual, c.Escalar<long>("SELECT count(*) FROM schema_migration"));
    }

    [Fact]
    public void Banco_N_menos_1_migra_para_N_sem_perder_dados()
    {
        using var banco = new BancoTemporario();
        BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo]).Migrar();
        using (var c = banco.Abrir())
        {
            c.Executar("INSERT INTO livro_antigo (titulo) VALUES ('Dom Casmurro'), ('Meditacoes')");
        }

        var resultado = BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo, Novo]).Migrar();

        Assert.False(resultado.BancoCriado);
        Assert.Equal(1, resultado.VersaoAnterior);
        Assert.Equal(2, resultado.VersaoAtual);
        using var depois = banco.Abrir();
        Assert.Equal(2, depois.Escalar<long>("SELECT count(*) FROM livro_antigo"));
        Assert.Equal("desconhecido", depois.Escalar<string>("SELECT autor FROM livro_antigo WHERE titulo = 'Dom Casmurro'"));
        Assert.Equal(2, depois.Escalar<long>("PRAGMA user_version"));
        Assert.Equal(2, depois.Escalar<long>("SELECT count(*) FROM schema_migration"));
        Assert.Equal(ApplicationIdAlexandria, depois.Escalar<long>("PRAGMA application_id"));
    }

    [Fact]
    public void Banco_N_menos_1_real_migra_com_dados_do_esquema_da_migracao_1()
    {
        using var banco = new BancoTemporario();
        var real = ScriptsEmbutidos.Carregar();
        BancoTemporario.NovoMigrador(banco.Fabrica, real).Migrar();
        string livroId;
        using (var c = banco.Abrir())
        {
            livroId = Semente.Livro(c);
            var arquivo = Semente.Arquivo(c, livroId);
            Semente.Pagina(c, arquivo, 1, "texto da pagina");
            Semente.Destaque(c, livroId);
        }

        var proxima = new ScriptDeMigracao(real.Count + 1, "extra", "CREATE TABLE extra (id INTEGER PRIMARY KEY);");
        BancoTemporario.NovoMigrador(banco.Fabrica, [.. real, proxima]).Migrar();

        using var depois = banco.Abrir();
        Assert.Equal(1, depois.Escalar<long>("SELECT count(*) FROM book WHERE id = @id", ("@id", livroId)));
        Assert.Equal(1, depois.Escalar<long>("SELECT count(*) FROM highlight"));
        Assert.Equal(1, depois.Escalar<long>("SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'pagina'"));
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(depois));
        Assert.Empty(VerificadorDeBanco.IndiceFts(depois));
        Assert.Empty(VerificadorDeBanco.QuickCheck(depois));
    }

    [Fact]
    public void Recusa_banco_sqlite_de_outro_aplicativo_com_application_id_diferente()
    {
        using var banco = new BancoTemporario();
        using (var c = banco.Abrir())
        {
            c.Executar("CREATE TABLE alheia (id INTEGER)");
            c.Executar("PRAGMA application_id = 123456");
        }

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica).Migrar());

        Assert.Equal(MotivoFalhaMigracao.BancoAlheio, erro.Motivo);
        using var depois = banco.Abrir();
        Assert.Equal(123456, depois.Escalar<long>("PRAGMA application_id"));
        Assert.Equal(0, depois.Escalar<long>("PRAGMA user_version"));
        Assert.NotEqual("wal", depois.Escalar<string>("PRAGMA journal_mode")); // nao altera arquivo alheio
    }

    [Fact]
    public void Recusa_banco_com_tabelas_e_sem_application_id()
    {
        using var banco = new BancoTemporario();
        using (var c = banco.Abrir())
        {
            c.Executar("CREATE TABLE alheia (id INTEGER)");
        }

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica).Migrar());

        Assert.Equal(MotivoFalhaMigracao.BancoAlheio, erro.Motivo);
    }

    [Fact]
    public void Recusa_arquivo_que_nao_e_sqlite()
    {
        using var banco = new BancoTemporario();
        File.WriteAllText(banco.Caminho, new string('x', 5000));

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica).Migrar());

        Assert.Equal(MotivoFalhaMigracao.BancoAlheio, erro.Motivo);
    }

    [Fact]
    public void Recusa_banco_com_user_version_maior_que_o_do_app()
    {
        using var banco = new BancoTemporario();
        BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo, Novo]).Migrar();

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo]).Migrar());

        Assert.Equal(MotivoFalhaMigracao.BancoMaisNovo, erro.Motivo);
        using var c = banco.Abrir();
        Assert.Equal(2, c.Escalar<long>("PRAGMA user_version")); // nada foi tocado
    }

    [Fact]
    public void Migracao_que_falha_no_meio_nao_deixa_nada_pela_metade()
    {
        using var banco = new BancoTemporario();
        BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo]).Migrar();
        var defeituoso = new ScriptDeMigracao(
            2, "defeituosa",
            "ALTER TABLE livro_antigo ADD COLUMN autor TEXT; CREATE TABLE criada_antes (id INTEGER); INSERT INTO tabela_que_nao_existe VALUES (1);");

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo, defeituoso]).Migrar());

        Assert.Equal(MotivoFalhaMigracao.ScriptFalhou, erro.Motivo);
        Assert.Equal(2, erro.Versao);
        using var c = banco.Abrir();
        Assert.Equal(1, c.Escalar<long>("PRAGMA user_version"));
        Assert.Equal(1, c.Escalar<long>("SELECT count(*) FROM schema_migration"));
        Assert.Equal(0, c.Escalar<long>("SELECT count(*) FROM sqlite_master WHERE name = 'criada_antes'"));
        Assert.DoesNotContain("autor", c.Colunas("SELECT name FROM pragma_table_info('livro_antigo')"));
    }

    [Fact]
    public void Primeira_migracao_que_falha_deixa_o_banco_ainda_novo()
    {
        using var banco = new BancoTemporario();
        var quebrado = new ScriptDeMigracao(1, "quebrado", "CREATE TABLE a (id INTEGER); INSERT INTO nada VALUES (1);");
        Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica, [quebrado]).Migrar());

        var resultado = BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo]).Migrar(); // nao foi marcado como alheio

        Assert.True(resultado.BancoCriado);
        Assert.Equal(1, resultado.VersaoAtual);
    }

    [Fact]
    public void Recusa_script_ja_aplicado_que_foi_alterado()
    {
        using var banco = new BancoTemporario();
        BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo]).Migrar();
        var adulterado = new ScriptDeMigracao(1, "antigo", Antigo.Sql + " -- editado depois de liberado");

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica, [adulterado, Novo]).Migrar());

        Assert.Equal(MotivoFalhaMigracao.ScriptAdulterado, erro.Motivo);
    }

    [Fact]
    public void Quebra_de_linha_diferente_nao_conta_como_alteracao_do_script()
    {
        var lf = new ScriptDeMigracao(1, "x", "CREATE TABLE a (id INTEGER);\n-- fim\n");
        var crlf = new ScriptDeMigracao(1, "x", "CREATE TABLE a (id INTEGER);\r\n-- fim\r\n");

        Assert.Equal(lf.Sha256, crlf.Sha256);
        Assert.Equal(64, lf.Sha256.Length);
    }

    [Fact]
    public void Recusa_user_version_que_diverge_do_historico()
    {
        using var banco = new BancoTemporario();
        BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo, Novo]).Migrar();
        using (var c = banco.Abrir())
        {
            c.Executar("DELETE FROM schema_migration WHERE version = 2");
        }

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo, Novo]).Migrar());

        Assert.Equal(MotivoFalhaMigracao.EstadoInconsistente, erro.Motivo);
    }

    [Fact]
    public void Recusa_conjunto_de_scripts_com_lacuna_ou_fora_de_ordem()
    {
        using var banco = new BancoTemporario();
        var terceiro = new ScriptDeMigracao(3, "pula", "SELECT 1;");

        Assert.Throws<ArgumentException>(() => BancoTemporario.NovoMigrador(banco.Fabrica, [Antigo, terceiro]));
        Assert.Throws<ArgumentException>(() => BancoTemporario.NovoMigrador(banco.Fabrica, [Novo, Antigo]));
        Assert.Throws<ArgumentException>(() => BancoTemporario.NovoMigrador(banco.Fabrica, []));
    }

    [Fact]
    public void Scripts_embutidos_sao_contiguos_a_partir_de_1_e_a_migracao_1_tem_nome()
    {
        var scripts = ScriptsEmbutidos.Carregar();

        Assert.NotEmpty(scripts);
        Assert.Equal(Enumerable.Range(1, scripts.Count), scripts.Select(s => s.Versao));
        Assert.Equal("inicial", scripts[0].Nome);
    }

    [Fact]
    public void Migrar_reafirma_WAL_em_banco_proprio_que_voltou_para_delete()
    {
        using var banco = new BancoTemporario();
        var migrador = BancoTemporario.NovoMigrador(banco.Fabrica);
        migrador.Migrar();
        using (var c = banco.Abrir())
        {
            c.Executar("PRAGMA journal_mode = DELETE"); // como fica uma copia feita por VACUUM INTO
        }

        migrador.Migrar();

        using var depois = banco.Abrir();
        Assert.Equal("wal", depois.Escalar<string>("PRAGMA journal_mode"));
    }
}
