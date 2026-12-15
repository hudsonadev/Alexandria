using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// Unico ponto que abre conexoes com o banco. Aplica em TODA conexao os pragmas por conexao do DATA-MODEL 7.1
/// (foreign_keys e vital: sem ele a cascata nao ocorre, risco R2). O modo WAL e gravado no arquivo e fica
/// com o <see cref="MigradorDeBanco"/>, que so o aplica depois de confirmar que o banco e do ALEXANDRIA.
/// </summary>
public sealed class FabricaDeConexaoSqlite
{
    public const int TempoDeEsperaEmMilissegundos = 5000;

    private readonly string _stringDeConexao;
    private readonly int _tempoDeEsperaEmMilissegundos;

    /// <param name="tempoDeEsperaEmMilissegundos">So os testes mudam o padrao (5 s) para provar o tratamento de banco ocupado sem esperar.</param>
    public FabricaDeConexaoSqlite(string caminhoDoBanco, int tempoDeEsperaEmMilissegundos = TempoDeEsperaEmMilissegundos)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoDoBanco);
        ArgumentOutOfRangeException.ThrowIfLessThan(tempoDeEsperaEmMilissegundos, 1000);
        _tempoDeEsperaEmMilissegundos = tempoDeEsperaEmMilissegundos;
        CaminhoDoBanco = Path.GetFullPath(caminhoDoBanco);
        _stringDeConexao = new SqliteConnectionStringBuilder
        {
            DataSource = CaminhoDoBanco,
            Mode = SqliteOpenMode.ReadWriteCreate,
            // Sem pool: Dispose fecha o arquivo de fato (backup, restauracao e testes no Windows precisam disso).
            Pooling = false,
            // O Microsoft.Data.Sqlite espera pelo bloqueio conforme este tempo (30 s por padrao), nao pelo PRAGMA
            // busy_timeout: os dois ficam iguais (5 s) para a espera real ser a do DATA-MODEL 7.1.
            DefaultTimeout = tempoDeEsperaEmMilissegundos / 1000,
        }.ToString();
    }

    public string CaminhoDoBanco { get; }

    public SqliteConnection Abrir()
    {
        var conexao = new SqliteConnection(_stringDeConexao);
        try
        {
            conexao.Open();
            using var comando = conexao.CreateCommand();
            comando.CommandText =
                $"PRAGMA foreign_keys = ON; PRAGMA busy_timeout = {_tempoDeEsperaEmMilissegundos}; " +
                "PRAGMA synchronous = FULL; PRAGMA recursive_triggers = OFF;";
            comando.ExecuteNonQuery();
            return conexao;
        }
        catch
        {
            conexao.Dispose();
            throw;
        }
    }
}
