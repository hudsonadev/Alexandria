using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests;

/// <summary>Banco SQLite em arquivo temporario unico por teste (DATA-MODEL 9; nunca :memory:).</summary>
internal sealed class BancoTemporario : IDisposable
{
    private readonly string _pasta;

    public BancoTemporario()
    {
        _pasta = Path.Combine(Path.GetTempPath(), "alexandria-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_pasta);
        Caminho = Path.Combine(_pasta, "alexandria.db");
        Fabrica = new FabricaDeConexaoSqlite(Caminho);
    }

    public string Caminho { get; }

    public FabricaDeConexaoSqlite Fabrica { get; }

    public static MigradorDeBanco NovoMigrador(FabricaDeConexaoSqlite fabrica, IReadOnlyList<ScriptDeMigracao>? scripts = null) =>
        new(fabrica, scripts ?? ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste");

    /// <summary>Cria o banco com o esquema real (todas as migracoes embutidas).</summary>
    public static BancoTemporario Migrado()
    {
        var banco = new BancoTemporario();
        NovoMigrador(banco.Fabrica).Migrar();
        return banco;
    }

    public SqliteConnection Abrir() => Fabrica.Abrir();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        for (var tentativa = 0; tentativa < 5; tentativa++)
        {
            try
            {
                Directory.Delete(_pasta, recursive: true);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(50);
            }
        }
    }
}
