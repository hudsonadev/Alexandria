using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests;

/// <summary>Linhas validas minimas para os testes de esquema (SQL direto; ainda nao ha repositorios).</summary>
internal static class Semente
{
    public static string NovoId() => Guid.CreateVersion7().ToString("D");

    public static string Hash(char c = 'a') => new(c, 64);

    public static string Livro(SqliteConnection c, string titulo = "Meditacoes")
    {
        var id = NovoId();
        c.Executar(
            "INSERT INTO book (id, title, title_sort, search_key) VALUES (@id, @t, @s, @s)",
            ("@id", id), ("@t", titulo), ("@s", titulo.ToLowerInvariant()));
        return id;
    }

    public static string Arquivo(SqliteConnection c, string livroId, string? relPath = null, string? sha = null)
    {
        var id = NovoId();
        c.Executar(
            "INSERT INTO book_file (id, book_id, rel_path, original_filename, size_bytes, sha256, page_count, file_mtime_utc) " +
            "VALUES (@id, @b, @p, 'x.pdf', 1000, @h, 340, '2026-01-01T00:00:00.000Z')",
            ("@id", id), ("@b", livroId), ("@p", relPath ?? $"livros/{livroId}/x.pdf"), ("@h", sha ?? Hash()));
        return id;
    }

    public static string Destaque(SqliteConnection c, string livroId, int pagina = 10, string rects = "[[0.1,0.1,0.5,0.2]]")
    {
        var id = NovoId();
        c.Executar(
            "INSERT INTO highlight (id, book_id, page, rects, quote, anchor_file_hash) VALUES (@id, @b, @p, @r, 'trecho', @h)",
            ("@id", id), ("@b", livroId), ("@p", pagina), ("@r", rects), ("@h", Hash()));
        return id;
    }

    public static string Nota(SqliteConnection c, string livroId, int pagina = 10, string? destaqueId = null)
    {
        var id = NovoId();
        c.Executar(
            "INSERT INTO note (id, book_id, page, highlight_id, body) VALUES (@id, @b, @p, @h, 'corpo')",
            ("@id", id), ("@b", livroId), ("@p", pagina), ("@h", destaqueId));
        return id;
    }

    public static string Marcador(SqliteConnection c, string livroId, int pagina = 10)
    {
        var id = NovoId();
        c.Executar("INSERT INTO bookmark (id, book_id, page) VALUES (@id, @b, @p)", ("@id", id), ("@b", livroId), ("@p", pagina));
        return id;
    }

    public static long Pagina(SqliteConnection c, string arquivoId, int pagina, string texto)
    {
        c.Executar(
            "INSERT INTO document_page (book_file_id, page, text_index, char_count) VALUES (@f, @p, @t, length(@t))",
            ("@f", arquivoId), ("@p", pagina), ("@t", texto));
        return c.Escalar<long>("SELECT last_insert_rowid()");
    }
}
