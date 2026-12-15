using Alexandria.Application.Busca;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Tests.Busca;

/// <summary>
/// E5-4, parte 1: o que o Leitor precisa do contrato da busca e que o E5-3 nao expunha (contagem por pagina do livro inteiro para a regua, dados do estado
/// parcial, prefixo no ultimo termo, limite da lista). O que o E5-3 ja garantia (estados, ordem, limite) continua em <see cref="BuscarNoLivroTests"/>.
/// </summary>
public sealed class ContratoDaBuscaDoLeitorTests
{
    private const char I = OcorrenciasNoTexto.Inicio;
    private const char F = OcorrenciasNoTexto.Fim;
    private static readonly LivroId Livro = new(Guid.Parse("0197a0a0-0000-7000-8000-000000000002"));

    private readonly IndiceFalso _indice = new();

    private BuscarNoLivro Criar() => new(new ConstrutorDeConsultaFts(), _indice, NullLogger<BuscarNoLivro>.Instance);

    [Fact]
    public void O_limite_da_lista_do_Leitor_e_200_e_o_padrao_do_contrato_continua_500()
    {
        Assert.Equal(200, IBuscarNoLivro.LimiteDaListaDoLeitor);
        Assert.Equal(500, IBuscarNoLivro.LimitePadrao);
        Assert.Equal(2000, IBuscarNoLivro.LimiteMaximo);
        Assert.InRange(IBuscarNoLivro.LimiteDaListaDoLeitor, 1, IBuscarNoLivro.LimiteMaximo);
    }

    [Fact]
    public async Task A_regua_recebe_a_contagem_de_TODAS_as_paginas_do_livro_mesmo_com_a_lista_cortada_em_200()
    {
        // 300 paginas com 2 ocorrencias cada: a lista leva 200 ocorrencias (100 paginas), a regua leva as 300 paginas.
        var contagens = Enumerable.Range(1, 300).Select(p => new ContagemDaPagina(p, 2)).ToArray();
        var textos = contagens.Take(100).Select(c => new PaginaEncontrada(c.Pagina, $"{I}que{F} e {I}que{F}")).ToArray();
        _indice.Resposta = new PaginasEncontradas(SituacaoTexto.Ok, CausaDoIndice.Nenhuma, contagens, textos);

        var r = await Criar().ExecutarAsync(Livro, "que", IBuscarNoLivro.LimiteDaListaDoLeitor, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
        Assert.Equal(200, r.Ocorrencias.Count);
        Assert.True(r.Truncado);
        Assert.Equal(600, r.TotalOcorrencias);
        Assert.Equal(300, r.TotalPaginas);
        Assert.Equal(300, r.OcorrenciasPorPagina.Count);
        Assert.Equal(Enumerable.Range(1, 300), r.OcorrenciasPorPagina.Select(c => c.Pagina));
        Assert.All(r.OcorrenciasPorPagina, c => Assert.Equal(2, c.Ocorrencias));
        // As invariantes que a regua e o painel usam.
        Assert.Equal(r.TotalOcorrencias, r.OcorrenciasPorPagina.Sum(c => c.Ocorrencias));
        Assert.Equal(r.TotalPaginas, r.OcorrenciasPorPagina.Count);
        Assert.Equal(200, _indice.UltimoLimite);
    }

    [Fact]
    public async Task Nas_paginas_lidas_a_regua_usa_a_marcacao_de_verdade_a_mesma_do_total_e_das_linhas()
    {
        // O SQL disse 5 na pagina 4, mas o texto marcado so tem 2: vale o que as linhas mostram (e o que soma no total).
        _indice.Resposta = new PaginasEncontradas(
            SituacaoTexto.Ok, CausaDoIndice.Nenhuma, [new(4, 5), new(9, 7)], [new(4, $"{I}x{F} {I}x{F}")]);

        var r = await Criar().ExecutarAsync(Livro, "x", 1, CancellationToken.None);

        Assert.Equal([new ContagemDaPagina(4, 2), new ContagemDaPagina(9, 7)], r.OcorrenciasPorPagina);
        Assert.Equal(9, r.TotalOcorrencias);
        Assert.Equal(r.TotalOcorrencias, r.OcorrenciasPorPagina.Sum(c => c.Ocorrencias));
    }

    [Fact]
    public async Task Sem_ocorrencias_a_regua_vem_vazia_mas_o_estado_e_concluida()
    {
        _indice.Resposta = new PaginasEncontradas(SituacaoTexto.Ok, CausaDoIndice.Nenhuma, [], []);

        var r = await Criar().ExecutarAsync(Livro, "zzzz", 200, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
        Assert.Empty(r.OcorrenciasPorPagina);
        Assert.Equal(0, r.TotalPaginas);
    }

    [Theory]
    [InlineData("virtude", true, true)]
    [InlineData("virtude", false, false)]
    [InlineData("de", true, false)]          // menos de 3 letras: o construtor nao liga o prefixo
    [InlineData("\"duas palavras\"", true, false)]   // frase: nunca prefixo
    [InlineData("a virtude", true, true)]    // o prefixo vai so no ultimo termo
    public async Task O_resultado_diz_se_o_ultimo_termo_foi_buscado_como_prefixo_para_o_viewer_contornar_pela_mesma_regra(string digitado, bool pedir, bool esperado)
    {
        _indice.Resposta = new PaginasEncontradas(SituacaoTexto.Ok, CausaDoIndice.Nenhuma, [new(1, 1)], [new(1, $"{I}virtude{F}")]);

        var r = await Criar().ExecutarAsync(Livro, digitado, 200, CancellationToken.None, prefixoNoUltimoTermo: pedir);

        Assert.Equal(esperado, r.PrefixoNoUltimoTermo);
        Assert.Equal(esperado, _indice.UltimaConsulta!.ComPrefixo);
    }

    [Fact]
    public async Task Os_termos_normalizados_acompanham_o_resultado_na_ordem_digitada()
    {
        _indice.Resposta = new PaginasEncontradas(SituacaoTexto.Ok, CausaDoIndice.Nenhuma, [new(1, 1)], [new(1, $"{I}a{F}")]);

        var r = await Criar().ExecutarAsync(Livro, "  Virtude   \"coragem  moral\" ", 200, CancellationToken.None);

        Assert.Equal(["Virtude", "coragem moral"], r.Termos);
    }

    [Fact]
    public async Task Estado_parcial_expoe_quantas_paginas_nao_tem_texto_do_total_e_que_ha_busca_possivel()
    {
        _indice.Resposta = new PaginasEncontradas(
            SituacaoTexto.Parcial, CausaDoIndice.Nenhuma, [new(3, 1)], [new(3, $"{I}x{F}")], new TextoDoLivro(SituacaoTexto.Parcial, 340, 322, 0));

        var r = await Criar().ExecutarAsync(Livro, "x", 200, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
        Assert.NotNull(r.Texto);
        Assert.Equal(SituacaoTexto.Parcial, r.Texto.Situacao);
        Assert.Equal(340, r.Texto.TotalPaginas);
        Assert.Equal(18, r.Texto.PaginasSemTexto);
        Assert.True(r.Texto.EhParcial);
        Assert.True(r.Texto.BuscaPossivel);
    }

    [Fact]
    public async Task Estado_parcial_sem_nenhuma_ocorrencia_tambem_traz_os_dados_para_a_linha_sob_o_sem_resultado()
    {
        _indice.Resposta = new PaginasEncontradas(
            SituacaoTexto.Parcial, CausaDoIndice.Nenhuma, [], [], new TextoDoLivro(SituacaoTexto.Parcial, 96, 40, 2));

        var r = await Criar().ExecutarAsync(Livro, "zzzz", 200, CancellationToken.None);

        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
        Assert.Equal(0, r.TotalOcorrencias);
        Assert.Equal(56, r.Texto!.PaginasSemTexto);
        Assert.Equal(2, r.Texto.PaginasFalhas);
        Assert.True(r.Texto.EhParcial);
    }

    [Fact]
    public async Task Livro_ok_nao_e_parcial_mesmo_com_paginas_em_branco()
    {
        _indice.Resposta = new PaginasEncontradas(
            SituacaoTexto.Ok, CausaDoIndice.Nenhuma, [new(3, 1)], [new(3, $"{I}x{F}")], new TextoDoLivro(SituacaoTexto.Ok, 340, 335, 0));

        var r = await Criar().ExecutarAsync(Livro, "x", 200, CancellationToken.None);

        Assert.Equal(5, r.Texto!.PaginasSemTexto);
        Assert.False(r.Texto.EhParcial);
        Assert.True(r.Texto.BuscaPossivel);
    }

    [Theory]
    [InlineData(SituacaoTexto.Parcial, 10, 0, false)]            // parcial sem nenhuma pagina com texto nao tem o que buscar
    [InlineData(SituacaoTexto.SemCamadaDeTexto, 10, 5, false)]
    [InlineData(SituacaoTexto.ExtracaoFalhou, 10, 5, false)]
    [InlineData(SituacaoTexto.NaoIndexado, 10, 5, false)]
    [InlineData(SituacaoTexto.Ok, 10, 10, true)]
    public void TextoDoLivro_so_diz_que_ha_busca_possivel_com_texto_pesquisavel_e_ao_menos_uma_pagina_com_texto(SituacaoTexto situacao, int total, int comTexto, bool esperado)
    {
        Assert.Equal(esperado, new TextoDoLivro(situacao, total, comTexto, 0).BuscaPossivel);
    }

    [Fact]
    public void PaginasSemTexto_nunca_e_negativo_e_inclui_as_que_falharam()
    {
        Assert.Equal(0, new TextoDoLivro(SituacaoTexto.Ok, 10, 12, 0).PaginasSemTexto);
        Assert.Equal(7, new TextoDoLivro(SituacaoTexto.Parcial, 10, 3, 4).PaginasSemTexto);
    }

    [Fact]
    public async Task Os_estados_do_E5_3_continuam_sem_regua_sem_texto_e_sem_prefixo()
    {
        var vazia = await Criar().ExecutarAsync(Livro, "---", 200, CancellationToken.None, prefixoNoUltimoTermo: true);
        Assert.Equal(EstadoDaBusca.ConsultaVazia, vazia.Estado);
        AssertSemExtensoes(vazia);

        _indice.Resposta = new PaginasEncontradas(SituacaoTexto.SemCamadaDeTexto, CausaDoIndice.Nenhuma, [], []);
        var sem = await Criar().ExecutarAsync(Livro, "virtude", 200, CancellationToken.None, prefixoNoUltimoTermo: true);
        Assert.Equal(EstadoDaBusca.LivroSemBusca, sem.Estado);
        Assert.Equal(CausaSemBusca.SemCamadaDeTexto, sem.CausaSemBusca);
        AssertSemExtensoes(sem);

        _indice.Resposta = null;
        var inexistente = await Criar().ExecutarAsync(Livro, "virtude", 200, CancellationToken.None, prefixoNoUltimoTermo: true);
        Assert.Equal(CausaSemBusca.LivroNaoEncontrado, inexistente.CausaSemBusca);
        AssertSemExtensoes(inexistente);

        _indice.Resposta = new PaginasEncontradas(SituacaoTexto.Ok, CausaDoIndice.Nenhuma, [], []);
        _indice.Lancar = new FalhaDePersistenciaException("banco recusou", new InvalidOperationException());
        var indisponivel = await Criar().ExecutarAsync(Livro, "virtude", 200, CancellationToken.None, prefixoNoUltimoTermo: true);
        Assert.Equal(EstadoDaBusca.BancoIndisponivel, indisponivel.Estado);
        AssertSemExtensoes(indisponivel);
    }

    private static void AssertSemExtensoes(ResultadoBusca r)
    {
        Assert.Empty(r.OcorrenciasPorPagina);
        Assert.Null(r.Texto);
        Assert.False(r.PrefixoNoUltimoTermo);
        Assert.Empty(r.Ocorrencias);
        Assert.Equal(0, r.TotalOcorrencias);
    }

    private sealed class IndiceFalso : IConsultasDoIndice
    {
        public PaginasEncontradas? Resposta { get; set; } = new(SituacaoTexto.Ok, CausaDoIndice.Nenhuma, [], []);

        public Exception? Lancar { get; set; }

        public int UltimoLimite { get; private set; }

        public ConsultaFts? UltimaConsulta { get; private set; }

        public Task<PaginasEncontradas?> BuscarAsync(LivroId id, ConsultaFts consulta, int limiteDeOcorrencias, CancellationToken ct)
        {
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
}
