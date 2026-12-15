using System.Text.RegularExpressions;
using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>A conferencia de ida e volta: tudo o que o plano de testes (8.5, linha 7) pede de um pacote, lido de forma independente.</summary>
internal static partial class ConferenciaDoPacote
{
    [GeneratedRegex(@"^ALEXANDRIA-\d{4}-\d{2}-\d{2}-\d{4}(-\d+)?\.alexandria-backup$")]
    private static partial Regex PadraoDoNome();

    public static bool NomeSegueOPadrao(string nomeDoArquivo) => PadraoDoNome().IsMatch(nomeDoArquivo);

    /// <summary>
    /// Confere o pacote contra o banco VIVO (que nao pode ter mudado desde o backup) e contra os arquivos do disco.
    /// <paramref name="ausentesEsperados"/>: caminhos relativos de livros cujo PDF nao existe mais no disco.
    /// </summary>
    public static void ConferirContraOBancoVivo(
        AmbienteDeBackup ambiente, InfoBackup info, string pastaDeTrabalho, IReadOnlyCollection<string>? ausentesEsperados = null) =>
        ConferirContraOBancoVivo(
            ambiente.Biblioteca.Fabrica.CaminhoDoBanco, ambiente.Biblioteca.Armazenamento, ambiente.Destino, ambiente.Pastas.Temporaria,
            info, pastaDeTrabalho, ausentesEsperados);

    public static void ConferirContraOBancoVivo(
        string bancoVivo, Alexandria.Application.Armazenamento.IArmazenamentoArquivos armazenamento, string destino, string tempDoApp,
        InfoBackup info, string pastaDeTrabalho, IReadOnlyCollection<string>? ausentesEsperados = null)
    {
        ausentesEsperados ??= [];
        Assert.True(File.Exists(info.CaminhoDoArquivo));
        Assert.True(NomeSegueOPadrao(Path.GetFileName(info.CaminhoDoArquivo)), Path.GetFileName(info.CaminhoDoArquivo));
        Assert.Equal(destino, Path.GetDirectoryName(info.CaminhoDoArquivo));

        using var pacote = new PacoteLidoDeFormaIndependente(info.CaminhoDoArquivo);
        using var vivo = PacoteLidoDeFormaIndependente.AbrirPuro(bancoVivo, somenteLeitura: true);

        // 1. Somente o que deve estar la: manifesto, banco e PDFs conhecidos pelo banco. Nada de wal/shm/config/log/cache/orfao.
        var relativos = Colunas(vivo, "SELECT rel_path FROM book_file ORDER BY rel_path");
        var pdfsEsperados = relativos.Except(ausentesEsperados, StringComparer.Ordinal).ToList();
        var esperados = new[] { "manifesto.json", "alexandria.db" }.Concat(pdfsEsperados).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(esperados, pacote.Nomes.Order(StringComparer.Ordinal).ToList());
        Assert.Equal(pacote.Nomes.Count, pacote.Nomes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain(pacote.Nomes, n => Regex.IsMatch(n, @"(?i)(-wal|-shm|\.log$|config|\.tmp|cache|migracoes|webview2|orfao|journal)"));

        // 2. Manifesto bate com o conteudo (tamanho e SHA-256 de cada entrada) e nao descreve o que nao esta no ZIP.
        var raiz = pacote.Manifesto.RootElement;
        Assert.Equal(1, raiz.GetProperty("formato").GetInt32());
        Assert.Equal(AmbienteDeBackup.VersaoDoApp, raiz.GetProperty("versaoApp").GetString());
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", raiz.GetProperty("criadoEm").GetString()!);
        Assert.Equal(info.CriadoEm.UtcDateTime, DateTimeOffset.Parse(raiz.GetProperty("criadoEm").GetString()!, System.Globalization.CultureInfo.InvariantCulture).UtcDateTime);
        var arquivos = raiz.GetProperty("arquivos").EnumerateArray().ToList();
        Assert.Equal(
            pacote.Nomes.Where(n => n != "manifesto.json").Order(StringComparer.Ordinal),
            arquivos.Select(a => a.GetProperty("caminho").GetString()!).Order(StringComparer.Ordinal));
        foreach (var arquivo in arquivos)
        {
            var nome = arquivo.GetProperty("caminho").GetString()!;
            Assert.Equal(pacote.Entrada(nome).Length, arquivo.GetProperty("tamanho").GetInt64());
            Assert.Equal(pacote.Sha256(nome), arquivo.GetProperty("sha256").GetString());
        }

        Assert.Equal(ausentesEsperados.Order(StringComparer.Ordinal), raiz.GetProperty("ausentes").EnumerateArray().Select(a => a.GetString()!).Order(StringComparer.Ordinal));
        Assert.Equal(ausentesEsperados.Order(StringComparer.Ordinal), info.Ausentes.Order(StringComparer.Ordinal));

        // 3. Cada PDF do pacote e igual, byte a byte (SHA-256), ao do disco e ao que o banco registrou.
        foreach (var rel in pdfsEsperados)
        {
            var noBanco = Colunas(vivo, $"SELECT sha256 FROM book_file WHERE rel_path = '{rel}'").Single();
            var noDisco = AmbienteDeBackup.Sha256DoArquivo(armazenamento.ResolverCaminho(rel).Valor);
            Assert.Equal(noBanco, noDisco);
            Assert.Equal(noBanco, pacote.Sha256(rel));
        }

        // 4. O banco do pacote: abre, integro, chaves ok, FTS consistente, esquema atual, identidade, contagens e conteudo iguais ao vivo.
        var arquivoDoBanco = pacote.ExtrairBanco(pastaDeTrabalho);
        using var copia = PacoteLidoDeFormaIndependente.AbrirPuro(arquivoDoBanco);
        Assert.Equal("ok", Colunas(copia, "PRAGMA integrity_check").Single());
        Assert.Empty(Colunas(copia, "PRAGMA foreign_key_check"));
        Assert.Equal(0x414C4558, PacoteLidoDeFormaIndependente.Escalar(copia, "PRAGMA application_id"));
        var versaoViva = PacoteLidoDeFormaIndependente.Escalar(vivo, "PRAGMA user_version");
        Assert.Equal(versaoViva, PacoteLidoDeFormaIndependente.Escalar(copia, "PRAGMA user_version"));
        Assert.Equal(ScriptsEmbutidos.Carregar().Count, versaoViva);
        Assert.Equal(versaoViva, raiz.GetProperty("versaoEsquema").GetInt64());
        Assert.Equal(versaoViva, info.VersaoDoEsquema);
        PacoteLidoDeFormaIndependente.Escalar(copia, "INSERT INTO document_page_fts (document_page_fts, rank) VALUES ('integrity-check', 1); SELECT 1");
        Assert.Equal(
            PacoteLidoDeFormaIndependente.Escalar(vivo, "SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'capitu'"),
            PacoteLidoDeFormaIndependente.Escalar(copia, "SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'capitu'"));
        Assert.Equal(Colunas(vivo, "SELECT name FROM sqlite_master ORDER BY name"), Colunas(copia, "SELECT name FROM sqlite_master ORDER BY name"));

        var contagens = raiz.GetProperty("contagens");
        foreach (var (campo, tabela) in new[] { ("livros", "book"), ("marcadores", "bookmark"), ("destaques", "highlight"), ("notas", "note") })
        {
            var vivas = PacoteLidoDeFormaIndependente.Escalar(vivo, $"SELECT count(*) FROM {tabela}");
            Assert.Equal(vivas, PacoteLidoDeFormaIndependente.Escalar(copia, $"SELECT count(*) FROM {tabela}"));
            Assert.Equal(vivas, contagens.GetProperty(campo).GetInt64());
        }

        Assert.Equal(PacoteLidoDeFormaIndependente.Escalar(vivo, "SELECT count(*) FROM book"), info.Contagens.Livros);
        Assert.Equal(PacoteLidoDeFormaIndependente.Escalar(vivo, "SELECT count(*) FROM highlight"), info.Contagens.Destaques);
        foreach (var tabela in PacoteLidoDeFormaIndependente.TabelasDeDados)
        {
            Assert.Equal(PacoteLidoDeFormaIndependente.Despejar(vivo, tabela), PacoteLidoDeFormaIndependente.Despejar(copia, tabela));
        }

        // 5. Sem sobras na pasta de destino nem no temp do app.
        Assert.DoesNotContain(Directory.GetFileSystemEntries(destino), e => e.EndsWith(".tmp", StringComparison.Ordinal) || e.EndsWith(".partial", StringComparison.Ordinal));
        Assert.Empty(Directory.GetFileSystemEntries(tempDoApp));
    }

    private static List<string> Colunas(Microsoft.Data.Sqlite.SqliteConnection c, string sql)
    {
        using var comando = c.CreateCommand();
        comando.CommandText = sql;
        using var leitor = comando.ExecuteReader();
        var r = new List<string>();
        while (leitor.Read())
        {
            r.Add(Convert.ToString(leitor.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return r;
    }
}
