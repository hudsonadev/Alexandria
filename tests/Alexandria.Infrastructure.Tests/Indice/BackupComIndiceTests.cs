using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Backup;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>E5-2: o indice de texto sobrevive ao ciclo backup -> preparo da restauracao. O VACUUM INTO preserva a tabela virtual FTS5 e os gatilhos.</summary>
public sealed class BackupComIndiceTests : IDisposable
{
    private readonly AmbienteDeBackup _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    [Fact]
    public async Task Banco_com_indice_vira_backup_e_o_banco_restaurado_tem_o_fts_integro_e_as_mesmas_buscas()
    {
        var importar = _ambiente.Biblioteca.ImportarComTexto();
        foreach (var nome in new[] { "quarenta-paginas.pdf", "texto-simples.pdf", "texto-variado.pdf" })
        {
            var fixture = Fixtures.PdfsSinteticos.Obter(nome);
            var caminho = _ambiente.Biblioteca.Disco.CriarOrigem(fixture.Nome, fixture.Bytes);
            Assert.True((await importar.ExecutarAsync(caminho, CancellationToken.None)).Sucesso);
        }

        var antes = LerEstado(_ambiente.Biblioteca.Fabrica);
        Assert.Equal(40 + 1 + 6, antes.Paginas);

        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Assert.True(backup.Sucesso, backup.Sucesso ? "" : backup.Erro.Mensagem);
        var preparo = await RestauracaoDeTeste.Preparar(_ambiente).ExecutarAsync(backup.Valor.CaminhoDoArquivo, null, CancellationToken.None);
        Assert.True(preparo.Sucesso, preparo.Sucesso ? "" : preparo.Erro.Mensagem);

        var bancoRestaurado = Path.Combine(preparo.Valor.PastaDeDados, "alexandria.db");
        using var s = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = bancoRestaurado, Pooling = false }.ToString());
        s.Open();
        Assert.Equal(3, s.Escalar<int>("SELECT count(*) FROM sqlite_master WHERE type = 'trigger' AND name LIKE 'trg_document_page_%'"));
        BibliotecaDeIndice.AssertIndiceIntegro(s);
        var depois = LerEstado(s);
        Assert.Equal(antes, depois);
        var arquivo = s.Colunas("SELECT id FROM book_file WHERE page_count = 40").Single();
        Assert.Equal([17], BibliotecaDeIndice.Buscar(s, arquivo, "termo17unico"));
        Assert.Equal(["completed", "completed", "completed"], s.Colunas("SELECT index_state FROM book_file ORDER BY created_at, id"));

        // E o indice restaurado continua vivo: escrever nele mantem o FTS em dia pelos gatilhos.
        s.Executar("DELETE FROM document_page WHERE book_file_id = @f", ("@f", arquivo));
        BibliotecaDeIndice.AssertIndiceIntegro(s);
        Assert.Empty(BibliotecaDeIndice.Buscar(s, arquivo, "termo17unico"));
    }

    private static Estado LerEstado(FabricaDeConexaoSqlite fabrica)
    {
        using var c = fabrica.Abrir();
        return LerEstado(c);
    }

    private static Estado LerEstado(SqliteConnection c) => new(
        c.Escalar<int>("SELECT count(*) FROM document_page"),
        c.Escalar<int>("SELECT count(*) FROM document_page_fts_docsize"),
        string.Join("|", c.Colunas("SELECT id || ':' || book_file_id || ':' || page || ':' || text_index FROM document_page ORDER BY id")),
        string.Join("|", c.Colunas("SELECT index_state || ':' || coalesce(pages_with_text, -1) || ':' || coalesce(normalizer_version, -1) FROM book_file ORDER BY id")));

    private sealed record Estado(int Paginas, int LinhasDoFts, string Texto, string Arquivos);
}
