using Alexandria.Application.Catalogo;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Alexandria.Infrastructure.Tests.Extracao;
using Alexandria.Infrastructure.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>
/// E5-2, importacao com o texto ligado, sobre a biblioteca de verdade (pastas, SQLite, armazenamento) e o worker REAL (PDFs sinteticos) ou a Sonda
/// (queda de worker em cada ponto). Em todo caso de queda: nenhum indice parcial, livro coerente, nenhum processo vivo, nada em staging.
/// </summary>
public sealed class ImportacaoComTextoTests : IDisposable
{
    private static readonly TimeSpan EsperaDeMorte = TimeSpan.FromSeconds(15);

    private readonly AmbienteDeImportacao _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    private string Pdf(string nome)
    {
        var fixture = PdfsSinteticos.Obter(nome);
        return _ambiente.Disco.CriarOrigem(fixture.Nome, fixture.Bytes);
    }

    private string ArquivoDePids() => Path.Combine(_ambiente.Disco.Raiz, $"pids-{Guid.NewGuid():N}.txt");

    private static List<int> Pids(string arquivo) =>
        File.Exists(arquivo) ? [.. File.ReadAllLines(arquivo).Where(l => l.Length > 0).Select(l => int.Parse(l, System.Globalization.CultureInfo.InvariantCulture))] : [];

    private static async Task AssertNenhumVivoAsync(IEnumerable<int> pids)
    {
        foreach (var pid in pids)
        {
            Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(pid), EsperaDeMorte), $"o processo {pid} ficou vivo");
        }
    }

    /// <summary>Importa o PDF de 40 paginas inspecionando com o worker real e extraindo o texto com a Sonda configurada.</summary>
    private async Task<(Resultado<ResultadoDaImportacao> Resultado, string ArquivoDePids)> ImportarComSondaAsync(
        TimeSpan? silencio, params string[] argumentosDaSonda)
    {
        var pids = ArquivoDePids();
        var sonda = ExecutaveisDeTeste.ClienteFalsoDeExtracao(silencio, null, [.. argumentosDaSonda.Select(a => a == "{pids}" ? pids : a)]);
        var importar = _ambiente.ImportarComTexto(paginas: sonda);
        var resultado = await importar.ExecutarAsync(Pdf("quarenta-paginas.pdf"), CancellationToken.None);
        return (resultado, pids);
    }

    // ---------------------------------------------------------------- worker real

    [Fact]
    public async Task Pdf_com_texto_entra_ok_com_as_paginas_no_indice_e_uma_busca_de_baixo_nivel_acha_a_pagina()
    {
        var resultado = await _ambiente.ImportarComTexto().ExecutarAsync(Pdf("quarenta-paginas.pdf"), CancellationToken.None);

        Assert.True(resultado.Sucesso);
        var livro = resultado.Valor.Livro;
        Assert.Equal(SituacaoTexto.Ok, livro.SituacaoTexto);
        Assert.Equal(NormalizadorDeTexto.Versao, livro.VersaoIndice);
        using var c = _ambiente.AbrirBanco();
        Assert.Equal(40, c.Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Equal("completed", c.Escalar<string>("SELECT index_state FROM book_file"));
        Assert.Equal(40, c.Escalar<int>("SELECT pages_with_text FROM book_file"));
        Assert.Equal("pdfium", c.Escalar<string>("SELECT extractor FROM book_file"));
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page WHERE text_index LIKE '%' || char(65533) || '%'"));
        var arquivo = c.Escalar<string>("SELECT id FROM book_file")!;
        Assert.Equal([17], BibliotecaDeIndice.Buscar(c, arquivo, "termo17unico"));
        Assert.Equal([5], BibliotecaDeIndice.Buscar(c, arquivo, "pagina05"));
        BibliotecaDeIndice.AssertIndiceIntegro(c);
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Pdf_acentuado_e_achado_sem_acento_e_sem_caixa()
    {
        var resultado = await _ambiente.ImportarComTexto().ExecutarAsync(Pdf("texto-simples.pdf"), CancellationToken.None);

        Assert.Equal(SituacaoTexto.Ok, resultado.Valor.Livro.SituacaoTexto);
        using var c = _ambiente.AbrirBanco();
        var arquivo = c.Escalar<string>("SELECT id FROM book_file")!;
        Assert.Equal([1], BibliotecaDeIndice.Buscar(c, arquivo, "coracao"));
        Assert.Equal([1], BibliotecaDeIndice.Buscar(c, arquivo, "angulo"));
        Assert.Equal([1], BibliotecaDeIndice.Buscar(c, arquivo, "pessego"));
    }

    [Fact]
    public async Task Pdf_sem_texto_entra_como_sem_camada_de_texto_sem_erro_e_sem_paginas_no_indice()
    {
        var resultado = await _ambiente.ImportarComTexto().ExecutarAsync(Pdf("sem-texto.pdf"), CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(SituacaoTexto.SemCamadaDeTexto, resultado.Valor.Livro.SituacaoTexto);
        using var c = _ambiente.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Equal("no_text", c.Escalar<string>("SELECT index_state FROM book_file"));
        Assert.Null(c.Escalar<string>("SELECT index_error_code FROM book_file"));
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Duplicata_nao_mexe_no_indice_do_livro_existente()
    {
        var importar = _ambiente.ImportarComTexto();
        var caminho = Pdf("quarenta-paginas.pdf");
        await importar.ExecutarAsync(caminho, CancellationToken.None);

        var segunda = await importar.ExecutarAsync(caminho, CancellationToken.None);

        Assert.Equal(DesfechoDaImportacao.Duplicata, segunda.Valor.Desfecho);
        Assert.Equal(40, _ambiente.AbrirBanco().Escalar<int>("SELECT count(*) FROM document_page"));
    }

    [Fact]
    public async Task Importacao_em_lote_com_texto_indexa_cada_livro_em_sua_faixa_e_o_fts_fica_integro()
    {
        var importar = _ambiente.ImportarComTexto();
        foreach (var nome in new[] { "quarenta-paginas.pdf", "texto-simples.pdf", "texto-variado.pdf", "rotate-180.pdf" })
        {
            Assert.True((await importar.ExecutarAsync(Pdf(nome), CancellationToken.None)).Sucesso);
        }

        using var c = _ambiente.AbrirBanco();
        BibliotecaDeIndice.AssertIndiceIntegro(c);
        foreach (var arquivo in c.Colunas("SELECT id FROM book_file"))
        {
            var min = c.Escalar<long>("SELECT min(id) FROM document_page WHERE book_file_id = @f", ("@f", arquivo));
            var max = c.Escalar<long>("SELECT max(id) FROM document_page WHERE book_file_id = @f", ("@f", arquivo));
            Assert.Equal(c.Escalar<long>("SELECT count(*) FROM document_page WHERE book_file_id = @f", ("@f", arquivo)), max - min + 1);
        }

        _ambiente.AssertConsistente(4);
    }

    // ---------------------------------------------------------------- queda do worker (Sonda)

    [Fact]
    public async Task Queda_ao_chegar_na_pagina_17_o_livro_entra_parcial_com_39_paginas_um_reinicio_e_nenhum_processo_vivo()
    {
        var (resultado, pids) = await ImportarComSondaAsync(null, "--falso-extrair-veneno", "morre", "17", "40", "{pids}");

        Assert.True(resultado.Sucesso);
        Assert.Equal(SituacaoTexto.Parcial, resultado.Valor.Livro.SituacaoTexto);
        using var c = _ambiente.AbrirBanco();
        Assert.Equal(39, c.Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page WHERE page = 17"));
        Assert.Equal("partial", c.Escalar<string>("SELECT index_state FROM book_file"));
        Assert.Equal("page_errors", c.Escalar<string>("SELECT index_error_code FROM book_file"));
        Assert.Equal(1, c.Escalar<int>("SELECT pages_failed FROM book_file"));
        Assert.Equal(39, c.Escalar<int>("SELECT pages_with_text FROM book_file"));
        Assert.Equal(2, Pids(pids).Count); // o worker que caiu e o que terminou
        await AssertNenhumVivoAsync(Pids(pids));
        BibliotecaDeIndice.AssertIndiceIntegro(c);
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Queda_em_toda_pagina_esgota_os_reinicios_o_livro_entra_com_extracao_falhou_sem_nenhuma_pagina_e_nenhum_processo_sobra()
    {
        var (resultado, pids) = await ImportarComSondaAsync(null, "--falso-extrair-veneno", "morre", "0", "40", "{pids}");

        Assert.True(resultado.Sucesso); // a falha do extrator NUNCA derruba a importacao
        Assert.Equal(DesfechoDaImportacao.Importado, resultado.Valor.Desfecho);
        Assert.Equal(SituacaoTexto.ExtracaoFalhou, resultado.Valor.Livro.SituacaoTexto);
        using var c = _ambiente.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Equal("error", c.Escalar<string>("SELECT index_state FROM book_file"));
        Assert.Equal("extractor_crash", c.Escalar<string>("SELECT index_error_code FROM book_file"));
        Assert.Equal(4, Pids(pids).Count); // 1 + 3 reinicios, nem um a mais
        await AssertNenhumVivoAsync(Pids(pids));
        BibliotecaDeIndice.AssertIndiceIntegro(c);
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Queda_antes_de_inspecionar_o_pdf_e_repetida_e_o_livro_sai_ok_completo()
    {
        var marca = Path.Combine(_ambiente.Disco.Raiz, "marca-de-queda.txt");

        var (resultado, pids) = await ImportarComSondaAsync(null, "--falso-extrair-morre-antes-da-inspecao", marca, "40", "{pids}");

        Assert.Equal(SituacaoTexto.Ok, resultado.Valor.Livro.SituacaoTexto);
        Assert.Equal(40, _ambiente.AbrirBanco().Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Equal(2, Pids(pids).Count); // o que caiu e o segundo, que terminou
        await AssertNenhumVivoAsync(Pids(pids));
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Queda_depois_da_ultima_pagina_e_antes_da_mensagem_final_nao_perde_nada_e_nao_reinicia()
    {
        var (resultado, pids) = await ImportarComSondaAsync(null, "--falso-extrair-morre-antes-do-fim", "40", "{pids}");

        Assert.Equal(SituacaoTexto.Ok, resultado.Valor.Livro.SituacaoTexto);
        Assert.Equal(40, _ambiente.AbrirBanco().Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Single(Pids(pids));
        await AssertNenhumVivoAsync(Pids(pids));
    }

    [Fact]
    public async Task Worker_travado_estoura_o_prazo_sem_mensagem_e_e_morto_o_livro_e_coerente_e_nenhum_processo_sobra()
    {
        var (resultado, pids) = await ImportarComSondaAsync(TimeSpan.FromSeconds(2), "--falso-extrair-veneno", "trava", "5", "40", "{pids}");

        Assert.True(resultado.Sucesso);
        var situacao = resultado.Valor.Livro.SituacaoTexto;
        using var c = _ambiente.AbrirBanco();
        var paginas = c.Escalar<int>("SELECT count(*) FROM document_page");
        Assert.Equal(SituacaoTexto.Parcial, situacao); // o app localizou a pagina que travou (a 5) e seguiu sem ela
        Assert.Equal(39, paginas);
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page WHERE page = 5"));
        Assert.NotEmpty(Pids(pids));
        await AssertNenhumVivoAsync(Pids(pids));
        BibliotecaDeIndice.AssertIndiceIntegro(c);
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Cancelar_com_o_worker_no_meio_nao_deixa_livro_indice_arquivo_staging_nem_processo()
    {
        var pids = ArquivoDePids();
        using var cancelamento = new CancellationTokenSource();
        var sonda = ExecutaveisDeTeste.ClienteFalsoDeExtracao(null, null, "--falso-extrair-trava", "2", pids);
        var inspetor = new InspetorFixo(5);
        var importar = _ambiente.ImportarComTexto(extrator: inspetor, paginas: sonda);
        var caminho = Pdf("quarenta-paginas.pdf");

        var tarefa = importar.ExecutarAsync(caminho, cancelamento.Token);
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => File.Exists(pids), TimeSpan.FromSeconds(30)), "a Sonda nao chegou a travar");
        await cancelamento.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tarefa);

        using var c = _ambiente.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM book"));
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Empty(_ambiente.PdfsGerenciados());
        await AssertNenhumVivoAsync(Pids(pids));
        _ambiente.AssertConsistente(0);
    }

    [Fact]
    public async Task Cancelar_depois_da_extracao_e_antes_do_commit_desfaz_livro_e_indice_juntos()
    {
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Lancar(Passo.DepoisDeAdicionar, new OperationCanceledException()) };
        var importar = _ambiente.ImportarComTexto(ganchos);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => importar.ExecutarAsync(Pdf("quarenta-paginas.pdf"), CancellationToken.None));

        using var c = _ambiente.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page"));
        BibliotecaDeIndice.AssertIndiceIntegro(c);
        _ambiente.AssertConsistente(0);
    }

    [Fact]
    public async Task Falha_antes_do_commit_com_indice_pronto_desfaz_livro_indice_e_arquivo()
    {
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Lancar(Passo.AntesDoCommit, new FalhaDePersistenciaException("disco")) };
        var importar = _ambiente.ImportarComTexto(ganchos);

        var resultado = await importar.ExecutarAsync(Pdf("quarenta-paginas.pdf"), CancellationToken.None);

        Assert.True(resultado.Falhou);
        using var c = _ambiente.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page"));
        _ambiente.AssertConsistente(0);
    }

    // ---------------------------------------------------------------- reindexacao

    [Fact]
    public async Task Livro_com_extracao_falhou_e_reindexado_depois_com_o_worker_bom_e_passa_a_ok()
    {
        var (resultado, pids) = await ImportarComSondaAsync(null, "--falso-extrair-veneno", "morre", "0", "40", "{pids}");
        var livro = resultado.Valor.Livro;
        Assert.Equal(SituacaoTexto.ExtracaoFalhou, livro.SituacaoTexto);

        var r = await _ambiente.Reindexar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(SituacaoTexto.Ok, r.Valor.Situacao);
        Assert.Equal(40, _ambiente.AbrirBanco().Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Equal(SituacaoTexto.Ok, (await _ambiente.Consultas.ObterAsync(livro.Id, CancellationToken.None))!.SituacaoTexto);
        await AssertNenhumVivoAsync(Pids(pids));
    }

    [Fact]
    public async Task Reindexar_com_o_worker_quebrado_mantem_o_indice_que_funciona()
    {
        var livro = (await _ambiente.ImportarComTexto().ExecutarAsync(Pdf("quarenta-paginas.pdf"), CancellationToken.None)).Valor.Livro;
        var pids = ArquivoDePids();
        var quebrado = ExecutaveisDeTeste.ClienteFalsoDeExtracao(null, null, "--falso-extrair-veneno", "morre", "0", "40", pids);

        var r = await _ambiente.Reindexar(quebrado).ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.True(r.Valor.IndiceAnteriorMantido);
        using var c = _ambiente.AbrirBanco();
        Assert.Equal(40, c.Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Equal("completed", c.Escalar<string>("SELECT index_state FROM book_file"));
        Assert.Equal(SituacaoTexto.Ok, (await _ambiente.Consultas.ObterAsync(livro.Id, CancellationToken.None))!.SituacaoTexto);
        await AssertNenhumVivoAsync(Pids(pids));
    }

    [Fact]
    public async Task Reindexar_com_extrator_em_que_TODAS_as_paginas_falham_mantem_o_indice_e_o_estado_antigos()
    {
        // E5-3 (R1 do Newt): falha total tem PaginasComTexto = 0 (nao nulo) e a guarda antiga so protegia a queda do extrator.
        var livro = (await _ambiente.ImportarComTexto().ExecutarAsync(Pdf("quarenta-paginas.pdf"), CancellationToken.None)).Valor.Livro;
        string TextosAntes()
        {
            using var antes = _ambiente.AbrirBanco();
            return string.Join("|", antes.Colunas("SELECT text_index FROM document_page ORDER BY id"));
        }

        var antigos = TextosAntes();

        var r = await _ambiente.Reindexar(new ExtratorQueFalhaTodas(40)).ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.True(r.Valor.IndiceAnteriorMantido);
        using var c = _ambiente.AbrirBanco();
        Assert.Equal(40, c.Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Equal("completed", c.Escalar<string>("SELECT index_state FROM book_file"));
        Assert.Equal(antigos, TextosAntes());
        Assert.Equal(SituacaoTexto.Ok, (await _ambiente.Consultas.ObterAsync(livro.Id, CancellationToken.None))!.SituacaoTexto);
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Aviso_nunca_usar_INSERT_OR_REPLACE_em_document_page_o_FTS_externo_diverge_e_o_integrity_check_acusa()
    {
        // Com recursive_triggers=OFF (padrao e o do app), REPLACE apaga a linha antiga SEM disparar o gatilho de delete: o FTS guarda o texto velho.
        using var b = new BibliotecaDeIndice();
        var livro = await b.SemearAsync(3);
        await b.IndexarAsync(livro, [new PaginaIndexada(1, "texto antigo"), new PaginaIndexada(2, "outro")]);
        using var c = b.Abrir();
        b.AssertIndiceIntegro();

        c.Executar(
            "INSERT OR REPLACE INTO document_page (id, book_file_id, page, status, text_raw, text_index, char_count) " +
            "SELECT id, book_file_id, page, status, text_raw, 'texto novo', 10 FROM document_page WHERE page = 1");

        var erro = Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(
            () => c.Executar("INSERT INTO document_page_fts (document_page_fts, rank) VALUES ('integrity-check', 1)"));
        Assert.Contains("malformed", erro.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class ExtratorQueFalhaTodas(int paginas) : IExtratorDePaginas
    {
        public string Identificador => "falha-total-de-teste";

        public async Task<Resultado<ResumoDaExtracao>> ExtrairAsync(
            string caminhoPdf, OpcoesDeExtracao opcoes, Func<PaginaExtraida, CancellationToken, ValueTask> aoReceberPagina, CancellationToken ct)
        {
            for (var n = 1; n <= paginas; n++)
            {
                await aoReceberPagina(new PaginaExtraida(n, SituacaoDaLeituraDaPagina.Falhou, string.Empty, new IndicadoresDaPagina(0, 0, false, 0), "falha_de_teste"), ct);
            }

            return Resultado<ResumoDaExtracao>.Ok(new ResumoDaExtracao(new InspecaoPdf(ClasseDoPdf.Ok, paginas, null, true, null), paginas, "teste"));
        }
    }

    [Fact]
    public async Task Reindexar_com_o_pdf_sumido_da_biblioteca_mantem_o_indice_e_avisa_com_erro_tipado()
    {
        var livro = (await _ambiente.ImportarComTexto().ExecutarAsync(Pdf("quarenta-paginas.pdf"), CancellationToken.None)).Valor.Livro;
        File.Delete(_ambiente.Armazenamento.ResolverCaminho(livro.ArquivoRelativo).Valor);

        var r = await _ambiente.Reindexar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(40, _ambiente.AbrirBanco().Escalar<int>("SELECT count(*) FROM document_page"));
    }

    [Fact]
    public async Task Remover_o_livro_leva_o_indice_junto_e_o_fts_continua_integro()
    {
        var importar = _ambiente.ImportarComTexto();
        var a = (await importar.ExecutarAsync(Pdf("quarenta-paginas.pdf"), CancellationToken.None)).Valor.Livro;
        await importar.ExecutarAsync(Pdf("texto-simples.pdf"), CancellationToken.None);

        var remover = await _ambiente.Remover().ExecutarAsync(a.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        Assert.True(remover.Sucesso);
        using var c = _ambiente.AbrirBanco();
        Assert.Equal(1, c.Escalar<int>("SELECT count(*) FROM document_page"));
        Assert.Empty(c.Colunas("SELECT rowid FROM document_page_fts WHERE document_page_fts MATCH 'termo17unico'"));
        BibliotecaDeIndice.AssertIndiceIntegro(c);
    }

    // ---------------------------------------------------------------- recuperacao na partida

    [Fact]
    public async Task Recuperacao_na_partida_volta_livros_em_running_para_nao_indexado_apaga_so_as_paginas_e_preserva_anotacoes()
    {
        using var b = new BibliotecaDeIndice();
        var interrompido = await b.SemearAsync(20);
        var intacto = await b.SemearAsync(20);
        await b.IndexarAsync(intacto, BibliotecaDeIndice.Paginas(10));
        using (var c = b.Abrir())
        {
            // Estado que SO uma versao futura do app (ou um crash no meio de um lote) deixaria: running com paginas pela metade e anotacoes.
            var arquivo = b.ArquivoDe(interrompido);
            for (var p = 1; p <= 7; p++)
            {
                Semente.Pagina(c, arquivo, p, $"parcial {p}");
            }

            c.Executar("UPDATE book_file SET index_state = 'running' WHERE id = @f", ("@f", arquivo));
            var destaque = Semente.Destaque(c, interrompido.Id.ToString(), 3);
            Semente.Nota(c, interrompido.Id.ToString(), 3, destaque);
            Semente.Marcador(c, interrompido.Id.ToString(), 4);
        }

        var recuperados = new RecuperacaoDoIndiceInterrompido(b.Banco.Fabrica, NullLogger<RecuperacaoDoIndiceInterrompido>.Instance).Executar();

        Assert.Equal(1, recuperados);
        using var conexao = b.Abrir();
        Assert.Equal(SituacaoTexto.NaoIndexado, (await b.Consultas.ObterAsync(interrompido.Id, CancellationToken.None))!.SituacaoTexto);
        Assert.Equal("not_started", conexao.Escalar<string>("SELECT index_state FROM book_file WHERE id = @f", ("@f", b.ArquivoDe(interrompido))));
        Assert.Equal(0, conexao.Escalar<int>("SELECT count(*) FROM document_page WHERE book_file_id = @f", ("@f", b.ArquivoDe(interrompido))));
        Assert.Equal(10, conexao.Escalar<int>("SELECT count(*) FROM document_page WHERE book_file_id = @f", ("@f", b.ArquivoDe(intacto))));
        Assert.Equal(SituacaoTexto.Ok, (await b.Consultas.ObterAsync(intacto.Id, CancellationToken.None))!.SituacaoTexto);
        Assert.Equal(1, conexao.Escalar<int>("SELECT count(*) FROM highlight"));
        Assert.Equal(1, conexao.Escalar<int>("SELECT count(*) FROM note"));
        Assert.Equal(1, conexao.Escalar<int>("SELECT count(*) FROM bookmark"));
        b.AssertIndiceIntegro();

        // Idempotente: uma segunda partida nao acha mais nada.
        Assert.Equal(0, new RecuperacaoDoIndiceInterrompido(b.Banco.Fabrica, NullLogger<RecuperacaoDoIndiceInterrompido>.Instance).Executar());
    }

    [Fact]
    public void Recuperacao_em_banco_sem_livros_interrompidos_nao_faz_nada()
    {
        using var b = new BibliotecaDeIndice();

        Assert.Equal(0, new RecuperacaoDoIndiceInterrompido(b.Banco.Fabrica, NullLogger<RecuperacaoDoIndiceInterrompido>.Instance).Executar());
    }

    private sealed class InspetorFixo(int paginas) : IExtratorTexto
    {
        public Task<Resultado<InspecaoPdf>> InspecionarAsync(string caminhoPdf, CancellationToken ct) =>
            Task.FromResult(Resultado<InspecaoPdf>.Ok(new InspecaoPdf(ClasseDoPdf.Ok, paginas, null, true, null)));
    }
}
