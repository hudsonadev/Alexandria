using Alexandria.Infrastructure.Persistencia;

namespace Alexandria.Infrastructure.Tests;

public sealed class VerificadorDeBancoTests : IDisposable
{
    private readonly BancoTemporario _banco = BancoTemporario.Migrado();

    public void Dispose() => _banco.Dispose();

    [Fact]
    public void Banco_recem_migrado_passa_em_quick_check_chaves_e_indice_FTS()
    {
        using var c = _banco.Abrir();
        var arquivo = Semente.Arquivo(c, Semente.Livro(c));
        Semente.Pagina(c, arquivo, 1, "texto");

        Assert.Empty(VerificadorDeBanco.QuickCheck(c));
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
        Assert.Empty(VerificadorDeBanco.IndiceFts(c));
    }

    [Fact]
    public void Chave_estrangeira_orfa_e_reportada()
    {
        using var c = _banco.Abrir();
        c.Executar("PRAGMA foreign_keys = OFF");
        c.Executar("INSERT INTO bookmark (id, book_id, page) VALUES (@id, @b, 1)", ("@id", Semente.NovoId()), ("@b", Semente.NovoId()));

        var problemas = VerificadorDeBanco.ChavesEstrangeiras(c);

        Assert.Single(problemas);
        Assert.Contains("bookmark", problemas[0]);
    }

    [Fact]
    public void Indice_FTS_divergente_do_conteudo_e_reportado()
    {
        using var c = _banco.Abrir();
        var arquivo = Semente.Arquivo(c, Semente.Livro(c));
        Semente.Pagina(c, arquivo, 1, "texto original");
        c.Executar("DROP TRIGGER trg_document_page_au");
        c.Executar("UPDATE document_page SET text_index = 'texto trocado sem avisar o indice'");

        Assert.NotEmpty(VerificadorDeBanco.IndiceFts(c));
    }

    [Fact]
    public void QuickCheck_detecta_arquivo_corrompido()
    {
        string caminho;
        using (var c = _banco.Abrir())
        {
            var arquivo = Semente.Arquivo(c, Semente.Livro(c));
            for (var i = 1; i <= 300; i++)
            {
                Semente.Pagina(c, arquivo, i, $"pagina numero {i} com algum texto para ocupar paginas do banco " + new string('x', 200));
            }

            c.Executar("PRAGMA wal_checkpoint(TRUNCATE)");
            caminho = _banco.Caminho;
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        using (var stream = new FileStream(caminho, FileMode.Open, FileAccess.ReadWrite))
        {
            stream.Seek(4096 * 6, SeekOrigin.Begin);
            stream.Write(new byte[4096]);
        }

        using var depois = _banco.Abrir();
        Assert.NotEmpty(VerificadorDeBanco.QuickCheck(depois));
    }
}
