using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// Leitor do pacote que NAO usa codigo de producao: so System.IO.Compression, System.Text.Json, SHA-256 do .NET e o provedor SQLite.
/// Serve de segunda opiniao para tudo o que o <c>CriarBackup</c> afirma.
/// </summary>
internal sealed class PacoteLidoDeFormaIndependente : IDisposable
{
    private readonly ZipArchive _zip;

    public PacoteLidoDeFormaIndependente(string caminho)
    {
        Caminho = caminho;
        _zip = ZipFile.OpenRead(caminho);
        Nomes = _zip.Entries.Select(e => e.FullName).ToList();
        using var fluxo = _zip.GetEntry("manifesto.json")!.Open();
        Manifesto = JsonDocument.Parse(fluxo);
    }

    public string Caminho { get; }

    public IReadOnlyList<string> Nomes { get; }

    public JsonDocument Manifesto { get; }

    public ZipArchiveEntry Entrada(string nome) => _zip.GetEntry(nome) ?? throw new InvalidOperationException($"Sem a entrada {nome}.");

    public string Sha256(string nome)
    {
        using var fluxo = Entrada(nome).Open();
        return Convert.ToHexStringLower(SHA256.HashData(fluxo));
    }

    public string ExtrairBanco(string pasta)
    {
        Directory.CreateDirectory(pasta);
        var destino = Path.Combine(pasta, "extraido.db");
        Entrada("alexandria.db").ExtractToFile(destino, overwrite: false);
        return destino;
    }

    public void Dispose()
    {
        Manifesto.Dispose();
        _zip.Dispose();
    }

    // ------------------------------------------------------------------------------------ conferencias

    public static readonly string[] TabelasDeDados =
        ["book", "book_file", "reading_progress", "bookmark", "highlight", "note", "document_page", "schema_migration"];

    public static SqliteConnection AbrirPuro(string arquivo, bool somenteLeitura = false) =>
        AbrirEIniciar(new SqliteConnectionStringBuilder
        {
            DataSource = arquivo,
            Mode = somenteLeitura ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite,
            Pooling = false,
        }.ToString());

    private static SqliteConnection AbrirEIniciar(string conexao)
    {
        var c = new SqliteConnection(conexao);
        c.Open();
        return c;
    }

    public static long Escalar(SqliteConnection c, string sql)
    {
        using var comando = c.CreateCommand();
        comando.CommandText = sql;
        return Convert.ToInt64(comando.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Todas as linhas de uma tabela, ordenadas, como texto: igualdade de conteudo sem depender do codigo do app.</summary>
    public static List<string> Despejar(SqliteConnection c, string tabela)
    {
        using var comando = c.CreateCommand();
        comando.CommandText = $"SELECT * FROM {tabela} ORDER BY 1, 2";
        using var leitor = comando.ExecuteReader();
        var linhas = new List<string>();
        while (leitor.Read())
        {
            linhas.Add(string.Join("|", Enumerable.Range(0, leitor.FieldCount).Select(i => leitor.IsDBNull(i) ? "<nulo>" : Convert.ToString(leitor.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return linhas;
    }
}
