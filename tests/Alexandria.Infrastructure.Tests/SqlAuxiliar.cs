using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests;

internal static class SqlAuxiliar
{
    public static int Executar(this SqliteConnection conexao, string sql, params (string Nome, object? Valor)[] parametros)
    {
        using var comando = Criar(conexao, sql, parametros);
        return comando.ExecuteNonQuery();
    }

    public static T? Escalar<T>(this SqliteConnection conexao, string sql, params (string Nome, object? Valor)[] parametros)
    {
        using var comando = Criar(conexao, sql, parametros);
        var valor = comando.ExecuteScalar();
        return valor is null or DBNull ? default : (T)Convert.ChangeType(valor, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    public static List<string> Colunas(this SqliteConnection conexao, string sql, params (string Nome, object? Valor)[] parametros)
    {
        using var comando = Criar(conexao, sql, parametros);
        using var leitor = comando.ExecuteReader();
        var resultado = new List<string>();
        while (leitor.Read())
        {
            resultado.Add(Convert.ToString(leitor.GetValue(0), System.Globalization.CultureInfo.InvariantCulture) ?? "");
        }

        return resultado;
    }

    /// <summary>Espera que o banco recuse a operacao por CHECK, UNIQUE, FK ou gatilho (SQLITE_CONSTRAINT = 19).</summary>
    public static void AssertViolacao(Action operacao)
    {
        var erro = Assert.Throws<SqliteException>(operacao);
        Assert.Equal(19, erro.SqliteErrorCode);
    }

    private static SqliteCommand Criar(SqliteConnection conexao, string sql, (string Nome, object? Valor)[] parametros)
    {
        var comando = conexao.CreateCommand();
        comando.CommandText = sql;
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor ?? DBNull.Value);
        }

        return comando;
    }
}
