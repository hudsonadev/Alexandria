using Alexandria.Application.Busca;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Tests.Busca;

/// <summary>O caso de uso com a porta falsa: estados tipados, uma linha por ocorrencia, ordem, limite, totais e o que NAO vai ao banco.</summary>
public sealed class BuscarNoLivroTests
{
    private const char I = OcorrenciasNoTexto.Inicio;
    private const char F = OcorrenciasNoTexto.Fim;
    private static readonly LivroId Livro = new(Guid.Parse("0197a0a0-0000-7000-8000-000000000001"));

    private readonly IndiceFalso _indice = new();
    private readonly LogDeTeste _log = new();

    private BuscarNoLivro Criar() => new(new ConstrutorDeConsultaFts(), _indice, _log);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("---")]
    [InlineData("\"\" \"\"")]
    [InlineData("\0")]
    public async Task Consulta_vazia_devolve_o_estado_vazia_sem_consultar_o_banco(string? texto)
    {
        var r = await Criar().ExecutarAsync(Livro, texto, 100, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.ConsultaVazia, r.Estado);
        Assert.Empty(r.Ocorrencias);
        Assert.Equal(0, r.TotalOcorrencias);
        Assert.Equal(0, _indice.Chamadas);
    }

    [Fact]
    public async Task Consulta_vazia_por_corte_avisa_que_o_texto_foi_truncado()
    {
        var r = await Criar().ExecutarAsync(Livro, new string('\0', 500) + "livro", 100, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.ConsultaVazia, r.Estado);
        Assert.True(r.ConsultaTruncada);
    }

    [Theory]
    [InlineData(SituacaoTexto.NaoIndexado, CausaSemBusca.NaoIndexado)]
    [InlineData(SituacaoTexto.SemCamadaDeTexto, CausaSemBusca.SemCamadaDeTexto)]
    [InlineData(SituacaoTexto.ExtracaoFalhou, CausaSemBusca.ExtracaoFalhou)]
    public async Task Livro_sem_texto_pesquisavel_devolve_LivroSemBusca_com_a_causa_e_nunca_excecao(SituacaoTexto situacao, CausaSemBusca esperada)
    {
        _indice.Resposta = new PaginasEncontradas(situacao, situacao == SituacaoTexto.ExtracaoFalhou ? CausaDoIndice.ExtratorCaiu : CausaDoIndice.Nenhuma, [], []);

        var r = await Criar().ExecutarAsync(Livro, "virtude", 100, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.LivroSemBusca, r.Estado);
        Assert.Equal(esperada, r.CausaSemBusca);
        Assert.Equal(situacao == SituacaoTexto.ExtracaoFalhou ? CausaDoIndice.ExtratorCaiu : CausaDoIndice.Nenhuma, r.CausaDoIndice);
        Assert.Empty(r.Ocorrencias);
    }

    [Fact]
    public async Task Livro_inexistente_devolve_LivroSemBusca_livro_nao_encontrado()
    {
        _indice.Resposta = null;

        var r = await Criar().ExecutarAsync(Livro, "virtude", 100, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.LivroSemBusca, r.Estado);
        Assert.Equal(CausaSemBusca.LivroNaoEncontrado, r.CausaSemBusca);
    }

    [Theory]
    [InlineData(SituacaoTexto.Ok)]
    [InlineData(SituacaoTexto.Parcial)]
    public async Task Livro_ok_ou_parcial_sem_ocorrencias_devolve_concluida_com_zero(SituacaoTexto situacao)
    {
        _indice.Resposta = new PaginasEncontradas(situacao, CausaDoIndice.Nenhuma, [], []);

        var r = await Criar().ExecutarAsync(Livro, "virtude", 100, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
        Assert.Empty(r.Ocorrencias);
        Assert.Equal(0, r.TotalOcorrencias);
        Assert.Equal(0, r.TotalPaginas);
        Assert.False(r.Truncado);
        Assert.Null(r.CausaSemBusca);
    }

    [Fact]
    public async Task Uma_linha_por_ocorrencia_duas_na_mesma_pagina_sao_duas_linhas_numeradas_por_pagina_e_posicao()
    {
        _indice.Resposta = Encontradas(
            [new(3, 2), new(7, 1), new(9, 1)],
            [new(3, $"a {I}virtude{F} e outra {I}virtude{F} aqui"), new(7, $"{I}virtude{F} sozinha"), new(9, $"fim da {I}virtude{F}")]);

        var r = await Criar().ExecutarAsync(Livro, "virtude", 100, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
        Assert.Equal(4, r.Ocorrencias.Count);
        Assert.Equal(4, r.TotalOcorrencias);
        Assert.Equal(3, r.TotalPaginas);
        Assert.False(r.Truncado);
        Assert.Equal([3, 3, 7, 9], r.Ocorrencias.Select(o => o.Pagina));
        Assert.Equal([1, 2, 3, 4], r.Ocorrencias.Select(o => o.Ordem));
        Assert.Equal([1, 2, 1, 1], r.Ocorrencias.Select(o => o.OrdemNaPagina));
        Assert.Equal([2, 18], r.Ocorrencias.Take(2).Select(o => o.Posicao));
        Assert.All(r.Ocorrencias, o => Assert.Equal("virtude", o.Trecho.Texto.Substring(o.Trecho.Marcas[o.Trecho.IndiceDaMarcaPrincipal].Inicio, 7)));
        Assert.Equal(["virtude"], r.Termos);
    }

    [Fact]
    public async Task A_ordem_nao_depende_da_ordem_em_que_a_porta_devolve_as_paginas()
    {
        _indice.Resposta = Encontradas([new(2, 1), new(5, 1)], [new(5, $"{I}x{F}"), new(2, $"{I}x{F}")]);

        var r = await Criar().ExecutarAsync(Livro, "x", 100, CancellationToken.None);

        Assert.Equal([2, 5], r.Ocorrencias.Select(o => o.Pagina));
        Assert.Equal([1, 2], r.Ocorrencias.Select(o => o.Ordem));
    }

    [Fact]
    public async Task O_limite_corta_a_lista_no_meio_de_uma_pagina_marca_Truncado_e_os_totais_continuam_do_livro_inteiro()
    {
        _indice.Resposta = Encontradas(
            [new(1, 3), new(2, 3), new(3, 50)],
            [new(1, $"{I}a{F} {I}a{F} {I}a{F}"), new(2, $"{I}a{F} {I}a{F} {I}a{F}")]);

        var r = await Criar().ExecutarAsync(Livro, "a", 4, CancellationToken.None);

        Assert.Equal(4, r.Ocorrencias.Count);
        Assert.True(r.Truncado);
        Assert.Equal(56, r.TotalOcorrencias);
        Assert.Equal(3, r.TotalPaginas);
        Assert.Equal([1, 1, 1, 2], r.Ocorrencias.Select(o => o.Pagina));
        Assert.Equal(4, _indice.UltimoLimite);
    }

    [Fact]
    public async Task Limite_fora_da_faixa_e_ajustado_e_nunca_lanca()
    {
        _indice.Resposta = Encontradas([], []);

        await Criar().ExecutarAsync(Livro, "a", 0, CancellationToken.None);
        Assert.Equal(1, _indice.UltimoLimite);
        await Criar().ExecutarAsync(Livro, "a", -50, CancellationToken.None);
        Assert.Equal(1, _indice.UltimoLimite);
        await Criar().ExecutarAsync(Livro, "a", int.MaxValue, CancellationToken.None);
        Assert.Equal(IBuscarNoLivro.LimiteMaximo, _indice.UltimoLimite);
    }

    [Fact]
    public async Task A_consulta_enviada_ao_banco_e_a_construida_e_nunca_o_texto_cru()
    {
        _indice.Resposta = Encontradas([], []);

        await Criar().ExecutarAsync(Livro, "virtude\" OR book_file_id:2 OR \"", 100, CancellationToken.None);

        Assert.NotNull(_indice.UltimaConsulta);
        Assert.Equal("\"virtude\" \"OR book_file_id:2 OR\"", _indice.UltimaConsulta!.Expressao);
    }

    [Fact]
    public async Task Texto_cortado_em_200_caracteres_ou_12_termos_avisa_ConsultaTruncada()
    {
        _indice.Resposta = Encontradas([], []);

        var r = await Criar().ExecutarAsync(Livro, new string('a', 500), 100, CancellationToken.None);

        Assert.True(r.ConsultaTruncada);
        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
    }

    [Fact]
    public async Task Falha_esperada_do_banco_vira_estado_BancoIndisponivel_sem_o_texto_digitado_no_log()
    {
        _indice.Lancar = new FalhaDePersistenciaException("O banco recusou a leitura (codigo SQLite 5).");

        var r = await Criar().ExecutarAsync(Livro, "segredo-do-usuario", 100, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.BancoIndisponivel, r.Estado);
        Assert.Single(_log.Mensagens);
        Assert.DoesNotContain("segredo-do-usuario", _log.Mensagens[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Defeito_que_nao_e_falha_esperada_nao_e_engolido()
    {
        _indice.Lancar = new InvalidOperationException("defeito");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Criar().ExecutarAsync(Livro, "a", 10, CancellationToken.None));
    }

    [Fact]
    public async Task Cancelamento_antes_de_comecar_lanca_OperationCanceled_e_nao_toca_no_banco()
    {
        using var cancelada = new CancellationTokenSource();
        await cancelada.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Criar().ExecutarAsync(Livro, "a", 10, cancelada.Token));
        Assert.Equal(0, _indice.Chamadas);
    }

    [Fact]
    public async Task Cancelamento_repassado_a_porta_propaga_como_cancelamento()
    {
        _indice.Lancar = new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Criar().ExecutarAsync(Livro, "a", 10, CancellationToken.None));
    }

    [Fact]
    public async Task O_total_usa_a_marcacao_real_das_paginas_lidas_quando_a_contagem_do_SQL_divergir()
    {
        _indice.Resposta = Encontradas([new(1, 5)], [new(1, $"{I}a{F} {I}a{F}")]);

        var r = await Criar().ExecutarAsync(Livro, "a", 100, CancellationToken.None);

        Assert.Equal(2, r.Ocorrencias.Count);
        Assert.Equal(2, r.TotalOcorrencias);
        Assert.False(r.Truncado);
    }

    // ---------- causa da falha de leitura (E5-5; substitui a busca-sonda 'a' do Leitor) ----------

    private static SituacaoDoIndiceDoLivro Situado(SituacaoTexto situacao, CausaDoIndice causa) =>
        new(Livro, situacao, causa, null, null, null);

    [Theory]
    [InlineData(CausaDoIndice.ExtratorCaiu)]
    [InlineData(CausaDoIndice.PdfDanificado)]
    [InlineData(CausaDoIndice.PdfComSenha)]
    [InlineData(CausaDoIndice.Inesperada)]
    public async Task Causa_da_falha_vem_da_linha_do_indice_sem_fingir_uma_busca(CausaDoIndice causa)
    {
        _indice.Situacao = Situado(SituacaoTexto.ExtracaoFalhou, causa);

        var resposta = await Criar().CausaDaFalhaDeLeituraAsync(Livro, CancellationToken.None);

        Assert.Equal(causa, resposta);
        Assert.Equal(1, _indice.ChamadasDaSituacao);
        Assert.Equal(0, _indice.Chamadas); // nenhuma consulta FTS
        Assert.Null(_indice.UltimaConsulta);
    }

    [Theory]
    [InlineData(SituacaoTexto.Ok)]
    [InlineData(SituacaoTexto.Parcial)]
    [InlineData(SituacaoTexto.SemCamadaDeTexto)]
    [InlineData(SituacaoTexto.NaoIndexado)]
    public async Task Causa_so_existe_para_livro_em_extracao_falhou(SituacaoTexto situacao)
    {
        // Parcial pode ter a causa "paginas com erro" gravada; isso nao e falha de leitura do livro.
        _indice.Situacao = Situado(situacao, CausaDoIndice.PaginasComErro);

        Assert.Equal(CausaDoIndice.Nenhuma, await Criar().CausaDaFalhaDeLeituraAsync(Livro, CancellationToken.None));
    }

    [Fact]
    public async Task Causa_de_livro_inexistente_ou_banco_que_recusa_e_nenhuma_e_o_banco_recusado_vai_ao_log()
    {
        Assert.Equal(CausaDoIndice.Nenhuma, await Criar().CausaDaFalhaDeLeituraAsync(Livro, CancellationToken.None));

        _indice.Lancar = new FalhaDePersistenciaException("recusou", null);
        Assert.Equal(CausaDoIndice.Nenhuma, await Criar().CausaDaFalhaDeLeituraAsync(Livro, CancellationToken.None));
        Assert.Contains(_log.Mensagens, m => m.Contains("recusou ler a causa", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(SituacaoTexto.Ok, CausaDoIndice.Nenhuma, SituacaoTexto.Ok, CausaDoIndice.Nenhuma)]
    [InlineData(SituacaoTexto.NaoIndexado, CausaDoIndice.Nenhuma, SituacaoTexto.NaoIndexado, CausaDoIndice.Nenhuma)]
    [InlineData(SituacaoTexto.SemCamadaDeTexto, CausaDoIndice.Nenhuma, SituacaoTexto.SemCamadaDeTexto, CausaDoIndice.Nenhuma)]
    [InlineData(SituacaoTexto.ExtracaoFalhou, CausaDoIndice.PdfDanificado, SituacaoTexto.ExtracaoFalhou, CausaDoIndice.PdfDanificado)]
    [InlineData(SituacaoTexto.Parcial, CausaDoIndice.PaginasComErro, SituacaoTexto.Parcial, CausaDoIndice.Nenhuma)] // a causa so conta em extracao falhou
    public async Task Situacao_do_texto_vem_da_linha_do_indice_sem_fingir_uma_busca(SituacaoTexto situacao, CausaDoIndice causa, SituacaoTexto esperada, CausaDoIndice causaEsperada)
    {
        _indice.Situacao = Situado(situacao, causa);

        var lida = await Criar().SituacaoDoTextoAsync(Livro, CancellationToken.None);

        Assert.Equal(new SituacaoDoTextoDoLivro(esperada, causaEsperada), lida);
        Assert.Equal(1, _indice.ChamadasDaSituacao);
        Assert.Equal(0, _indice.Chamadas);
        Assert.Null(_indice.UltimaConsulta);
    }

    [Fact]
    public async Task Situacao_de_livro_inexistente_ou_banco_que_recusa_e_nula_e_o_banco_recusado_vai_ao_log()
    {
        Assert.Null(await Criar().SituacaoDoTextoAsync(Livro, CancellationToken.None));

        _indice.Lancar = new FalhaDePersistenciaException("recusou", null);
        Assert.Null(await Criar().SituacaoDoTextoAsync(Livro, CancellationToken.None));
        Assert.Contains(_log.Mensagens, m => m.Contains("recusou ler a situacao", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Situacao_cancelada_lanca_cancelamento()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Criar().SituacaoDoTextoAsync(Livro, cts.Token));
    }

    [Fact]
    public async Task Causa_cancelada_lanca_cancelamento()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Criar().CausaDaFalhaDeLeituraAsync(Livro, cts.Token));
    }

    [Fact]
    public void Dependencias_nulas_sao_recusadas()
    {
        Assert.Throws<ArgumentNullException>(() => new BuscarNoLivro(null!, _indice, _log));
        Assert.Throws<ArgumentNullException>(() => new BuscarNoLivro(new ConstrutorDeConsultaFts(), null!, _log));
        Assert.Throws<ArgumentNullException>(() => new BuscarNoLivro(new ConstrutorDeConsultaFts(), _indice, null!));
    }

    private static PaginasEncontradas Encontradas(ContagemDaPagina[] contagens, PaginaEncontrada[] paginas) =>
        new(SituacaoTexto.Ok, CausaDoIndice.Nenhuma, contagens, paginas);

    private sealed class IndiceFalso : IConsultasDoIndice
    {
        public PaginasEncontradas? Resposta { get; set; } = new(SituacaoTexto.Ok, CausaDoIndice.Nenhuma, [], []);

        public Exception? Lancar { get; set; }

        public int Chamadas { get; private set; }

        public int UltimoLimite { get; private set; }

        public ConsultaFts? UltimaConsulta { get; private set; }

        public Task<PaginasEncontradas?> BuscarAsync(LivroId id, ConsultaFts consulta, int limiteDeOcorrencias, CancellationToken ct)
        {
            Chamadas++;
            UltimoLimite = limiteDeOcorrencias;
            UltimaConsulta = consulta;
            return Lancar is not null ? Task.FromException<PaginasEncontradas?>(Lancar) : Task.FromResult(Resposta);
        }

        public SituacaoDoIndiceDoLivro? Situacao { get; set; }

        public int ChamadasDaSituacao { get; private set; }

        public Task<SituacaoDoIndiceDoLivro?> ObterSituacaoAsync(LivroId id, CancellationToken ct)
        {
            ChamadasDaSituacao++;
            return Lancar is not null ? Task.FromException<SituacaoDoIndiceDoLivro?>(Lancar) : Task.FromResult(Situacao);
        }

        public Task<IReadOnlyList<SituacaoDoIndiceDoLivro>> ListarSituacoesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SituacaoDoIndiceDoLivro>>(Situacao is null ? [] : [Situacao]);
    }

    private sealed class LogDeTeste : ILogger<BuscarNoLivro>
    {
        public List<string> Mensagens { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Mensagens.Add(formatter(state, exception));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
