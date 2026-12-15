using Alexandria.Application.Backup;
using Alexandria.Application.Backup.Guardas;
using Alexandria.Application.Busca;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Alexandria.Infrastructure.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>
/// E5-5 sobre a biblioteca de verdade (SQLite com FTS5, pastas, armazenamento) e um extrator de paginas FALSO controlavel (versao, falha, bloqueio): a fila de
/// reindexacao por versao, a nova tentativa de ExtracaoFalhou, o indice bom que nunca se perde, PDF ausente, cancelamento, backup e duas filas ao mesmo tempo.
/// Os livros entram pela importacao com o worker real e PDFs sinteticos; nenhum PDF da amostra e tocado.
/// </summary>
public sealed class ReindexacaoNoBancoTests : IDisposable
{
    private static readonly OpcoesDaReindexacao Rapida = new() { PausaEntreLivros = TimeSpan.Zero, PausaSeRecusado = TimeSpan.FromMilliseconds(5) };

    private readonly AmbienteDeImportacao _ambiente = new();
    private readonly ExtratorDeTextoFalso _extrator = new();
    private readonly CoordenadorDeBackup _coordenador = new();
    private readonly ConsultasDoIndice _indice;

    public ReindexacaoNoBancoTests()
    {
        _indice = new ConsultasDoIndice(_ambiente.Fabrica);
    }

    public void Dispose() => _ambiente.Dispose();

    // ---------- montagem ----------

    private async Task<Livro> ImportarAsync(string pdf = "quarenta-paginas.pdf", IExtratorDePaginas? extrator = null)
    {
        var fixture = PdfsSinteticos.Obter(pdf);
        var origem = _ambiente.Disco.CriarOrigem(fixture.Nome, fixture.Bytes);
        var resultado = await _ambiente.ImportarComTexto(paginas: extrator).ExecutarAsync(origem, CancellationToken.None);
        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : resultado.Erro.Mensagem);
        var livro = resultado.Valor.Livro;
        _extrator.Totais[CaminhoDe(livro)] = livro.TotalPaginas;
        return livro;
    }

    private string CaminhoDe(Livro livro) => _ambiente.Armazenamento.ResolverCaminho(livro.ArquivoRelativo).Valor;

    private ReindexarBiblioteca Fila(bool comGuarda = false, ExtratorDeTextoFalso? extrator = null)
    {
        extrator ??= _extrator;
        IExtrairEIndexarLivro indexar = _ambiente.Reindexar(extrator);
        if (comGuarda)
        {
            indexar = new ExtrairEIndexarLivroGuardado(indexar, _coordenador);
        }

        return new ReindexarBiblioteca(
            _indice, indexar, extrator, new NormalizadorDeTexto(), _coordenador, TimeProvider.System, NullLogger<ReindexarBiblioteca>.Instance, Rapida);
    }

    private void EnvelhecerONormalizador()
    {
        using var c = _ambiente.AbrirBanco();
        c.Executar("UPDATE book_file SET normalizer_version = normalizer_version - 1 WHERE index_state IN ('completed','partial','no_text')");
    }

    private string Campo(Livro livro, string coluna)
    {
        using var c = _ambiente.AbrirBanco();
        return c.Escalar<string>($"SELECT CAST({coluna} AS TEXT) FROM book_file WHERE book_id = @b", ("@b", livro.Id.ToString())) ?? "<nulo>";
    }

    private List<int> Achar(Livro livro, string expressao)
    {
        using var c = _ambiente.AbrirBanco();
        var arquivo = c.Escalar<string>("SELECT id FROM book_file WHERE book_id = @b", ("@b", livro.Id.ToString()))!;
        return BibliotecaDeIndice.Buscar(c, arquivo, expressao);
    }

    private void AssertFtsIntegro()
    {
        using var c = _ambiente.AbrirBanco();
        BibliotecaDeIndice.AssertIndiceIntegro(c);
    }

    // ---------- leitura barata da linha do indice ----------

    [Fact]
    public async Task Situacoes_trazem_estado_causa_e_versoes_de_cada_livro_em_ordem_de_importacao()
    {
        var bom = await ImportarAsync("quarenta-paginas.pdf");
        var falho = await ImportarAsync("texto-variado.pdf", new ExtratorDeTextoFalso { Modo = ModoDoExtrator.Cair });

        var todas = await _indice.ListarSituacoesAsync(CancellationToken.None);

        Assert.Equal([bom.Id, falho.Id], todas.Select(s => s.Id));
        Assert.Equal(new SituacaoDoIndiceDoLivro(bom.Id, SituacaoTexto.Ok, CausaDoIndice.Nenhuma, "pdfium", "157.0.8100", NormalizadorDeTexto.Versao), todas[0]);
        Assert.Equal(new SituacaoDoIndiceDoLivro(falho.Id, SituacaoTexto.ExtracaoFalhou, CausaDoIndice.ExtratorCaiu, null, null, null), todas[1]);
        Assert.Equal(todas[1], await _indice.ObterSituacaoAsync(falho.Id, CancellationToken.None));
        Assert.Null(await _indice.ObterSituacaoAsync(LivroId.Novo(DateTimeOffset.UtcNow), CancellationToken.None));
    }

    [Fact]
    public async Task Causa_da_falha_pelo_caso_de_uso_de_verdade_sem_nenhuma_consulta_fts()
    {
        var falho = await ImportarAsync(extrator: new ExtratorDeTextoFalso { Modo = ModoDoExtrator.Cair });
        var busca = new BuscarNoLivro(new ConstrutorDeConsultaFts(), _indice, NullLogger<BuscarNoLivro>.Instance);

        Assert.Equal(CausaDoIndice.ExtratorCaiu, await busca.CausaDaFalhaDeLeituraAsync(falho.Id, CancellationToken.None));
        Assert.Equal(CausaDoIndice.Nenhuma, await busca.CausaDaFalhaDeLeituraAsync(LivroId.Novo(DateTimeOffset.UtcNow), CancellationToken.None));
    }

    // ---------- versao antiga reindexa ----------

    [Fact]
    public async Task Livro_recem_importado_esta_em_dia_e_a_fila_nao_toca_em_nada()
    {
        await ImportarAsync();

        var resumo = await Fila().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(ResumoDaReindexacao.Vazio, resumo);
        Assert.Empty(_extrator.Chamadas);
    }

    [Fact]
    public async Task Normalizador_antigo_reindexa_troca_o_texto_atualiza_a_versao_e_o_fts_fica_integro()
    {
        var livro = await ImportarAsync();
        Assert.Equal([17], Achar(livro, "termo17unico"));
        EnvelhecerONormalizador();

        var resumo = await Fila().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(new ResumoDaReindexacao(1, 1, 0, 0, 0, 0, false), resumo);
        Assert.Equal(NormalizadorDeTexto.Versao.ToString(), Campo(livro, "normalizer_version"));
        Assert.Empty(Achar(livro, "termo17unico")); // o texto novo substituiu o antigo
        Assert.Equal([17], Achar(livro, "marcador17"));
        Assert.Equal("40", Campo(livro, "pages_with_text"));
        Assert.Equal("completed", Campo(livro, "index_state"));
        AssertFtsIntegro();
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Extrator_mais_antigo_reindexa_e_o_proprio_resultado_deixa_o_livro_em_dia()
    {
        var livro = await ImportarAsync();
        using (var c = _ambiente.AbrirBanco())
        {
            c.Executar("UPDATE book_file SET extractor_version = '156.0.0'");
        }

        var primeira = await Fila().ExecutarAsync(null, CancellationToken.None);
        var segunda = await Fila().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(1, primeira.Reindexados);
        Assert.Equal("157.0.8100", Campo(livro, "extractor_version"));
        Assert.Equal(ResumoDaReindexacao.Vazio, segunda); // em dia: a abertura seguinte nao refaz
        Assert.Single(_extrator.Chamadas);
        AssertFtsIntegro();
    }

    [Fact]
    public async Task Indice_feito_por_versao_MAIS_NOVA_nao_e_rebaixado()
    {
        var livro = await ImportarAsync();
        using (var c = _ambiente.AbrirBanco())
        {
            c.Executar("UPDATE book_file SET extractor_version = '999.0.0', normalizer_version = normalizer_version + 5");
        }

        var resumo = await Fila().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(ResumoDaReindexacao.Vazio, resumo);
        Assert.Equal([17], Achar(livro, "termo17unico"));
    }

    // ---------- DEC-045: dobra de letras, normalizador v1 -> v2 ----------

    [Fact]
    public async Task Indice_da_versao_1_nao_acha_soren_e_a_reindexacao_para_a_versao_2_passa_a_achar_com_o_fts_integro()
    {
        var livro = await ImportarAsync();
        using (var c = _ambiente.AbrirBanco())
        {
            // O estado de um indice feito pela versao 1: texto sem a dobra e normalizer_version = 1.
            c.Executar(
                "UPDATE document_page SET text_index = 'S' || char(248) || 'ren ' || char(321) || char(243) || 'd' || char(378) || ' ' || char(305) || 'nic' || char(305) || 'o muito texto' WHERE page = 5");
            c.Executar("UPDATE book_file SET normalizer_version = 1");
        }

        var busca = new BuscarNoLivro(new ConstrutorDeConsultaFts(), _indice, NullLogger<BuscarNoLivro>.Instance);
        async Task<List<int>> PaginasAsync(string texto) =>
            [.. (await busca.ExecutarAsync(livro.Id, texto, 50, CancellationToken.None)).OcorrenciasPorPagina.Select(o => o.Pagina)];

        Assert.Empty(await PaginasAsync("soren")); // o indice antigo guarda "S\u00F8ren": a consulta dobrada nao o acha
        _extrator.TextoDaPagina = n => n == 5 ? "S\u00F8ren \u0141\u00F3d\u017A \u0131nic\u0131o muito texto" : null;

        var resumo = await Fila().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(1, resumo.Reindexados);
        Assert.Equal("2", Campo(livro, "normalizer_version"));
        Assert.Equal([5], await PaginasAsync("soren"));
        Assert.Equal([5], await PaginasAsync("S\u00F8ren"));
        Assert.Equal([5], await PaginasAsync("lodz"));
        Assert.Equal([5], await PaginasAsync("inicio"));
        Assert.Equal([5], await PaginasAsync("\u0131nic\u0131o"));
        AssertFtsIntegro();
    }

    // ---------- falha: uma tentativa, indice bom preservado ----------

    [Fact]
    public async Task Falha_na_versao_nova_mantem_o_indice_bom_inteiro_e_tenta_o_livro_uma_vez_por_abertura()
    {
        var livro = await ImportarAsync();
        EnvelhecerONormalizador();
        var antes = (Campo(livro, "normalizer_version"), Campo(livro, "indexed_at"), Campo(livro, "pages_with_text"));
        var quebrado = new ExtratorDeTextoFalso { Modo = ModoDoExtrator.Cair, Totais = _extrator.Totais };

        var abertura1 = await Fila(extrator: quebrado).ExecutarAsync(null, CancellationToken.None);
        var tentativasNaAbertura1 = quebrado.Chamadas.Count;

        Assert.Equal(new ResumoDaReindexacao(1, 0, 1, 1, 0, 0, false), abertura1);
        Assert.Equal([17], Achar(livro, "termo17unico")); // o indice bom continua achando
        Assert.Equal("completed", Campo(livro, "index_state"));
        Assert.Equal(antes, (Campo(livro, "normalizer_version"), Campo(livro, "indexed_at"), Campo(livro, "pages_with_text")));
        Assert.Equal("<nulo>", Campo(livro, "index_error_code"));
        AssertFtsIntegro();

        // Segunda abertura: tenta DE NOVO, uma vez (ainda e versao antiga); e, funcionando, enfim refaz.
        var abertura2 = await Fila(extrator: quebrado).ExecutarAsync(null, CancellationToken.None);
        Assert.Equal(2 * tentativasNaAbertura1, quebrado.Chamadas.Count);
        Assert.Equal(1, abertura2.IndicesMantidos);
        var abertura3 = await Fila().ExecutarAsync(null, CancellationToken.None);
        Assert.Equal(1, abertura3.Reindexados);
        Assert.Equal([17], Achar(livro, "marcador17"));
        AssertFtsIntegro();
    }

    [Fact]
    public async Task Livro_em_extracao_falhou_e_reindexado_quando_o_extrator_volta()
    {
        var livro = await ImportarAsync(extrator: new ExtratorDeTextoFalso { Modo = ModoDoExtrator.Cair });
        Assert.Equal("error", Campo(livro, "index_state"));
        Assert.Equal("extractor_crash", Campo(livro, "index_error_code"));

        var resumo = await Fila().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(new ResumoDaReindexacao(1, 1, 0, 0, 0, 0, false), resumo);
        Assert.Equal("completed", Campo(livro, "index_state"));
        Assert.Equal("<nulo>", Campo(livro, "index_error_code"));
        Assert.Equal([17], Achar(livro, "marcador17"));
        AssertFtsIntegro();
    }

    [Fact]
    public async Task Falha_persistente_continua_falha_com_a_causa_registrada_e_nao_vira_laco()
    {
        var livro = await ImportarAsync(extrator: new ExtratorDeTextoFalso { Modo = ModoDoExtrator.Cair });
        var quebrado = new ExtratorDeTextoFalso { Modo = ModoDoExtrator.Cair, Totais = _extrator.Totais };

        var resumo = await Fila(extrator: quebrado).ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(new ResumoDaReindexacao(1, 0, 1, 0, 0, 0, false), resumo);
        Assert.Equal("error", Campo(livro, "index_state"));
        Assert.Equal("extractor_crash", Campo(livro, "index_error_code"));
        Assert.Equal("<nulo>", Campo(livro, "pages_with_text")); // nada foi lido ate o fim: sem contadores
        using var c = _ambiente.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page"));
        AssertFtsIntegro();
    }

    // ---------- PDF ausente ----------

    [Fact]
    public async Task Pdf_ausente_pula_o_livro_sem_marcar_falha_e_sem_tocar_no_indice()
    {
        var ausente = await ImportarAsync("quarenta-paginas.pdf");
        var presente = await ImportarAsync("texto-variado.pdf");
        EnvelhecerONormalizador();
        File.Delete(CaminhoDe(ausente));
        var antes = (Campo(ausente, "index_state"), Campo(ausente, "normalizer_version"));

        var resumo = await Fila().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(new ResumoDaReindexacao(2, 1, 0, 0, 1, 0, false), resumo);
        Assert.Equal(antes, (Campo(ausente, "index_state"), Campo(ausente, "normalizer_version")));
        Assert.Equal([17], Achar(ausente, "termo17unico")); // o indice antigo continua servindo a busca
        Assert.Equal(NormalizadorDeTexto.Versao.ToString(), Campo(presente, "normalizer_version"));
        AssertFtsIntegro();
    }

    // ---------- cancelamento ----------

    [Fact]
    public async Task Cancelar_no_meio_da_extracao_deixa_o_indice_antigo_intacto_e_o_fts_integro()
    {
        var livro = await ImportarAsync();
        EnvelhecerONormalizador();
        var travado = new ExtratorDeTextoFalso { Modo = ModoDoExtrator.Bloquear, Totais = _extrator.Totais };
        using var cts = new CancellationTokenSource();

        var fila = Fila(extrator: travado).ExecutarAsync(null, cts.Token);
        await travado.Comecou.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await cts.CancelAsync();
        var resumo = await fila.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.True(resumo.Cancelada);
        Assert.Equal([17], Achar(livro, "termo17unico"));
        Assert.Equal((NormalizadorDeTexto.Versao - 1).ToString(), Campo(livro, "normalizer_version"));
        AssertFtsIntegro();
    }

    // ---------- backup em andamento ----------

    [Fact]
    public async Task Backup_em_andamento_adia_a_fila_nada_muda_no_banco_e_ao_terminar_ela_reindexa()
    {
        var livro = await ImportarAsync();
        EnvelhecerONormalizador();
        var operacao = _coordenador.Iniciar(TipoDeOperacaoDeBackup.Backup).Valor;

        var fila = Fila(comGuarda: true).ExecutarAsync(null, CancellationToken.None);
        await Task.Delay(300);

        Assert.False(fila.IsCompleted);
        Assert.Empty(_extrator.Chamadas);
        Assert.Equal((NormalizadorDeTexto.Versao - 1).ToString(), Campo(livro, "normalizer_version"));

        operacao.Concluir();
        var resumo = await fila.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(1, resumo.Reindexados);
        Assert.Equal([17], Achar(livro, "marcador17"));
        AssertFtsIntegro();
    }

    // ---------- duas filas / ordem ----------

    [Fact]
    public async Task Duas_filas_ao_mesmo_tempo_no_mesmo_banco_deixam_cada_livro_inteiro_e_o_fts_integro()
    {
        var a = await ImportarAsync("quarenta-paginas.pdf");
        var b = await ImportarAsync("texto-variado.pdf");
        EnvelhecerONormalizador();

        var resumos = await Task.WhenAll(
            Task.Run(() => Fila().ExecutarAsync(null, CancellationToken.None)),
            Task.Run(() => Fila().ExecutarAsync(null, CancellationToken.None)));

        Assert.All(resumos, r => Assert.Equal(0, r.ComErro)); // cada fila fez a sua; nenhuma travou nem corrompeu
        Assert.Equal([17], Achar(a, "marcador17"));
        Assert.Equal(b.TotalPaginas.ToString(), Campo(b, "pages_with_text"));
        Assert.Equal(NormalizadorDeTexto.Versao.ToString(), Campo(a, "normalizer_version"));
        Assert.Equal(NormalizadorDeTexto.Versao.ToString(), Campo(b, "normalizer_version"));
        using var c = _ambiente.AbrirBanco();
        Assert.Equal(a.TotalPaginas + b.TotalPaginas, c.Escalar<int>("SELECT count(*) FROM document_page"));
        AssertFtsIntegro();
        _ambiente.AssertConsistente(2);
    }

    [Fact]
    public async Task A_fila_segue_a_ordem_de_importacao_e_so_um_livro_e_lido_por_vez()
    {
        var a = await ImportarAsync("quarenta-paginas.pdf");
        var b = await ImportarAsync("texto-variado.pdf");
        EnvelhecerONormalizador();

        await Fila().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal([CaminhoDe(a), CaminhoDe(b)], _extrator.Chamadas);
        Assert.Equal(1, _extrator.MaximoSimultaneo);
    }

    // ---------- extrator falso ----------

    public enum ModoDoExtrator
    {
        Boa,
        Cair,
        Bloquear,
    }

    private sealed class ExtratorDeTextoFalso : IExtratorDePaginas
    {
        private readonly object _trava = new();
        private int _simultaneos;

        public string Identificador => MotoresDeExtracao.Pdfium;

        public ModoDoExtrator Modo { get; set; } = ModoDoExtrator.Boa;

        public Dictionary<string, int> Totais { get; init; } = [];

        /// <summary>Troca o texto de uma pagina (padrao: "marcadorNN ...").</summary>
        public Func<int, string?>? TextoDaPagina { get; set; }

        public List<string> Chamadas { get; } = [];

        public int MaximoSimultaneo { get; private set; }

        public TaskCompletionSource Comecou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<Resultado<ResumoDaExtracao>> ExtrairAsync(
            string caminhoPdf, OpcoesDeExtracao opcoes, Func<PaginaExtraida, CancellationToken, ValueTask> aoReceberPagina, CancellationToken ct)
        {
            lock (_trava)
            {
                Chamadas.Add(caminhoPdf);
                MaximoSimultaneo = Math.Max(MaximoSimultaneo, ++_simultaneos);
            }

            try
            {
                Comecou.TrySetResult();
                switch (Modo)
                {
                    case ModoDoExtrator.Cair:
                        return Resultado<ResumoDaExtracao>.Falha(new Erro(CodigosDeErro.Extracao.ExtratorCaiu, "caiu"));
                    case ModoDoExtrator.Bloquear:
                        await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
                        break;
                }

                await Task.Yield();
                var total = Totais.TryGetValue(caminhoPdf, out var t) ? t : throw new InvalidOperationException("total de paginas nao registrado para o PDF");
                for (var n = opcoes.PrimeiraPagina; n <= total; n++)
                {
                    var texto = TextoDaPagina?.Invoke(n) ?? $"marcador{n:D2} palavras suficientes para a pagina entrar no indice";
                    await aoReceberPagina(
                        new PaginaExtraida(n, SituacaoDaLeituraDaPagina.Ok, texto, new IndicadoresDaPagina(texto.Length, 0, false, 1)), ct).ConfigureAwait(false);
                }

                return Resultado<ResumoDaExtracao>.Ok(new ResumoDaExtracao(new InspecaoPdf(ClasseDoPdf.Ok, total, null, true, null), total, Identificador));
            }
            finally
            {
                lock (_trava)
                {
                    _simultaneos--;
                }
            }
        }
    }
}
