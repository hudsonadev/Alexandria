namespace Alexandria.Infrastructure.Tests;

/// <summary>DATA-MODEL 9, T8 (RF-026, DEC-018 D1).</summary>
public sealed class EsquemaCascataTests : IDisposable
{
    private readonly BancoTemporario _banco = BancoTemporario.Migrado();

    public void Dispose() => _banco.Dispose();

    [Fact]
    public void Excluir_livro_apaga_tudo_que_depende_dele_inclusive_o_indice_FTS()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        var arquivo = Semente.Arquivo(c, livro);
        var destaque = Semente.Destaque(c, livro);
        Semente.Nota(c, livro, 10, destaque);
        Semente.Nota(c, livro, 12);
        Semente.Marcador(c, livro);
        Semente.Pagina(c, arquivo, 1, "alexandria biblioteca");
        Semente.Pagina(c, arquivo, 2, "outra pagina");
        c.Executar("INSERT INTO reading_progress (book_id, page) VALUES (@b, 5)", ("@b", livro));
        var sobrevivente = Semente.Livro(c, "Outro livro");
        var arquivoSobrevivente = Semente.Arquivo(c, sobrevivente);
        Semente.Pagina(c, arquivoSobrevivente, 1, "alexandria sobrevive");

        c.Executar("DELETE FROM book WHERE id = @b", ("@b", livro));

        foreach (var tabela in new[] { "highlight", "bookmark", "reading_progress" })
        {
            Assert.Equal(0, c.Escalar<long>($"SELECT count(*) FROM {tabela} WHERE book_id = @b", ("@b", livro)));
        }

        Assert.Equal(0, c.Escalar<long>("SELECT count(*) FROM note WHERE book_id = @b", ("@b", livro)));
        Assert.Equal(0, c.Escalar<long>("SELECT count(*) FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal(1, c.Escalar<long>("SELECT count(*) FROM document_page"));
        Assert.Equal(1, c.Escalar<long>("SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'alexandria'"));
        Assert.Equal(0, c.Escalar<long>("SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'biblioteca'"));
        Assert.Empty(Persistencia.VerificadorDeBanco.ChavesEstrangeiras(c));
        Assert.Empty(Persistencia.VerificadorDeBanco.IndiceFts(c));
    }

    [Fact]
    public void D1_excluir_destaque_com_nota_mantem_a_nota_como_nota_de_pagina_SET_NULL()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        var destaque = Semente.Destaque(c, livro, 10);
        var nota = Semente.Nota(c, livro, 10, destaque);

        c.Executar("DELETE FROM highlight WHERE id = @h", ("@h", destaque));

        Assert.Equal(1, c.Escalar<long>("SELECT count(*) FROM note WHERE id = @n", ("@n", nota)));
        Assert.Null(c.Escalar<string>("SELECT highlight_id FROM note WHERE id = @n", ("@n", nota)));
        Assert.Equal("corpo", c.Escalar<string>("SELECT body FROM note WHERE id = @n", ("@n", nota)));
        Assert.Equal(10, c.Escalar<long>("SELECT page FROM note WHERE id = @n", ("@n", nota)));
        Assert.Empty(Persistencia.VerificadorDeBanco.ChavesEstrangeiras(c));
    }

    [Fact]
    public void Excluir_nota_mantem_o_destaque()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        var destaque = Semente.Destaque(c, livro);
        var nota = Semente.Nota(c, livro, 10, destaque);

        c.Executar("DELETE FROM note WHERE id = @n", ("@n", nota));

        Assert.Equal(1, c.Escalar<long>("SELECT count(*) FROM highlight WHERE id = @h", ("@h", destaque)));
    }

    [Fact]
    public void Excluir_arquivo_do_livro_apaga_as_paginas_de_texto_e_limpa_o_FTS()
    {
        using var c = _banco.Abrir();
        var arquivo = Semente.Arquivo(c, Semente.Livro(c));
        Semente.Pagina(c, arquivo, 1, "texto indexado");

        c.Executar("DELETE FROM book_file WHERE id = @f", ("@f", arquivo));

        Assert.Equal(0, c.Escalar<long>("SELECT count(*) FROM document_page"));
        Assert.Equal(0, c.Escalar<long>("SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'indexado'"));
        Assert.Empty(Persistencia.VerificadorDeBanco.IndiceFts(c));
    }

    [Fact]
    public void Sem_foreign_keys_a_cascata_nao_ocorre_por_isso_o_abridor_precisa_ligar_R2()
    {
        using var c = _banco.Abrir();
        var livro = Semente.Livro(c);
        Semente.Marcador(c, livro);
        c.Executar("PRAGMA foreign_keys = OFF");

        c.Executar("DELETE FROM book WHERE id = @b", ("@b", livro));

        Assert.Equal(1, c.Escalar<long>("SELECT count(*) FROM bookmark")); // orfao silencioso
        Assert.NotEmpty(Persistencia.VerificadorDeBanco.ChavesEstrangeiras(c));
    }
}
