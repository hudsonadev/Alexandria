using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>
/// E5-2: o indice de texto contra o SQLite real com o esquema real. A transacao e UMA por livro (BEGIN IMMEDIATE da unidade de trabalho); o que
/// nao foi confirmado nao existe. O FTS5 e mantido pelos gatilhos do esquema, e <c>integrity-check</c> prova que nunca divergiu.
/// </summary>
public sealed class IndiceDeTextoTests : IDisposable
{
    private readonly BibliotecaDeIndice _b = new();

    public void Dispose() => _b.Dispose();

    // ---------------------------------------------------------------- gravacao

    [Fact]
    public async Task Grava_as_paginas_normalizadas_sem_texto_bruto_e_o_estado_completo_do_arquivo()
    {
        var livro = await _b.SemearAsync(10);
        var paginas = new List<PaginaIndexada> { new(1, "Ação e coração"), new(4, "segunda página"), new(10, "fim") };

        var achou = await _b.IndexarAsync(livro, paginas, ResumoDoIndice.Lido(SituacaoTexto.Ok, 3, 0, "pdfium", "157.0.8100", 1, BibliotecaDeIndice.Agora.AddMinutes(5)));

        Assert.True(achou);
        using var c = _b.Abrir();
        var arquivo = _b.ArquivoDe(livro);
        Assert.Equal(["1", "4", "10"], c.Colunas("SELECT page FROM document_page WHERE book_file_id = @f ORDER BY page", ("@f", arquivo)));
        Assert.Equal(["Ação e coração", "segunda página", "fim"], _b.TextosDo(livro));
        Assert.Equal(["14", "14", "3"], c.Colunas("SELECT char_count FROM document_page WHERE book_file_id = @f ORDER BY page", ("@f", arquivo)));
        Assert.Equal(3, c.Escalar<int>("SELECT count(*) FROM document_page WHERE text_raw IS NULL AND label IS NULL AND status = 'ok'"));
        Assert.Equal("completed", c.Escalar<string>("SELECT index_state FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Null(c.Escalar<string>("SELECT index_error_code FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal(3, c.Escalar<int>("SELECT pages_with_text FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal(0, c.Escalar<int>("SELECT pages_failed FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal("pdfium", c.Escalar<string>("SELECT extractor FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal("157.0.8100", c.Escalar<string>("SELECT extractor_version FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal(1, c.Escalar<int>("SELECT normalizer_version FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal("2026-12-12T12:05:00.000Z", c.Escalar<string>("SELECT indexed_at FROM book_file WHERE id = @f", ("@f", arquivo)));
        _b.AssertIndiceIntegro();

        // O livro lido pelo catalogo ja reflete o estado, sem I/O alem do campo.
        var lido = await _b.Consultas.ObterAsync(livro.Id, CancellationToken.None);
        Assert.Equal(SituacaoTexto.Ok, lido!.SituacaoTexto);
        Assert.Equal(1, lido.VersaoIndice);
    }

    [Theory]
    [InlineData(SituacaoTexto.Ok, 5, 0, "completed", null)]
    [InlineData(SituacaoTexto.Parcial, 2, 0, "partial", null)] // pouco texto, sem erro
    [InlineData(SituacaoTexto.Parcial, 2, 1, "partial", "page_errors")]
    [InlineData(SituacaoTexto.SemCamadaDeTexto, 0, 0, "no_text", null)]
    [InlineData(SituacaoTexto.ExtracaoFalhou, 0, 3, "error", "page_errors")]
    public async Task Cada_situacao_do_texto_vira_o_estado_e_o_codigo_de_erro_do_modelo_de_dados(
        SituacaoTexto situacao, int comTexto, int falhas, string estado, string? codigo)
    {
        var livro = await _b.SemearAsync(10);
        var resumo = BibliotecaDeIndice.Lido(comTexto, falhas, situacao);

        await _b.IndexarAsync(livro, BibliotecaDeIndice.Paginas(comTexto), resumo);

        using var c = _b.Abrir();
        var arquivo = _b.ArquivoDe(livro);
        Assert.Equal(estado, c.Escalar<string>("SELECT index_state FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal(codigo, c.Escalar<string>("SELECT index_error_code FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal(falhas, c.Escalar<int>("SELECT pages_failed FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal(situacao, (await _b.Consultas.ObterAsync(livro.Id, CancellationToken.None))!.SituacaoTexto);
    }

    [Theory]
    [InlineData(CausaDoIndice.ExtratorCaiu, "extractor_crash")]
    [InlineData(CausaDoIndice.PdfComSenha, "password_protected")]
    [InlineData(CausaDoIndice.PdfDanificado, "damaged")]
    [InlineData(CausaDoIndice.NaoEPdf, "not_a_pdf")]
    [InlineData(CausaDoIndice.PdfVazio, "empty")]
    [InlineData(CausaDoIndice.Inesperada, "unexpected")]
    public async Task Falha_do_extrator_grava_o_codigo_da_causa_sem_contagens_nem_versoes_e_sem_paginas(CausaDoIndice causa, string codigo)
    {
        var livro = await _b.SemearAsync(10);
        await _b.IndexarAsync(livro, BibliotecaDeIndice.Paginas(4)); // havia um indice bom: a falha o substitui por NADA (o chamador decide se manter)

        await _b.IndexarAsync(livro, [], ResumoDoIndice.Falhou(causa, "extrator_caiu"));

        using var c = _b.Abrir();
        var arquivo = _b.ArquivoDe(livro);
        Assert.Equal("error", c.Escalar<string>("SELECT index_state FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal(codigo, c.Escalar<string>("SELECT index_error_code FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal("extrator_caiu", c.Escalar<string>("SELECT index_error_detail FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Null(c.Escalar<string>("SELECT pages_with_text FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Null(c.Escalar<string>("SELECT normalizer_version FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Null(c.Escalar<string>("SELECT indexed_at FROM book_file WHERE id = @f", ("@f", arquivo)));
        Assert.Equal(0, _b.TotalDePaginasGravadas());
        Assert.Equal(SituacaoTexto.ExtracaoFalhou, (await _b.Consultas.ObterAsync(livro.Id, CancellationToken.None))!.SituacaoTexto);
        _b.AssertIndiceIntegro();
    }

    [Fact]
    public async Task Livro_inexistente_devolve_false_e_nao_grava_nada()
    {
        var fantasma = _b.NovoLivro();

        var achou = await _b.IndexarAsync(fantasma, BibliotecaDeIndice.Paginas(2));

        Assert.False(achou);
        Assert.Equal(0, _b.TotalDePaginasGravadas());
    }

    // ---------------------------------------------------------------- substituicao

    [Fact]
    public async Task Reindexar_com_as_mesmas_paginas_e_idempotente_nao_duplica_e_o_fts_continua_integro()
    {
        var livro = await _b.SemearAsync(300);
        var paginas = BibliotecaDeIndice.Paginas(300);

        for (var i = 0; i < 3; i++)
        {
            await _b.IndexarAsync(livro, paginas);
        }

        Assert.Equal(300, _b.TotalDePaginasGravadas());
        Assert.Equal(Enumerable.Range(1, 300), _b.PaginasDo(livro));
        Assert.Equal([17], _b.Buscar(livro, "\"pagina 17 com\""));
        using var c = _b.Abrir();
        Assert.Equal(300, c.Escalar<long>("SELECT count(*) FROM document_page_fts_docsize"));
        _b.AssertIndiceIntegro();
    }

    [Fact]
    public async Task Reindexar_troca_o_texto_o_termo_antigo_some_do_indice_e_o_novo_aparece()
    {
        var livro = await _b.SemearAsync(5);
        await _b.IndexarAsync(livro, [new(1, "unicornio raro"), new(2, "dragao comum")]);

        await _b.IndexarAsync(livro, [new(2, "fenix rara")], BibliotecaDeIndice.Lido(1));

        Assert.Empty(_b.Buscar(livro, "unicornio"));
        Assert.Empty(_b.Buscar(livro, "dragao"));
        Assert.Equal([2], _b.Buscar(livro, "fenix"));
        Assert.Equal([2], _b.PaginasDo(livro));
        _b.AssertIndiceIntegro();
    }

    [Fact]
    public async Task Reindexar_um_livro_nao_mexe_nas_paginas_dos_outros()
    {
        var a = await _b.SemearAsync(5);
        var b = await _b.SemearAsync(5);
        await _b.IndexarAsync(a, [new(1, "alfa"), new(2, "alfa beta")]);
        await _b.IndexarAsync(b, [new(1, "gama"), new(2, "gama delta")]);

        await _b.IndexarAsync(a, [new(3, "omega")], BibliotecaDeIndice.Lido(1));

        Assert.Equal(["gama", "gama delta"], _b.TextosDo(b));
        Assert.Equal(["omega"], _b.TextosDo(a));
        Assert.Equal([1, 2], _b.Buscar(b, "gama"));
        _b.AssertIndiceIntegro();
    }

    [Fact]
    public async Task A_busca_ignora_acento_e_caixa_pelo_tokenizador_do_esquema()
    {
        var livro = await _b.SemearAsync(3);
        await _b.IndexarAsync(livro, [new(1, "A Ação do CORAÇÃO"), new(2, "nada")], BibliotecaDeIndice.Lido(2));

        Assert.Equal([1], _b.Buscar(livro, "acao"));
        Assert.Equal([1], _b.Buscar(livro, "coracao"));
        Assert.Equal([1], _b.Buscar(livro, "CORAÇÃO"));
    }

    [Fact]
    public async Task Cada_livro_ocupa_uma_faixa_propria_e_continua_de_rowid_mesmo_depois_de_reindexar_o_do_meio()
    {
        var a = await _b.SemearAsync(150);
        var b = await _b.SemearAsync(150);
        var c3 = await _b.SemearAsync(150);
        await _b.IndexarAsync(a, BibliotecaDeIndice.Paginas(100));
        await _b.IndexarAsync(b, BibliotecaDeIndice.Paginas(100));
        await _b.IndexarAsync(c3, BibliotecaDeIndice.Paginas(100));

        await _b.IndexarAsync(b, BibliotecaDeIndice.Paginas(120, "novo")); // o do meio troca de tamanho
        await _b.IndexarAsync(a, BibliotecaDeIndice.Paginas(90, "novo"));

        using var c = _b.Abrir();
        var faixas = new List<(long Min, long Max, long Linhas)>();
        foreach (var livro in new[] { a, b, c3 })
        {
            var f = _b.ArquivoDe(livro);
            faixas.Add((
                c.Escalar<long>("SELECT min(id) FROM document_page WHERE book_file_id = @f", ("@f", f)),
                c.Escalar<long>("SELECT max(id) FROM document_page WHERE book_file_id = @f", ("@f", f)),
                c.Escalar<long>("SELECT count(*) FROM document_page WHERE book_file_id = @f", ("@f", f))));
        }

        foreach (var (min, max, linhas) in faixas)
        {
            Assert.Equal(linhas, max - min + 1); // contigua: sem buracos
            Assert.Equal(linhas, c.Escalar<long>("SELECT count(*) FROM document_page WHERE id BETWEEN @a AND @b", ("@a", min), ("@b", max))); // e sem linhas de outro livro
        }

        _b.AssertIndiceIntegro();
    }

    // ---------------------------------------------------------------- transacao

    [Fact]
    public async Task Falha_no_meio_da_gravacao_desfaz_tudo_o_indice_antigo_e_o_estado_antigo_ficam_intactos()
    {
        var livro = await _b.SemearAsync(1000);
        await _b.IndexarAsync(livro, BibliotecaDeIndice.Paginas(50, "antigo"));
        var antes = _b.TextosDo(livro);
        using (var c = _b.Abrir())
        {
            // Um gatilho de sabotagem faz o banco recusar a pagina 600: a falha vem DEPOIS do apagamento das antigas e de varios lotes novos.
            c.Executar("CREATE TRIGGER sabotagem BEFORE INSERT ON document_page WHEN NEW.page = 600 BEGIN SELECT RAISE(ABORT, 'sabotagem'); END");
        }

        await using (var trabalho = await _b.Escrita.CriarAsync(CancellationToken.None))
        {
            var falha = await Assert.ThrowsAsync<FalhaDePersistenciaException>(() =>
                trabalho.Indice.SubstituirLivroAsync(livro.Id, BibliotecaDeIndice.Paginas(800, "novo"), BibliotecaDeIndice.Lido(800), CancellationToken.None));
            Assert.IsType<SqliteException>(falha.InnerException);
            Assert.DoesNotContain("sabotagem", falha.Message, StringComparison.Ordinal); // a mensagem do SQLite nao vaza
        }

        Assert.Equal(antes, _b.TextosDo(livro));
        Assert.Equal(50, _b.TotalDePaginasGravadas());
        using var conexao = _b.Abrir();
        Assert.Equal(50, conexao.Escalar<int>("SELECT pages_with_text FROM book_file WHERE id = @f", ("@f", _b.ArquivoDe(livro))));
        _b.AssertIndiceIntegro();
    }

    [Fact]
    public async Task Cancelar_no_meio_da_gravacao_desfaz_tudo_nao_existe_indice_pela_metade()
    {
        var livro = await _b.SemearAsync(1000);
        await _b.IndexarAsync(livro, BibliotecaDeIndice.Paginas(20, "antigo"));
        using var cancelamento = new CancellationTokenSource();
        var paginas = new ListaQueCancela(BibliotecaDeIndice.Paginas(900, "novo"), aoLerOItem: 600, cancelamento);

        await using (var trabalho = await _b.Escrita.CriarAsync(CancellationToken.None))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                trabalho.Indice.SubstituirLivroAsync(livro.Id, paginas, BibliotecaDeIndice.Lido(900), cancelamento.Token));
        }

        Assert.Equal(20, _b.TotalDePaginasGravadas());
        Assert.All(_b.TextosDo(livro), t => Assert.StartsWith("antigo", t, StringComparison.Ordinal));
        _b.AssertIndiceIntegro();
    }

    [Fact]
    public async Task Sem_confirmar_a_unidade_nada_fica()
    {
        var livro = await _b.SemearAsync(10);

        await using (var trabalho = await _b.Escrita.CriarAsync(CancellationToken.None))
        {
            Assert.True(await trabalho.Indice.SubstituirLivroAsync(livro.Id, BibliotecaDeIndice.Paginas(5), BibliotecaDeIndice.Lido(5), CancellationToken.None));
        }

        Assert.Equal(0, _b.TotalDePaginasGravadas());
        Assert.Equal(SituacaoTexto.NaoIndexado, (await _b.Consultas.ObterAsync(livro.Id, CancellationToken.None))!.SituacaoTexto);
        _b.AssertIndiceIntegro();
    }

    [Fact]
    public async Task Livro_e_indice_entram_juntos_ou_nenhum_dos_dois()
    {
        var livro = _b.NovoLivro(10);

        await using (var trabalho = await _b.Escrita.CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
            Assert.True(await trabalho.Indice.SubstituirLivroAsync(livro.Id, BibliotecaDeIndice.Paginas(5), BibliotecaDeIndice.Lido(5), CancellationToken.None));
        }

        Assert.Null(await _b.Consultas.ObterAsync(livro.Id, CancellationToken.None));
        Assert.Equal(0, _b.TotalDePaginasGravadas());

        await using (var trabalho = await _b.Escrita.CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
            await trabalho.Indice.SubstituirLivroAsync(livro.Id, BibliotecaDeIndice.Paginas(5), BibliotecaDeIndice.Lido(5), CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }

        Assert.Equal(SituacaoTexto.Ok, (await _b.Consultas.ObterAsync(livro.Id, CancellationToken.None))!.SituacaoTexto);
        Assert.Equal(5, _b.TotalDePaginasGravadas());
        _b.AssertIndiceIntegro();
    }

    [Fact]
    public async Task A_gravacao_roda_dentro_de_uma_transacao_BEGIN_IMMEDIATE_outra_escrita_espera()
    {
        var livro = await _b.SemearAsync(10);
        await using var trabalho = await _b.Escrita.CriarAsync(CancellationToken.None);
        await trabalho.Indice.SubstituirLivroAsync(livro.Id, BibliotecaDeIndice.Paginas(5), BibliotecaDeIndice.Lido(5), CancellationToken.None);

        // Outra conexao ve o banco ANTES do commit (WAL: leitura nao bloqueia) e nao consegue escrever (a transacao imediata segura o escritor).
        using var leitor = _b.Abrir();
        Assert.Equal(0, leitor.Escalar<int>("SELECT count(*) FROM document_page"));
        using var intruso = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _b.Banco.Caminho, DefaultTimeout = 1, Pooling = false }.ToString());
        intruso.Open();
        var erro = Assert.Throws<SqliteException>(() => intruso.Executar("BEGIN IMMEDIATE"));
        Assert.Equal(5, erro.SqliteErrorCode); // SQLITE_BUSY

        await trabalho.ConfirmarAsync(CancellationToken.None);
        Assert.Equal(5, leitor.Escalar<int>("SELECT count(*) FROM document_page"));
    }

    // ---------------------------------------------------------------- defeitos de quem chama

    public static TheoryData<string> PaginasInvalidas() => ["repetida", "fora de ordem", "zero", "alem do livro"];

    [Theory]
    [MemberData(nameof(PaginasInvalidas))]
    public async Task Paginas_repetidas_fora_de_ordem_ou_fora_do_livro_sao_defeito_e_nada_muda(string caso)
    {
        var livro = await _b.SemearAsync(10);
        await _b.IndexarAsync(livro, BibliotecaDeIndice.Paginas(2, "antigo"));
        IReadOnlyList<PaginaIndexada> paginas = caso switch
        {
            "repetida" => [new(1, "a"), new(1, "b")],
            "fora de ordem" => [new(3, "a"), new(2, "b")],
            "zero" => [new(0, "a")],
            _ => [new(11, "a")],
        };

        await Assert.ThrowsAsync<ArgumentException>(() => _b.IndexarAsync(livro, paginas, BibliotecaDeIndice.Lido(paginas.Count)));

        Assert.Equal(["antigo da pagina 1 com palavras suficientes para indexar", "antigo da pagina 2 com palavras suficientes para indexar"], _b.TextosDo(livro));
    }

    [Fact]
    public async Task Resumo_com_contagem_diferente_da_lista_e_texto_nulo_sao_defeito()
    {
        var livro = await _b.SemearAsync(10);

        await Assert.ThrowsAsync<ArgumentException>(() => _b.IndexarAsync(livro, BibliotecaDeIndice.Paginas(3), BibliotecaDeIndice.Lido(4)));
        await Assert.ThrowsAsync<ArgumentException>(() => _b.IndexarAsync(livro, BibliotecaDeIndice.Paginas(3), ResumoDoIndice.Falhou(CausaDoIndice.ExtratorCaiu, "x")));
        await Assert.ThrowsAsync<ArgumentNullException>(() => _b.IndexarAsync(livro, [new PaginaIndexada(1, null!)]));
        Assert.Equal(0, _b.TotalDePaginasGravadas());
    }

    [Fact]
    public void Resumo_incoerente_e_defeito_na_construcao()
    {
        Assert.Throws<ArgumentException>(() => ResumoDoIndice.Lido(SituacaoTexto.NaoIndexado, 0, 0, "x", "1", 1, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() => ResumoDoIndice.Lido(SituacaoTexto.Ok, 3, 1, "x", "1", 1, DateTimeOffset.UtcNow)); // ok com falha
        Assert.Throws<ArgumentException>(() => ResumoDoIndice.Lido(SituacaoTexto.ExtracaoFalhou, 0, 0, "x", "1", 1, DateTimeOffset.UtcNow)); // falhou sem pagina com erro
        Assert.Throws<ArgumentOutOfRangeException>(() => ResumoDoIndice.Lido(SituacaoTexto.Ok, 1, 0, "x", "1", 0, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResumoDoIndice.Falhou(CausaDoIndice.Nenhuma, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResumoDoIndice.Falhou(CausaDoIndice.PaginasComErro, "x"));
        Assert.Throws<ArgumentException>(() => ResumoDoIndice.Falhou(CausaDoIndice.ExtratorCaiu, " "));
    }

    // ---------------------------------------------------------------- remocao

    [Fact]
    public async Task Remover_o_indice_apaga_as_paginas_zera_o_estado_e_preserva_todas_as_anotacoes()
    {
        var livro = await _b.SemearAsync(10);
        await _b.IndexarAsync(livro, BibliotecaDeIndice.Paginas(5));
        var id = livro.Id.ToString();
        using (var c = _b.Abrir())
        {
            var destaque = Semente.Destaque(c, id, 3);
            Semente.Nota(c, id, 3, destaque);
            Semente.Marcador(c, id, 4);
        }

        int apagadas;
        await using (var trabalho = await _b.Escrita.CriarAsync(CancellationToken.None))
        {
            apagadas = await trabalho.Indice.RemoverLivroAsync(livro.Id, CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }

        Assert.Equal(5, apagadas);
        Assert.Equal(0, _b.TotalDePaginasGravadas());
        using var conexao = _b.Abrir();
        Assert.Equal("not_started", conexao.Escalar<string>("SELECT index_state FROM book_file WHERE id = @f", ("@f", _b.ArquivoDe(livro))));
        Assert.Null(conexao.Escalar<string>("SELECT normalizer_version FROM book_file WHERE id = @f", ("@f", _b.ArquivoDe(livro))));
        Assert.Equal(1, conexao.Escalar<int>("SELECT count(*) FROM highlight"));
        Assert.Equal(1, conexao.Escalar<int>("SELECT count(*) FROM note"));
        Assert.Equal(1, conexao.Escalar<int>("SELECT count(*) FROM bookmark"));
        _b.AssertIndiceIntegro();
        Assert.Equal(SituacaoTexto.NaoIndexado, (await _b.Consultas.ObterAsync(livro.Id, CancellationToken.None))!.SituacaoTexto);
    }

    [Fact]
    public async Task Remover_o_indice_de_livro_inexistente_ou_sem_indice_devolve_zero()
    {
        var livro = await _b.SemearAsync(10);
        await using var trabalho = await _b.Escrita.CriarAsync(CancellationToken.None);

        Assert.Equal(0, await trabalho.Indice.RemoverLivroAsync(livro.Id, CancellationToken.None));
        Assert.Equal(0, await trabalho.Indice.RemoverLivroAsync(_b.NovoLivro().Id, CancellationToken.None));
    }

    [Fact]
    public async Task Remover_o_livro_leva_o_indice_junto_pela_cascata_e_pelos_gatilhos_e_o_fts_continua_integro()
    {
        var a = await _b.SemearAsync(200);
        var b = await _b.SemearAsync(200);
        await _b.IndexarAsync(a, BibliotecaDeIndice.Paginas(150, "alfa"));
        await _b.IndexarAsync(b, BibliotecaDeIndice.Paginas(80, "beta"));

        await using (var trabalho = await _b.Escrita.CriarAsync(CancellationToken.None))
        {
            Assert.True(await trabalho.Livros.RemoverAsync(a.Id, CancellationToken.None));
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }

        Assert.Equal(80, _b.TotalDePaginasGravadas());
        using var c = _b.Abrir();
        Assert.Equal(80, c.Escalar<long>("SELECT count(*) FROM document_page_fts_docsize"));
        Assert.Empty(Buscar(c, "alfa"));
        Assert.Equal(80, Buscar(c, "beta").Count);
        _b.AssertIndiceIntegro();
    }

    private static List<string> Buscar(SqliteConnection c, string palavra) =>
        c.Colunas("SELECT rowid FROM document_page_fts WHERE document_page_fts MATCH @q", ("@q", palavra));

    /// <summary>
    /// Lista que cancela o token quando o item de indice <c>aoLerOItem</c> e lido PELO INDEXADOR: a validacao enumera a lista inteira (nao cancela), e
    /// a gravacao em lotes le por indice, entao o cancelamento chega NO MEIO da gravacao, depois de o indice antigo ter sido apagado dentro da transacao.
    /// </summary>
    private sealed class ListaQueCancela(IReadOnlyList<PaginaIndexada> itens, int aoLerOItem, CancellationTokenSource cancelamento) : IReadOnlyList<PaginaIndexada>
    {
        public int Count => itens.Count;

        public PaginaIndexada this[int indice]
        {
            get
            {
                if (indice == aoLerOItem)
                {
                    cancelamento.Cancel();
                }

                return itens[indice];
            }
        }

        public IEnumerator<PaginaIndexada> GetEnumerator() => itens.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
