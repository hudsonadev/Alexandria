using System.Text;
using Alexandria.Application.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>O que foi gravado como dependente de um livro, para conferir que a remocao levou tudo.</summary>
internal sealed record DependentesSemeados(int Destaques, int Notas, int Marcadores, int Paginas)
{
    public ContagemRemocao Contagem => new(Destaques, Notas, Marcadores);
}

/// <summary>
/// Livros de teste com arquivo gerenciado de verdade (staging, hash, confirmacao) e linhas nas tabelas dependentes. Nao usa o
/// extrator: serve aos testes que nao tratam de importacao.
/// </summary>
internal static class SementeDeBiblioteca
{
    public static async Task<Livro> SemearLivroAsync(this AmbienteDeImportacao ambiente, string titulo, string? autor = null, DateTimeOffset? em = null)
    {
        var instante = em ?? DateTimeOffset.UtcNow;
        var bytes = Encoding.ASCII.GetBytes($"%PDF-1.4\n% {Guid.NewGuid()}\n%%EOF\n");
        var staging = (await ambiente.Disco.CopiarAsync($"{Guid.NewGuid():N}.pdf", bytes)).Valor;
        var id = LivroId.Novo(instante);
        var relativo = (await ambiente.Armazenamento.ConfirmarAsync(staging, id, "arquivo.pdf", CancellationToken.None)).Valor;
        var livro = new Livro(
            id, titulo, autor, null, null, null, FonteDosMetadados.Pdf, relativo, "arquivo.pdf", bytes.Length, staging.Hash, 100,
            SituacaoTexto.NaoIndexado, 0, instante, null);
        await using var trabalho = await ambiente.Escrita.CriarAsync(CancellationToken.None);
        await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
        await trabalho.ConfirmarAsync(CancellationToken.None);
        return livro;
    }

    /// <summary>
    /// Destaques (o primeiro com nota ligada), notas soltas, marcadores, paginas indexadas (com o indice FTS) e a posicao de leitura.
    /// </summary>
    public static DependentesSemeados SemearDependentes(
        this AmbienteDeImportacao ambiente, Livro livro, int destaques = 3, int notasSoltas = 1, int marcadores = 2, int paginas = 3)
    {
        using var c = ambiente.AbrirBanco();
        var livroId = livro.Id.ToString();
        var arquivoId = c.Escalar<string>("SELECT id FROM book_file WHERE book_id = @b", ("@b", livroId))!;
        var notas = notasSoltas;
        for (var i = 0; i < destaques; i++)
        {
            var destaque = Semente.Destaque(c, livroId, pagina: 10 + i);
            if (i == 0)
            {
                Semente.Nota(c, livroId, pagina: 10, destaqueId: destaque);
                notas++;
            }
        }

        for (var i = 0; i < notasSoltas; i++)
        {
            Semente.Nota(c, livroId, pagina: 50 + i);
        }

        for (var i = 0; i < marcadores; i++)
        {
            Semente.Marcador(c, livroId, pagina: 20 + i);
        }

        for (var i = 1; i <= paginas; i++)
        {
            Semente.Pagina(c, arquivoId, i, $"capitu bentinho escobar pagina{i}");
        }

        c.Executar(
            "INSERT INTO reading_progress (book_id, page) VALUES (@b, 7)", ("@b", livroId));
        return new DependentesSemeados(destaques, notas, marcadores, paginas);
    }

    public static int Linhas(this AmbienteDeImportacao ambiente, string tabela, Livro livro)
    {
        using var c = ambiente.AbrirBanco();
        var livroId = livro.Id.ToString();
        var sql = tabela switch
        {
            "book" => "SELECT count(*) FROM book WHERE id = @b",
            "book_file" or "bookmark" or "highlight" or "note" or "reading_progress" => $"SELECT count(*) FROM {tabela} WHERE book_id = @b",
            "document_page" => "SELECT count(*) FROM document_page WHERE book_file_id IN (SELECT id FROM book_file WHERE book_id = @b)",
            _ => throw new ArgumentOutOfRangeException(nameof(tabela), tabela, null),
        };
        return c.Escalar<int>(sql, ("@b", livroId));
    }

    public static readonly string[] TabelasDoLivro = ["book", "book_file", "reading_progress", "bookmark", "highlight", "note", "document_page"];
}
