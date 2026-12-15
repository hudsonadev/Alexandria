using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Tests.Catalogo;

public sealed class EstanteTests
{
    private static LivroResumo Resumo(int total, int? pagina) =>
        new(LivroId.Novo(DateTimeOffset.UnixEpoch), "Titulo", null, total, SituacaoTexto.NaoIndexado, DateTimeOffset.UnixEpoch, null, pagina);

    [Theory]
    [InlineData(340, 112, 33)] // o exemplo do design: 112 de 340 = 33%
    [InlineData(100, 1, 1)]
    [InlineData(200, 1, 1)] // 0,5 arredonda para cima
    [InlineData(100, 100, 100)]
    [InlineData(10, 11, 100)] // pagina alem do total (PDF trocado): nunca passa de 100
    [InlineData(3, 1, 33)]
    [InlineData(3, 2, 67)]
    public void Percentual_lido_e_pagina_sobre_total_arredondado(int total, int pagina, int esperado)
    {
        Assert.Equal(esperado, Resumo(total, pagina).PercentualLido);
    }

    [Fact]
    public void Livro_nunca_aberto_tem_percentual_zero()
    {
        Assert.Equal(0, Resumo(340, null).PercentualLido);
    }

    [Fact]
    public void Consulta_padrao_e_lidos_recentemente_sem_texto_e_sem_limite()
    {
        var padrao = ConsultaLivros.Padrao;

        Assert.Null(padrao.Texto);
        Assert.Equal(CampoDeOrdenacao.LidoEm, padrao.Campo);
        Assert.Equal(DirecaoDaOrdenacao.Decrescente, padrao.Direcao);
        Assert.Null(padrao.Limite);
        Assert.Equal(0, padrao.Deslocamento);
    }

    [Fact]
    public void Contagem_de_remocao_sabe_se_ha_anotacoes_a_perder()
    {
        Assert.False(new ContagemRemocao(0, 0, 0).TemAnotacoes);
        Assert.True(new ContagemRemocao(1, 0, 0).TemAnotacoes);
        Assert.True(new ContagemRemocao(0, 1, 0).TemAnotacoes);
        Assert.True(new ContagemRemocao(0, 0, 1).TemAnotacoes);
    }

    [Fact]
    public void Estado_da_estante_distingue_vazia_de_busca_sem_resultado()
    {
        var vazia = new EstadoDaEstante([], 0, 0, null, false);
        var buscaVazia = new EstadoDaEstante([], 5, 0, null, true);
        var comLivros = new EstadoDaEstante([Resumo(10, null)], 5, 5, null, false);
        var buscaNaVazia = new EstadoDaEstante([], 0, 0, null, true);

        Assert.True(vazia.EstanteVazia);
        Assert.False(vazia.BuscaSemResultado);
        Assert.False(buscaVazia.EstanteVazia);
        Assert.True(buscaVazia.BuscaSemResultado);
        Assert.False(comLivros.EstanteVazia);
        Assert.False(comLivros.BuscaSemResultado);
        Assert.True(buscaNaVazia.EstanteVazia);
        Assert.False(buscaNaVazia.BuscaSemResultado); // sem livro nenhum, vale o estado "estante vazia"
    }

    [Fact]
    public async Task Falha_do_banco_na_leitura_vira_resultado_tipado_nos_tres_casos_de_uso_de_leitura()
    {
        var consultas = new ConsultasQueFalham();

        var listar = await new ListarLivros(consultas, NullLogger<ListarLivros>.Instance).ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None);
        var estante = await new ConsultarEstante(consultas, NullLogger<ConsultarEstante>.Instance).ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None);
        var previa = await new PrevisaoRemocao(consultas, new ArmazenamentoFalso(new Trilha()), NullLogger<PrevisaoRemocao>.Instance).ExecutarAsync(LivroId.Novo(DateTimeOffset.UnixEpoch), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoLer, listar.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoLer, estante.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoLer, previa.Erro.Codigo);
        Assert.DoesNotContain("segredo", listar.Erro.Mensagem);
    }

    [Fact]
    public async Task Defeito_nao_e_convertido_em_falha_esperada()
    {
        var consultas = new ConsultasQueFalham(new InvalidOperationException("defeito"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ListarLivros(consultas, NullLogger<ListarLivros>.Instance).ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None));
    }

    [Fact]
    public async Task Previa_de_livro_que_nao_existe_falha_com_livro_nao_encontrado()
    {
        var banco = new BancoFalso(new Trilha());

        var previa = await new PrevisaoRemocao(banco, new ArmazenamentoFalso(new Trilha()), NullLogger<PrevisaoRemocao>.Instance).ExecutarAsync(LivroId.Novo(DateTimeOffset.UnixEpoch), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, previa.Erro.Codigo);
    }

    private sealed class ConsultasQueFalham : IConsultasDeLivros
    {
        private readonly Exception _excecao;

        public ConsultasQueFalham(Exception? excecao = null) => _excecao = excecao ?? new FalhaDePersistenciaException("segredo: C:/dados/alexandria.db");

        public Task<Livro?> ObterAsync(LivroId id, CancellationToken ct) => throw _excecao;

        public Task<Livro?> ObterPorHashAsync(HashSha256 hash, CancellationToken ct) => throw _excecao;

        public Task<IReadOnlyList<Livro>> ListarAsync(CancellationToken ct) => throw _excecao;

        public Task<int> ContarAsync(CancellationToken ct) => throw _excecao;

        public Task<IReadOnlyList<LivroResumo>> ListarResumosAsync(ConsultaLivros consulta, CancellationToken ct) => throw _excecao;

        public Task<int> ContarCorrespondentesAsync(string? texto, CancellationToken ct) => throw _excecao;

        public Task<LivroResumo?> ObterUltimoLidoAsync(CancellationToken ct) => throw _excecao;

        public Task<ContagemRemocao> ContarDependentesAsync(LivroId id, CancellationToken ct) => throw _excecao;
    }
}
