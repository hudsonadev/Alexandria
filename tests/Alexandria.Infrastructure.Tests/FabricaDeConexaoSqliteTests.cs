using Alexandria.Infrastructure.Persistencia;

namespace Alexandria.Infrastructure.Tests;

public sealed class FabricaDeConexaoSqliteTests
{
    [Fact]
    public void Abrir_aplica_os_pragmas_por_conexao_do_DATA_MODEL()
    {
        using var banco = new BancoTemporario();
        using var conexao = banco.Abrir();

        Assert.Equal(1, conexao.Escalar<long>("PRAGMA foreign_keys"));
        Assert.Equal(5000, conexao.Escalar<long>("PRAGMA busy_timeout"));
        Assert.Equal(5, conexao.DefaultTimeout); // o que o provedor realmente espera
        Assert.Equal(2, conexao.Escalar<long>("PRAGMA synchronous")); // 2 = FULL
        Assert.Equal(0, conexao.Escalar<long>("PRAGMA recursive_triggers"));
    }

    [Fact]
    public void Cada_conexao_nova_recebe_foreign_keys_ligado_R2()
    {
        using var banco = BancoTemporario.Migrado();
        for (var i = 0; i < 3; i++)
        {
            using var conexao = banco.Abrir();
            Assert.Equal(1, conexao.Escalar<long>("PRAGMA foreign_keys"));
        }
    }

    [Fact]
    public void Abrir_nao_deixa_o_arquivo_travado_depois_do_Dispose()
    {
        using var banco = new BancoTemporario();
        banco.Abrir().Dispose();

        File.Move(banco.Caminho, banco.Caminho + ".movido"); // falharia no Windows se a conexao ficasse no pool
        Assert.True(File.Exists(banco.Caminho + ".movido"));
    }

    [Fact]
    public void Caminho_vazio_e_recusado()
    {
        Assert.Throws<ArgumentException>(() => new FabricaDeConexaoSqlite(" "));
    }

    [Fact]
    public void IniciarEscrita_usa_BEGIN_IMMEDIATE_e_o_segundo_escritor_falha_por_bloqueio_depois_de_esperar()
    {
        using var banco = BancoTemporario.Migrado();
        using var primeiro = banco.Abrir();
        using var segundo = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={banco.Caminho};Pooling=False;Default Timeout=1");
        segundo.Open();

        using var escrita = primeiro.IniciarEscrita();
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        var erro = Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => segundo.IniciarEscrita());
        Assert.Equal(5, erro.SqliteErrorCode); // SQLITE_BUSY
        Assert.InRange(relogio.Elapsed.TotalSeconds, 0, 4); // esperou, mas nao os 30 s padrao

        escrita.Confirmar();
        using var depois = segundo.IniciarEscrita();
        depois.Confirmar();
    }

    [Fact]
    public void Escrita_nao_confirmada_e_desfeita_no_Dispose()
    {
        using var banco = BancoTemporario.Migrado();
        using var conexao = banco.Abrir();

        using (conexao.IniciarEscrita())
        {
            Semente.Livro(conexao);
        }

        Assert.Equal(0, conexao.Escalar<long>("SELECT count(*) FROM book"));
    }
}
