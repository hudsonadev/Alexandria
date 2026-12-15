using Alexandria.Application.Busca;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>
/// E5-3 no banco REAL (esquema, gatilhos e FTS5 de verdade; texto sintetico): isolamento entre livros, uma linha por ocorrencia, ordem estavel,
/// janela do trecho, limite, cancelamento e os estados de livro sem busca. Sem PDF aqui: a amostra real esta em BuscaDaAmostraTests.
/// </summary>
public sealed class BuscaNoIndiceTests : IDisposable
{
    private readonly BibliotecaDeIndice _b = new();
    private readonly BuscarNoLivro _busca;

    public BuscaNoIndiceTests()
    {
        _busca = new BuscarNoLivro(new ConstrutorDeConsultaFts(), new ConsultasDoIndice(_b.Banco.Fabrica), NullLogger<BuscarNoLivro>.Instance);
    }

    public void Dispose() => _b.Dispose();

    private Task<ResultadoBusca> Buscar(Livro livro, string? texto, int limite = 500, bool prefixo = false, CancellationToken ct = default) =>
        _busca.ExecutarAsync(livro.Id, texto, limite, ct, prefixo);

    private async Task<Livro> LivroComAsync(params string[] paginas)
    {
        var livro = await _b.SemearAsync(Math.Max(paginas.Length, 1));
        await _b.IndexarAsync(livro, [.. paginas.Select((t, i) => new PaginaIndexada(i + 1, t))]);
        return livro;
    }

    [Fact]
    public async Task Acha_a_pagina_com_acento_e_caixa_nos_dois_sentidos_e_devolve_uma_linha_por_pagina_com_uma_ocorrencia()
    {
        var livro = await LivroComAsync("O CORAÇÃO da ação humana", "nada a ver", "coracao simples", "Aliócha");

        foreach (var digitado in new[] { "coracao", "CORAÇÃO", "Coração", "cORACAO" })
        {
            var r = await Buscar(livro, digitado);

            Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
            Assert.Equal([1, 3], r.Ocorrencias.Select(o => o.Pagina));
            Assert.Equal(2, r.TotalOcorrencias);
            Assert.Equal(2, r.TotalPaginas);
            Assert.False(r.Truncado);
        }
    }

    [Fact]
    public async Task Duas_ocorrencias_na_mesma_pagina_sao_duas_linhas()
    {
        var livro = await LivroComAsync("a virtude do homem e a virtude da mulher", "sem nada", "virtude");

        var r = await Buscar(livro, "virtude");

        Assert.Equal([1, 1, 3], r.Ocorrencias.Select(o => o.Pagina));
        Assert.Equal([1, 2, 3], r.Ocorrencias.Select(o => o.Ordem));
        Assert.Equal([1, 2, 1], r.Ocorrencias.Select(o => o.OrdemNaPagina));
        Assert.Equal(3, r.TotalOcorrencias);
        Assert.Equal(2, r.TotalPaginas);
        Assert.Equal([2, 23], r.Ocorrencias.Take(2).Select(o => o.Posicao));
        Assert.All(r.Ocorrencias, o => Assert.Equal("virtude", MarcadoDe(o)));
    }

    [Fact]
    public async Task Frase_marca_a_frase_inteira_numa_ocorrencia_e_AND_marca_cada_termo()
    {
        var livro = await LivroComAsync("o rio corre para o mar e o mar corre", "mar do rio");

        var frase = await Buscar(livro, "\"corre para o mar\"");
        Assert.Single(frase.Ocorrencias);
        Assert.Equal("corre para o mar", MarcadoDe(frase.Ocorrencias[0]));

        var and = await Buscar(livro, "rio mar");
        Assert.Equal([1, 1, 1, 2, 2], and.Ocorrencias.Select(o => o.Pagina));
        Assert.Equal(5, and.TotalOcorrencias);
        Assert.Equal(["rio", "mar", "mar", "mar", "rio"], and.Ocorrencias.Select(MarcadoDe).Select(t => t.ToLowerInvariant()).OrderBy(_ => 0));
    }

    [Fact]
    public async Task Ordem_e_estavel_por_pagina_e_posicao_em_chamadas_repetidas()
    {
        var livro = await LivroComAsync(Enumerable.Range(1, 40).Select(n => $"texto {n} com a palavra alvo e outra alvo no fim").ToArray());

        var primeira = await Buscar(livro, "alvo");
        var segunda = await Buscar(livro, "ALVO");

        Assert.Equal(80, primeira.TotalOcorrencias);
        Assert.Equal(primeira.Ocorrencias, segunda.Ocorrencias);
        Assert.Equal(Enumerable.Range(1, 80), primeira.Ocorrencias.Select(o => o.Ordem));
        Assert.Equal(primeira.Ocorrencias.OrderBy(o => o.Pagina).ThenBy(o => o.Posicao).Select(o => o.Ordem), primeira.Ocorrencias.Select(o => o.Ordem));
    }

    [Fact]
    public async Task So_devolve_paginas_do_livro_pedido_com_o_mesmo_termo_em_varios_livros()
    {
        var a = await LivroComAsync("a virtude de a", "virtude virtude", "nada");
        var b = await LivroComAsync("virtude em b", "nada", "mais virtude e virtude de b");
        var c = await LivroComAsync("virtude");

        var ra = await Buscar(a, "virtude");
        var rb = await Buscar(b, "virtude");
        var rc = await Buscar(c, "virtude");

        Assert.Equal([1, 2, 2], ra.Ocorrencias.Select(o => o.Pagina));
        Assert.Equal((3, 2), (ra.TotalOcorrencias, ra.TotalPaginas));
        Assert.Equal([1, 3, 3], rb.Ocorrencias.Select(o => o.Pagina));
        Assert.Equal((3, 2), (rb.TotalOcorrencias, rb.TotalPaginas));
        Assert.Equal([1], rc.Ocorrencias.Select(o => o.Pagina));
        Assert.Equal((1, 1), (rc.TotalOcorrencias, rc.TotalPaginas));
        Assert.Contains("virtude em b", TextoDaPagina(b, 1));
        Assert.Contains("a virtude de a", ra.Ocorrencias[0].Trecho.Texto);
        Assert.DoesNotContain(rb.Ocorrencias, o => o.Trecho.Texto.Contains("de a", StringComparison.Ordinal) && o.Pagina == 1 && !o.Trecho.Texto.Contains("em b", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("virtude\" OR \"alheia")]
    [InlineData("\" OR book_file_id:OUTRO OR \"")]
    [InlineData("book_file_id:OUTRO")]
    [InlineData("rowid:4 OR rowid:5")]
    [InlineData("text_index:alheia")]
    [InlineData("{text_index}: alheia")]
    [InlineData("NEAR(virtude alheia)")]
    [InlineData("virtude OR alheia")]
    [InlineData("-virtude alheia")]
    [InlineData("*")]
    [InlineData("alheia*")]
    [InlineData("\"alheia\"*")]
    [InlineData("\") OR (\"alheia")]
    [InlineData("virtude\"); SELECT 1; --")]
    public async Task Entrada_hostil_que_tenta_escapar_do_filtro_nunca_traz_pagina_de_outro_livro(string hostil)
    {
        var meu = await LivroComAsync("virtude propria", "so virtude", "nada");
        var outro = await LivroComAsync("alheia segredo", "virtude alheia segredo", "OUTRO book_file_id virtude");
        var paginasDoOutro = _b.PaginasDo(outro);
        Assert.NotEmpty(paginasDoOutro);

        foreach (var prefixo in new[] { false, true })
        {
            var r = await Buscar(meu, hostil, prefixo: prefixo);

            Assert.True(r.Estado is EstadoDaBusca.Concluida or EstadoDaBusca.ConsultaVazia, r.Estado.ToString());
            Assert.All(r.Ocorrencias, o => Assert.InRange(o.Pagina, 1, 3));
            Assert.DoesNotContain(r.Ocorrencias, o => o.Trecho.Texto.Contains("alheia", StringComparison.OrdinalIgnoreCase) || o.Trecho.Texto.Contains("segredo", StringComparison.OrdinalIgnoreCase));
            Assert.True(r.TotalPaginas <= 3, $"{r.TotalPaginas} paginas para um livro de 3");
        }
    }

    [Fact]
    public async Task O_isolamento_vale_mesmo_com_as_faixas_de_rowid_dos_livros_entrelacadas()
    {
        // Reindexar coloca as paginas no fim da faixa (document_page.id sem AUTOINCREMENT); aqui o entrelacamento e forcado por SQL direto.
        var a = await _b.SemearAsync(4);
        var b = await _b.SemearAsync(4);
        var arquivoA = _b.ArquivoDe(a);
        var arquivoB = _b.ArquivoDe(b);
        using (var c = _b.Abrir())
        {
            int id = 100;
            foreach (var (arquivo, pagina) in new[] { (arquivoA, 1), (arquivoB, 1), (arquivoA, 2), (arquivoB, 2), (arquivoA, 3), (arquivoB, 3), (arquivoA, 4), (arquivoB, 4) })
            {
                c.Executar(
                    "INSERT INTO document_page (id, book_file_id, page, status, text_raw, text_index, char_count) VALUES (@i, @f, @p, 'ok', NULL, @t, 20)",
                    ("@i", id++), ("@f", arquivo), ("@p", pagina), ("@t", $"virtude do livro {(arquivo == arquivoA ? "A" : "B")} pagina {pagina}"));
            }

            c.Executar("UPDATE book_file SET index_state = 'completed', pages_with_text = 4, pages_failed = 0, extractor = 'x', extractor_version = '1', normalizer_version = 1, indexed_at = '2026-12-12T12:00:00.000Z' WHERE id IN (@a, @b)", ("@a", arquivoA), ("@b", arquivoB));
            Assert.Equal(8, c.Escalar<long>("SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'virtude'"));
        }

        var ra = await Buscar(a, "virtude");
        var rb = await Buscar(b, "virtude");

        Assert.Equal([1, 2, 3, 4], ra.Ocorrencias.Select(o => o.Pagina));
        Assert.All(ra.Ocorrencias, o => Assert.Contains("livro A", o.Trecho.Texto, StringComparison.Ordinal));
        Assert.Equal([1, 2, 3, 4], rb.Ocorrencias.Select(o => o.Pagina));
        Assert.All(rb.Ocorrencias, o => Assert.Contains("livro B", o.Trecho.Texto, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Trecho_tem_janela_de_cerca_de_60_caracteres_e_as_marcas_batem_com_o_texto()
    {
        var antes = string.Join(' ', Enumerable.Range(1, 30).Select(n => $"antes{n}"));
        var depois = string.Join(' ', Enumerable.Range(1, 30).Select(n => $"depois{n}"));
        var livro = await LivroComAsync($"{antes} virtude {depois}");

        var r = await Buscar(livro, "virtude");

        var o = Assert.Single(r.Ocorrencias);
        Assert.True(o.Trecho.ComecaNoMeio);
        Assert.True(o.Trecho.TerminaNoMeio);
        Assert.Equal("virtude", MarcadoDe(o));
        Assert.InRange(o.Trecho.Texto.Length, 40, 80);
        Assert.Contains(o.Trecho.Texto, TextoDaPagina(livro, 1), StringComparison.Ordinal);
        Assert.Equal(antes.Length + 1, o.Posicao);
    }

    [Fact]
    public async Task Trecho_nunca_corta_um_par_substituto_com_emoji_em_volta_da_ocorrencia()
    {
        var emojis = string.Concat(Enumerable.Repeat("😀", 30));
        var livro = await LivroComAsync($"{emojis}virtude{emojis}", $"a{emojis}virtude{emojis}b", $"ab{emojis}virtude{emojis}");

        var r = await Buscar(livro, "virtude");

        Assert.Equal(3, r.Ocorrencias.Count);
        foreach (var o in r.Ocorrencias)
        {
            Assert.Equal("virtude", MarcadoDe(o));
            Assert.False(char.IsLowSurrogate(o.Trecho.Texto[0]));
            Assert.False(char.IsHighSurrogate(o.Trecho.Texto[^1]));
        }
    }

    [Fact]
    public async Task Limite_corta_a_lista_marca_Truncado_e_mantem_os_totais_do_livro_inteiro()
    {
        var livro = await LivroComAsync(Enumerable.Range(1, 30).Select(n => "alvo e alvo e alvo").ToArray());

        var r = await Buscar(livro, "alvo", limite: 10);

        Assert.Equal(10, r.Ocorrencias.Count);
        Assert.True(r.Truncado);
        Assert.Equal(90, r.TotalOcorrencias);
        Assert.Equal(30, r.TotalPaginas);
        Assert.Equal(Enumerable.Range(1, 10), r.Ocorrencias.Select(o => o.Ordem));
        Assert.Equal([1, 1, 1, 2, 2, 2, 3, 3, 3, 4], r.Ocorrencias.Select(o => o.Pagina));

        var tudo = await Buscar(livro, "alvo", limite: 1000);
        Assert.Equal(90, tudo.Ocorrencias.Count);
        Assert.False(tudo.Truncado);
        Assert.Equal(r.Ocorrencias, tudo.Ocorrencias.Take(10));

        var uma = await Buscar(livro, "alvo", limite: 1);
        Assert.Single(uma.Ocorrencias);
        Assert.True(uma.Truncado);
    }

    [Fact]
    public async Task Sem_resultado_devolve_concluida_com_zeros_e_nao_e_erro()
    {
        var livro = await LivroComAsync("um texto qualquer", "outro texto");

        var r = await Buscar(livro, "inexistente");

        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
        Assert.Empty(r.Ocorrencias);
        Assert.Equal((0, 0, false), (r.TotalOcorrencias, r.TotalPaginas, r.Truncado));
    }

    [Fact]
    public async Task Consulta_vazia_ou_so_simbolos_nao_abre_o_banco()
    {
        var livro = await LivroComAsync("texto");
        File.Move(_b.Banco.Fabrica.CaminhoDoBanco, _b.Banco.Fabrica.CaminhoDoBanco + ".movido"); // se o banco fosse aberto, o SQLite criaria outro vazio
        try
        {
            foreach (var texto in new[] { "", "   ", "---", "\"\" \"\"", "\0", "😀", null })
            {
                var r = await Buscar(livro, texto);
                Assert.Equal(EstadoDaBusca.ConsultaVazia, r.Estado);
            }

            Assert.False(File.Exists(_b.Banco.Fabrica.CaminhoDoBanco));
        }
        finally
        {
            File.Move(_b.Banco.Fabrica.CaminhoDoBanco + ".movido", _b.Banco.Fabrica.CaminhoDoBanco);
        }
    }

    [Fact]
    public async Task Prefixo_so_quando_pedido()
    {
        var livro = await LivroComAsync("informação e comunicação", "a informática", "nada");

        Assert.Empty((await Buscar(livro, "informac")).Ocorrencias);
        var r = await Buscar(livro, "informac", prefixo: true);
        Assert.Equal([1], r.Ocorrencias.Select(o => o.Pagina));
        Assert.Equal("informação", MarcadoDe(r.Ocorrencias[0]));
        Assert.Equal([1, 2], (await Buscar(livro, "inform", prefixo: true)).Ocorrencias.Select(o => o.Pagina));
    }

    [Fact]
    public async Task Cancelamento_antes_de_comecar_lanca_e_nao_deixa_o_banco_travado()
    {
        var livro = await LivroComAsync("texto com alvo");
        using var cancelada = new CancellationTokenSource();
        await cancelada.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Buscar(livro, "alvo", ct: cancelada.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ConsultasDoIndice(_b.Banco.Fabrica).BuscarAsync(livro.Id, new ConstrutorDeConsultaFts().Construir("alvo"), 10, cancelada.Token));

        Assert.Single((await Buscar(livro, "alvo")).Ocorrencias);
        Assert.True(await _b.IndexarAsync(livro, [new PaginaIndexada(1, "outro texto")])); // a escrita nao esta bloqueada por leitor esquecido
    }

    [Fact]
    public async Task A_leitura_nao_espera_nem_bloqueia_uma_escrita_em_andamento()
    {
        var livro = await LivroComAsync("texto com alvo");
        await using var escrita = await _b.Escrita.CriarAsync(CancellationToken.None); // BEGIN IMMEDIATE aberto

        var r = await Buscar(livro, "alvo");

        Assert.Single(r.Ocorrencias);
    }

    [Fact]
    public async Task A_leitura_enxerga_so_o_que_foi_confirmado()
    {
        var livro = await LivroComAsync("antigo alvo");
        await using (var escrita = await _b.Escrita.CriarAsync(CancellationToken.None))
        {
            await escrita.Indice.SubstituirLivroAsync(livro.Id, [new PaginaIndexada(1, "novo texto sem a palavra")], BibliotecaDeIndice.Lido(1), CancellationToken.None);

            Assert.Single((await Buscar(livro, "alvo")).Ocorrencias); // ainda o indice antigo
            // sem ConfirmarAsync: descartado
        }

        Assert.Single((await Buscar(livro, "alvo")).Ocorrencias);
    }

    [Fact]
    public async Task Livro_inexistente_devolve_LivroNaoEncontrado()
    {
        var r = await _busca.ExecutarAsync(LivroId.Novo(), "alvo", 10, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.LivroSemBusca, r.Estado);
        Assert.Equal(CausaSemBusca.LivroNaoEncontrado, r.CausaSemBusca);
    }

    [Fact]
    public async Task Livro_nao_indexado_devolve_NaoIndexado()
    {
        var livro = await _b.SemearAsync();

        var r = await Buscar(livro, "alvo");

        Assert.Equal(EstadoDaBusca.LivroSemBusca, r.Estado);
        Assert.Equal(CausaSemBusca.NaoIndexado, r.CausaSemBusca);
    }

    [Fact]
    public async Task Livro_escaneado_devolve_SemCamadaDeTexto()
    {
        var livro = await _b.SemearAsync(5);
        await _b.IndexarAsync(livro, [], BibliotecaDeIndice.Lido(0, 0, SituacaoTexto.SemCamadaDeTexto));

        var r = await Buscar(livro, "alvo");

        Assert.Equal(EstadoDaBusca.LivroSemBusca, r.Estado);
        Assert.Equal(CausaSemBusca.SemCamadaDeTexto, r.CausaSemBusca);
        Assert.Equal(CausaDoIndice.Nenhuma, r.CausaDoIndice);
    }

    [Theory]
    [InlineData(CausaDoIndice.ExtratorCaiu)]
    [InlineData(CausaDoIndice.PdfComSenha)]
    [InlineData(CausaDoIndice.PdfDanificado)]
    [InlineData(CausaDoIndice.NaoEPdf)]
    [InlineData(CausaDoIndice.PdfVazio)]
    [InlineData(CausaDoIndice.Inesperada)]
    public async Task Livro_com_extracao_falha_devolve_ExtracaoFalhou_com_a_causa_do_indice(CausaDoIndice causa)
    {
        var livro = await _b.SemearAsync(5);
        await _b.IndexarAsync(livro, [], ResumoDoIndice.Falhou(causa, "detalhe"));

        var r = await Buscar(livro, "alvo");

        Assert.Equal(EstadoDaBusca.LivroSemBusca, r.Estado);
        Assert.Equal(CausaSemBusca.ExtracaoFalhou, r.CausaSemBusca);
        Assert.Equal(causa, r.CausaDoIndice);
        Assert.Empty(r.Ocorrencias);
    }

    [Fact]
    public async Task Livro_parcial_ainda_tem_busca()
    {
        var livro = await _b.SemearAsync(10);
        await _b.IndexarAsync(livro, [new PaginaIndexada(2, "so esta pagina tem alvo")], BibliotecaDeIndice.Lido(1, 0, SituacaoTexto.Parcial));

        var r = await Buscar(livro, "alvo");

        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
        Assert.Equal([2], r.Ocorrencias.Select(o => o.Pagina));
    }

    [Fact]
    public async Task Remover_o_indice_do_livro_tira_a_busca_e_remover_o_livro_tira_do_resultado()
    {
        var a = await LivroComAsync("alvo a");
        var b = await LivroComAsync("alvo b");
        await using (var u = await _b.Escrita.CriarAsync(CancellationToken.None))
        {
            await u.Indice.RemoverLivroAsync(a.Id, CancellationToken.None);
            await u.ConfirmarAsync(CancellationToken.None);
        }

        Assert.Equal(CausaSemBusca.NaoIndexado, (await Buscar(a, "alvo")).CausaSemBusca);
        Assert.Single((await Buscar(b, "alvo")).Ocorrencias);
    }

    [Fact]
    public async Task Falha_do_banco_vira_BancoIndisponivel_sem_excecao()
    {
        var livro = await LivroComAsync("alvo");
        var inexistente = new FabricaDeConexaoSqlite(Path.Combine(_b.Banco.Fabrica.CaminhoDoBanco + ".dir", "nao", "existe.db"));
        var busca = new BuscarNoLivro(new ConstrutorDeConsultaFts(), new ConsultasDoIndice(inexistente), NullLogger<BuscarNoLivro>.Instance);

        var r = await busca.ExecutarAsync(livro.Id, "alvo", 10, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.BancoIndisponivel, r.Estado);
    }

    [Fact]
    public async Task Consulta_vazia_na_porta_de_baixo_nivel_e_defeito_de_quem_chamou()
    {
        var livro = await LivroComAsync("alvo");

        await Assert.ThrowsAsync<ArgumentException>(() => new ConsultasDoIndice(_b.Banco.Fabrica).BuscarAsync(livro.Id, ConsultaFts.Vazia, 10, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new ConsultasDoIndice(_b.Banco.Fabrica).BuscarAsync(livro.Id, new ConstrutorDeConsultaFts().Construir("a"), 0, CancellationToken.None));
    }

    [Fact]
    public async Task O_SQL_de_busca_nunca_concatena_o_texto_do_usuario_a_consulta_vai_como_parametro_e_o_texto_fica_inerte()
    {
        var livro = await LivroComAsync("texto normal", "x' OR '1'='1 e aspas \" soltas");
        var armadilha = "x' OR '1'='1";

        var r = await Buscar(livro, armadilha);

        Assert.Equal([2], r.Ocorrencias.Select(o => o.Pagina).Distinct());
        Assert.Equal(2, _b.TotalDePaginasGravadas());
    }

    [Fact]
    public async Task Contagem_do_SQL_e_marcacao_do_highlight_concordam_em_varias_formas_de_consulta()
    {
        var livro = await LivroComAsync(
            "a a a b b c", "ab ba a-b a b", "A Á à a", "o mar e o mar e o mar", "mar do rio e rio do mar", "frase de teste com a frase de teste", "ﬁm", "fim fim fim");

        foreach (var consulta in new[] { "a", "b", "a b", "\"a b\"", "mar", "mar rio", "\"o mar\"", "\"frase de teste\"", "frase teste", "fim", "a-b", "á" })
        {
            var r = await Buscar(livro, consulta, limite: 1000);

            Assert.False(r.Truncado, consulta);
            Assert.Equal(r.Ocorrencias.Count, r.TotalOcorrencias);
            Assert.Equal(r.Ocorrencias.Select(o => o.Pagina).Distinct().Count(), r.TotalPaginas);
        }
    }

    private static string MarcadoDe(OcorrenciaDeBusca o) =>
        o.Trecho.Texto.Substring(o.Trecho.Marcas[o.Trecho.IndiceDaMarcaPrincipal].Inicio, o.Trecho.Marcas[o.Trecho.IndiceDaMarcaPrincipal].Tamanho);

    private string TextoDaPagina(Livro livro, int pagina)
    {
        using var c = _b.Abrir();
        return c.Escalar<string>("SELECT text_index FROM document_page WHERE book_file_id = @f AND page = @p", ("@f", _b.ArquivoDe(livro)), ("@p", pagina))!;
    }
}
