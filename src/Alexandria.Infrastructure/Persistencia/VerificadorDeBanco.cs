using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>Verificacoes de integridade (DATA-MODEL 7.6). Cada metodo devolve a lista de problemas; vazia = tudo certo.</summary>
public static class VerificadorDeBanco
{
    /// <summary>Verificacao barata para a inicializacao (PRAGMA quick_check).</summary>
    public static IReadOnlyList<string> QuickCheck(SqliteConnection conexao)
    {
        var linhas = Ler(conexao, "PRAGMA quick_check", leitor => leitor.GetString(0));
        return linhas is ["ok"] ? [] : linhas;
    }

    /// <summary>Verificacao completa (PRAGMA integrity_check) para a copia do backup: lista os problemas, no maximo 100 linhas.</summary>
    public static IReadOnlyList<string> IntegridadeCompleta(SqliteConnection conexao)
    {
        var linhas = Ler(conexao, "PRAGMA integrity_check", leitor => leitor.GetString(0));
        return linhas is ["ok"] ? [] : linhas;
    }

    /// <summary>PRAGMA foreign_key_check: linhas filhas sem pai ("tabela|rowid|tabela-pai").</summary>
    public static IReadOnlyList<string> ChavesEstrangeiras(SqliteConnection conexao) =>
        Ler(conexao, "PRAGMA foreign_key_check", leitor =>
            $"{leitor.GetString(0)}|{(leitor.IsDBNull(1) ? "-" : leitor.GetInt64(1))}|{leitor.GetString(2)}");

    /// <summary>FTS5 integrity-check: compara o indice invertido com document_page (erro se divergirem).</summary>
    public static IReadOnlyList<string> IndiceFts(SqliteConnection conexao)
    {
        try
        {
            using var comando = conexao.CreateCommand();
            comando.CommandText = "INSERT INTO document_page_fts (document_page_fts, rank) VALUES ('integrity-check', 1)";
            comando.ExecuteNonQuery();
            return [];
        }
        catch (SqliteException erro)
        {
            return [erro.Message];
        }
    }

    private static List<string> Ler(SqliteConnection conexao, string sql, Func<SqliteDataReader, string> linha)
    {
        using var comando = conexao.CreateCommand();
        comando.CommandText = sql;
        using var leitor = comando.ExecuteReader();
        var resultado = new List<string>();
        while (leitor.Read())
        {
            resultado.Add(linha(leitor));
        }

        return resultado;
    }
}
