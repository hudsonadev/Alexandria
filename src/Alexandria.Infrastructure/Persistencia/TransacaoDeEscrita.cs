using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// Transacao de escrita com BEGIN IMMEDIATE (DATA-MODEL 7.2: um BEGIN adiado que le e depois escreve falha na
/// hora com "database is locked"). Sem <see cref="Confirmar"/>, o Dispose desfaz tudo.
/// </summary>
public sealed class TransacaoDeEscrita : IDisposable
{
    private readonly SqliteConnection _conexao;
    private bool _encerrada;

    internal TransacaoDeEscrita(SqliteConnection conexao)
    {
        Executar(conexao, "BEGIN IMMEDIATE");
        _conexao = conexao;
    }

    public void Confirmar()
    {
        Executar(_conexao, "COMMIT");
        _encerrada = true;
    }

    public void Dispose()
    {
        if (_encerrada)
        {
            return;
        }

        _encerrada = true;
        try
        {
            Executar(_conexao, "ROLLBACK");
        }
        catch (SqliteException)
        {
            // O SQLite pode ja ter desfeito sozinho (ex.: disco cheio): nao ha mais transacao para desfazer.
        }
    }

    private static void Executar(SqliteConnection conexao, string sql)
    {
        using var comando = conexao.CreateCommand();
        comando.CommandText = sql;
        comando.ExecuteNonQuery();
    }
}

public static class ConexaoSqliteExtensoes
{
    public static TransacaoDeEscrita IniciarEscrita(this SqliteConnection conexao) => new(conexao);
}
