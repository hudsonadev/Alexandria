using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests;

/// <summary>
/// Copia de seguranca anterior a migracao (DATA-MODEL 5.3, E7-5 Q-10 c). So existe a migracao 1 de verdade; os testes usam scripts
/// sinteticos (v1 -&gt; v2) em banco temporario, como os do MigradorDeBanco.
/// </summary>
public sealed class CopiaPreMigracaoTests
{
    private static readonly ScriptDeMigracao Antigo = new(1, "antigo", "CREATE TABLE livro_antigo (id INTEGER PRIMARY KEY, titulo TEXT NOT NULL);");
    private static readonly ScriptDeMigracao Novo = new(2, "nova_coluna", "ALTER TABLE livro_antigo ADD COLUMN autor TEXT NOT NULL DEFAULT 'desconhecido';");
    private static readonly ScriptDeMigracao Defeituoso = new(
        2, "defeituosa", "ALTER TABLE livro_antigo ADD COLUMN autor TEXT; INSERT INTO tabela_que_nao_existe VALUES (1);");

    private static readonly DateTimeOffset Agora = new(2026, 12, 13, 10, 15, 0, TimeSpan.Zero);
    private const string NomeEsperado = "pre-migration-v1-to-v2-20261213T101500Z.db";

    private sealed class Relogio(DateTimeOffset agora) : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = agora;

        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private static string PastaDeCopias(BancoTemporario banco) => Path.Combine(Path.GetDirectoryName(banco.Caminho)!, "migracoes");

    private static CopiaPreMigracao NovaCopia(BancoTemporario banco, TimeProvider? relogio = null, OpcoesDaCopiaPreMigracao? opcoes = null) =>
        new(PastaDeCopias(banco), relogio ?? new Relogio(Agora), opcoes);

    private static MigradorDeBanco Migrador(BancoTemporario banco, IReadOnlyList<ScriptDeMigracao> scripts, CopiaPreMigracao? copia) =>
        new(banco.Fabrica, scripts, TimeProvider.System, "teste", copia);

    /// <summary>Banco na versao 1 com dois livros, ja migrado sem copia (o estado "instalado antes").</summary>
    private static BancoTemporario BancoNaVersao1()
    {
        var banco = new BancoTemporario();
        Migrador(banco, [Antigo], copia: null).Migrar();
        using var c = banco.Abrir();
        c.Executar("INSERT INTO livro_antigo (titulo) VALUES ('Dom Casmurro'), ('Meditacoes')");
        return banco;
    }

    private static string[] Arquivos(BancoTemporario banco) =>
        Directory.Exists(PastaDeCopias(banco))
            ? [.. Directory.GetFiles(PastaDeCopias(banco)).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)]
            : [];

    private static void SemearCopia(BancoTemporario banco, string nome)
    {
        Directory.CreateDirectory(PastaDeCopias(banco));
        File.WriteAllText(Path.Combine(PastaDeCopias(banco), nome), "copia antiga de teste");
    }

    // ------------------------------------------------------------------------------------------ feliz

    [Fact]
    public void Copia_e_feita_e_verificada_antes_de_migrar_com_nome_do_DATA_MODEL()
    {
        using var banco = BancoNaVersao1();

        var resultado = Migrador(banco, [Antigo, Novo], NovaCopia(banco)).Migrar();

        Assert.Equal(1, resultado.VersaoAnterior);
        Assert.Equal(2, resultado.VersaoAtual);
        Assert.Equal([NomeEsperado], Arquivos(banco)); // so a copia final: nenhum .partial, nada mais

        // A copia e o banco COMO ESTAVA: versao 1, identidade, dados, sem a coluna nova.
        var copia = Path.Combine(PastaDeCopias(banco), NomeEsperado);
        using var c = new SqliteConnection($"Data Source={copia};Mode=ReadOnly;Pooling=False");
        c.Open();
        Assert.Equal(1, c.Escalar<long>("PRAGMA user_version"));
        Assert.Equal(0x414C4558, c.Escalar<long>("PRAGMA application_id"));
        Assert.Equal(2, c.Escalar<long>("SELECT count(*) FROM livro_antigo"));
        Assert.DoesNotContain("autor", c.Colunas("SELECT name FROM pragma_table_info('livro_antigo')"));
        Assert.Empty(VerificadorDeBanco.QuickCheck(c));

        // E o banco em uso foi migrado.
        using var depois = banco.Abrir();
        Assert.Equal(2, depois.Escalar<long>("PRAGMA user_version"));
        Assert.Contains("autor", depois.Colunas("SELECT name FROM pragma_table_info('livro_antigo')"));
    }

    [Fact]
    public void Banco_real_com_texto_indexado_gera_copia_integra()
    {
        using var banco = new BancoTemporario();
        var real = ScriptsEmbutidos.Carregar();
        Migrador(banco, real, copia: null).Migrar();
        using (var c = banco.Abrir())
        {
            var livro = Semente.Livro(c);
            Semente.Pagina(c, Semente.Arquivo(c, livro), 1, "texto da pagina");
        }

        var proxima = new ScriptDeMigracao(real.Count + 1, "extra", "CREATE TABLE extra (id INTEGER PRIMARY KEY);");
        Migrador(banco, [.. real, proxima], NovaCopia(banco)).Migrar();

        var copia = Assert.Single(Directory.GetFiles(PastaDeCopias(banco)));
        Assert.Matches($@"pre-migration-v{real.Count}-to-v{real.Count + 1}-\d{{8}}T\d{{6}}Z\.db$", copia);
        using var c2 = new SqliteConnection($"Data Source={copia};Mode=ReadOnly;Pooling=False");
        c2.Open();
        Assert.Empty(VerificadorDeBanco.IntegridadeCompleta(c2));
        Assert.Equal(1, c2.Escalar<long>("SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'pagina'"));
        Assert.Equal(real.Count, c2.Escalar<long>("PRAGMA user_version"));
    }

    [Fact]
    public void Banco_novo_nao_gera_copia_nem_cria_a_pasta()
    {
        using var banco = new BancoTemporario();

        var resultado = Migrador(banco, [Antigo, Novo], NovaCopia(banco)).Migrar();

        Assert.True(resultado.BancoCriado);
        Assert.False(Directory.Exists(PastaDeCopias(banco)));
    }

    [Fact]
    public void Banco_ja_na_versao_atual_nao_gera_copia()
    {
        using var banco = BancoNaVersao1();

        Migrador(banco, [Antigo], NovaCopia(banco)).Migrar();

        Assert.False(Directory.Exists(PastaDeCopias(banco)));
    }

    [Fact]
    public void Migrador_sem_copia_configurada_nao_copia_nada()
    {
        using var banco = BancoNaVersao1();

        Migrador(banco, [Antigo, Novo], copia: null).Migrar();

        Assert.False(Directory.Exists(PastaDeCopias(banco)));
    }

    [Fact]
    public void Duas_migracoes_pendentes_geram_uma_copia_de_v1_para_o_alvo()
    {
        using var banco = BancoNaVersao1();
        var v3 = new ScriptDeMigracao(3, "outra", "CREATE TABLE outra (id INTEGER PRIMARY KEY);");

        Migrador(banco, [Antigo, Novo, v3], NovaCopia(banco)).Migrar();

        Assert.Equal(["pre-migration-v1-to-v3-20261213T101500Z.db"], Arquivos(banco));
    }

    // ------------------------------------------------------------------------------------------ falha da migracao

    [Fact]
    public void Migracao_que_falha_deixa_o_banco_igual_e_a_copia_presente()
    {
        using var banco = BancoNaVersao1();

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => Migrador(banco, [Antigo, Defeituoso], NovaCopia(banco)).Migrar());

        Assert.Equal(MotivoFalhaMigracao.ScriptFalhou, erro.Motivo);
        using (var c = banco.Abrir())
        {
            Assert.Equal(1, c.Escalar<long>("PRAGMA user_version"));
            Assert.Equal(2, c.Escalar<long>("SELECT count(*) FROM livro_antigo"));
            Assert.DoesNotContain("autor", c.Colunas("SELECT name FROM pragma_table_info('livro_antigo')"));
        }

        Assert.Equal([NomeEsperado], Arquivos(banco)); // a copia permanece (DATA-MODEL 5.3 item 4)
        using var copia = new SqliteConnection($"Data Source={Path.Combine(PastaDeCopias(banco), NomeEsperado)};Mode=ReadOnly;Pooling=False");
        copia.Open();
        Assert.Equal(1, copia.Escalar<long>("PRAGMA user_version"));
    }

    [Fact]
    public void Migracao_que_falha_nao_apaga_nenhuma_copia_antiga_mesmo_com_limite_de_uma()
    {
        using var banco = BancoNaVersao1();
        SemearCopia(banco, "pre-migration-v0-to-v1-20200101T000000Z.db");
        SemearCopia(banco, "pre-migration-v0-to-v1-20200102T000000Z.db");
        var copia = NovaCopia(banco, opcoes: new OpcoesDaCopiaPreMigracao { Manter = 1 });

        Assert.Throws<FalhaDeMigracaoException>(() => Migrador(banco, [Antigo, Defeituoso], copia).Migrar());

        Assert.Equal(
            [
                "pre-migration-v0-to-v1-20200101T000000Z.db",
                "pre-migration-v0-to-v1-20200102T000000Z.db",
                NomeEsperado,
            ],
            Arquivos(banco));
    }

    // ------------------------------------------------------------------------------------------ falha da copia

    [Fact]
    public void Copia_que_nao_pode_ser_feita_impede_a_migracao_e_deixa_o_user_version_intocado()
    {
        using var banco = BancoNaVersao1();
        File.WriteAllText(PastaDeCopias(banco), "um arquivo no lugar da pasta"); // CreateDirectory falha: IOException de verdade

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => Migrador(banco, [Antigo, Novo], NovaCopia(banco)).Migrar());

        Assert.Equal(MotivoFalhaMigracao.CopiaPreMigracaoFalhou, erro.Motivo);
        AssertBancoNaVersao1(banco);
    }

    [Fact]
    public void Sem_espaco_livre_a_migracao_nao_acontece_e_nada_fica_na_pasta()
    {
        using var banco = BancoNaVersao1();
        var opcoes = new OpcoesDaCopiaPreMigracao { ConsultarEspacoLivre = _ => 0 };

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => Migrador(banco, [Antigo, Novo], NovaCopia(banco, opcoes: opcoes)).Migrar());

        Assert.Equal(MotivoFalhaMigracao.CopiaPreMigracaoFalhou, erro.Motivo);
        Assert.Empty(Arquivos(banco));
        AssertBancoNaVersao1(banco);
    }

    [Fact]
    public void O_espaco_necessario_e_o_tamanho_do_banco_mais_a_margem()
    {
        using var banco = BancoNaVersao1();
        var tamanho = new FileInfo(banco.Caminho).Length;
        var wal = File.Exists(banco.Caminho + "-wal") ? new FileInfo(banco.Caminho + "-wal").Length : 0;
        string? pastaConsultada = null;
        var opcoes = new OpcoesDaCopiaPreMigracao
        {
            MargemDeEspacoEmBytes = 1000,
            ConsultarEspacoLivre = pasta =>
            {
                pastaConsultada = pasta;
                return tamanho + wal + 999;
            },
        };

        Assert.Throws<FalhaDeMigracaoException>(() => Migrador(banco, [Antigo, Novo], NovaCopia(banco, opcoes: opcoes)).Migrar());
        Assert.Equal(PastaDeCopias(banco), pastaConsultada);

        var suficiente = new OpcoesDaCopiaPreMigracao { MargemDeEspacoEmBytes = 1000, ConsultarEspacoLivre = _ => tamanho + wal + 1000 };
        Migrador(banco, [Antigo, Novo], NovaCopia(banco, opcoes: suficiente)).Migrar();
        Assert.Equal([NomeEsperado], Arquivos(banco));
    }

    [Fact]
    public void Espaco_desconhecido_nao_recusa_a_copia()
    {
        using var banco = BancoNaVersao1();
        var opcoes = new OpcoesDaCopiaPreMigracao { ConsultarEspacoLivre = _ => null };

        Migrador(banco, [Antigo, Novo], NovaCopia(banco, opcoes: opcoes)).Migrar();

        Assert.Equal([NomeEsperado], Arquivos(banco));
    }

    [Theory]
    [InlineData("truncada")]
    [InlineData("lixo")]
    [InlineData("outra_versao")]
    public void Copia_que_nao_passa_na_verificacao_impede_a_migracao_e_nao_deixa_partial(string defeito)
    {
        using var banco = BancoNaVersao1();
        var opcoes = new OpcoesDaCopiaPreMigracao
        {
            AposCopiar = parcial =>
            {
                switch (defeito)
                {
                    case "truncada":
                        File.WriteAllBytes(parcial, File.ReadAllBytes(parcial)[..100]);
                        break;
                    case "lixo":
                        File.WriteAllText(parcial, new string('x', 5000));
                        break;
                    default:
                        using (var c = new SqliteConnection($"Data Source={parcial};Pooling=False"))
                        {
                            c.Open();
                            c.Executar("PRAGMA user_version = 7");
                        }

                        break;
                }
            },
        };

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => Migrador(banco, [Antigo, Novo], NovaCopia(banco, opcoes: opcoes)).Migrar());

        Assert.Equal(MotivoFalhaMigracao.CopiaPreMigracaoFalhou, erro.Motivo); // nao herda "banco danificado" nem "banco alheio"
        Assert.Empty(Arquivos(banco)); // nem .partial, nem copia ruim com nome final
        AssertBancoNaVersao1(banco);
    }

    [Fact]
    public void Copia_falha_nao_toca_nas_copias_antigas()
    {
        using var banco = BancoNaVersao1();
        SemearCopia(banco, "pre-migration-v0-to-v1-20200101T000000Z.db");
        var opcoes = new OpcoesDaCopiaPreMigracao { ConsultarEspacoLivre = _ => 0 };

        Assert.Throws<FalhaDeMigracaoException>(() => Migrador(banco, [Antigo, Novo], NovaCopia(banco, opcoes: opcoes)).Migrar());

        Assert.Equal(["pre-migration-v0-to-v1-20200101T000000Z.db"], Arquivos(banco));
    }

    private static void AssertBancoNaVersao1(BancoTemporario banco)
    {
        using var c = banco.Abrir();
        Assert.Equal(1, c.Escalar<long>("PRAGMA user_version"));
        Assert.Equal(1, c.Escalar<long>("SELECT count(*) FROM schema_migration"));
        Assert.Equal(2, c.Escalar<long>("SELECT count(*) FROM livro_antigo"));
        Assert.DoesNotContain("autor", c.Colunas("SELECT name FROM pragma_table_info('livro_antigo')"));
    }

    // ------------------------------------------------------------------------------------------ retencao

    [Fact]
    public void Depois_do_sucesso_ficam_as_tres_mais_recentes_e_so_as_do_padrao_sao_podadas()
    {
        using var banco = BancoNaVersao1();
        SemearCopia(banco, "pre-migration-v0-to-v1-20200101T000000Z.db");
        SemearCopia(banco, "pre-migration-v0-to-v1-20200102T000000Z.db");
        SemearCopia(banco, "pre-migration-v0-to-v1-20200103T000000Z.db");
        SemearCopia(banco, "pre-migration-v0-to-v1-20200104T000000Z.db");
        SemearCopia(banco, "pre-migration-v0-to-v1-20200104T000000Z-2.db");
        SemearCopia(banco, "anotacao-do-usuario.db");
        SemearCopia(banco, "pre-migration-sem-padrao.db");
        SemearCopia(banco, "pre-migration-v0-to-v1-20200101T000000Z.txt");

        Migrador(banco, [Antigo, Novo], NovaCopia(banco)).Migrar();

        Assert.Equal(
            [
                "anotacao-do-usuario.db", // fora do padrao: nunca tocado
                "pre-migration-sem-padrao.db",
                "pre-migration-v0-to-v1-20200101T000000Z.txt",
                "pre-migration-v0-to-v1-20200104T000000Z-2.db", // as 2 mais recentes das antigas + a desta migracao = 3
                "pre-migration-v0-to-v1-20200104T000000Z.db",
                NomeEsperado,
            ],
            Arquivos(banco));
    }

    [Fact]
    public void A_ordem_da_retencao_e_pela_data_do_nome_e_a_copia_desta_migracao_nunca_e_apagada()
    {
        using var banco = BancoNaVersao1();
        // Todas MAIS NOVAS que o relogio desta migracao (relogio atrasado): a copia nova nao pode ser a vitima.
        SemearCopia(banco, "pre-migration-v1-to-v2-20300101T000000Z.db");
        SemearCopia(banco, "pre-migration-v1-to-v2-20300102T000000Z.db");
        SemearCopia(banco, "pre-migration-v1-to-v2-20300103T000000Z.db");
        var copia = NovaCopia(banco);

        Migrador(banco, [Antigo, Novo], copia).Migrar();

        Assert.Contains(NomeEsperado, Arquivos(banco));
        Assert.Equal(3, Arquivos(banco).Length);
    }

    [Fact]
    public void Retencao_com_limite_de_um_mantem_so_a_copia_desta_migracao()
    {
        using var banco = BancoNaVersao1();
        SemearCopia(banco, "pre-migration-v0-to-v1-20200101T000000Z.db");
        SemearCopia(banco, "pre-migration-v0-to-v1-20200102T000000Z.db");

        Migrador(banco, [Antigo, Novo], NovaCopia(banco, opcoes: new OpcoesDaCopiaPreMigracao { Manter = 1 })).Migrar();

        Assert.Equal([NomeEsperado], Arquivos(banco));
    }

    [Fact]
    public void Copia_antiga_que_nao_pode_ser_apagada_nao_derruba_a_migracao()
    {
        using var banco = BancoNaVersao1();
        SemearCopia(banco, "pre-migration-v0-to-v1-20200101T000000Z.db");
        var presa = Path.Combine(PastaDeCopias(banco), "pre-migration-v0-to-v1-20200101T000000Z.db");
        using var segurando = new FileStream(presa, FileMode.Open, FileAccess.Read, FileShare.None);

        var resultado = Migrador(banco, [Antigo, Novo], NovaCopia(banco, opcoes: new OpcoesDaCopiaPreMigracao { Manter = 1 })).Migrar();

        Assert.Equal(2, resultado.VersaoAtual);
        Assert.Contains(NomeEsperado, Arquivos(banco)); // a antiga fica para a proxima vez
    }

    // ------------------------------------------------------------------------------------------ nome e .partial

    [Fact]
    public void No_mesmo_segundo_o_nome_ganha_sufixo_e_nada_e_sobrescrito()
    {
        using var banco = BancoNaVersao1();
        var relogio = new Relogio(Agora);
        var falha = () => Migrador(banco, [Antigo, Defeituoso], NovaCopia(banco, relogio)).Migrar();

        Assert.Throws<FalhaDeMigracaoException>(falha);
        Assert.Throws<FalhaDeMigracaoException>(falha);

        Assert.Equal(
            ["pre-migration-v1-to-v2-20261213T101500Z-2.db", NomeEsperado],
            Arquivos(banco));
    }

    [Fact]
    public void O_timestamp_e_UTC_mesmo_com_relogio_em_outro_fuso()
    {
        using var banco = BancoNaVersao1();
        var relogio = new Relogio(new DateTimeOffset(2026, 12, 13, 23, 59, 59, TimeSpan.FromHours(-3)));

        Migrador(banco, [Antigo, Novo], NovaCopia(banco, relogio)).Migrar();

        Assert.Equal(["pre-migration-v1-to-v2-20261214T025959Z.db"], Arquivos(banco));
    }

    [Fact]
    public void Partial_orfao_de_execucao_morta_e_removido_e_so_o_do_padrao()
    {
        using var banco = BancoNaVersao1();
        SemearCopia(banco, "pre-migration-v1-to-v2-20200101T000000Z.db.partial");
        SemearCopia(banco, "meu-arquivo.partial");

        Migrador(banco, [Antigo, Novo], NovaCopia(banco)).Migrar();

        Assert.Equal(["meu-arquivo.partial", NomeEsperado], Arquivos(banco));
    }
}
