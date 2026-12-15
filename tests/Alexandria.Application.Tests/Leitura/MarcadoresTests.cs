using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Tests.Leitura;

/// <summary>Marcadores (E3-3): alternar, excluir, listar e abrir o livro com os marcadores salvos, sobre fakes (o SQLite real esta em Infrastructure.Tests).</summary>
public sealed class MarcadoresTests
{
    private readonly Trilha _trilha = new();
    private readonly BancoFalso _banco;
    private readonly ArmazenamentoFalso _armazenamento;
    private readonly PosicoesFalsas _posicoes = new();
    private readonly MarcadoresFalsos _marcadores = new();
    private readonly RelogioManual _relogio = new();

    public MarcadoresTests()
    {
        _banco = new BancoFalso(_trilha);
        _armazenamento = new ArmazenamentoFalso(_trilha);
    }

    private Livro Semear(int totalPaginas = 340)
    {
        var livro = LivrosDeTeste.Novo(totalPaginas);
        _banco.Livros.Add(livro);
        _armazenamento.Biblioteca[livro.ArquivoRelativo] = [1];
        return livro;
    }

    private IFabricaDeUnidadeDeTrabalho Fabrica => new FabricaComPosicoes(_banco, _posicoes, _marcadores);

    private AlternarMarcador Alternar(IFabricaDeUnidadeDeTrabalho? fabrica = null) =>
        new(fabrica ?? Fabrica, _relogio, NullLogger<AlternarMarcador>.Instance);

    private ExcluirMarcador Excluir() => new(Fabrica, NullLogger<ExcluirMarcador>.Instance);

    private ListarMarcadores Listar() => new(_banco, _marcadores, NullLogger<ListarMarcadores>.Instance);

    private static NumeroPagina P(int n) => new(n);

    // ---------- alternar ----------

    [Fact]
    public async Task Alternar_pagina_sem_marcador_cria_um_com_uuid_v7_e_o_instante_do_relogio()
    {
        var livro = Semear();

        var r = await Alternar().ExecutarAsync(livro.Id, P(112), CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.True(r.Valor.Marcada);
        Assert.Equal(P(112), r.Valor.Pagina);
        var marcador = Assert.Single(r.Valor.Marcas.Marcadores);
        Assert.True(IdentificadoresV7.EhVersao7(marcador.Id));
        Assert.Equal(livro.Id, marcador.LivroId);
        Assert.Equal(P(112), marcador.Pagina);
        Assert.Equal(_relogio.Agora, marcador.CriadoEm);
        Assert.Equal(new ContagensDoLivro(1, 0, 0), r.Valor.Marcas.Contagens);
        Assert.Equal(1, _marcadores.Confirmacoes);
        Assert.Single(_marcadores.Gravados);
    }

    [Fact]
    public async Task Alternar_de_novo_remove_o_marcador()
    {
        var livro = Semear();
        await Alternar().ExecutarAsync(livro.Id, P(5), CancellationToken.None);

        var r = await Alternar().ExecutarAsync(livro.Id, P(5), CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.False(r.Valor.Marcada);
        Assert.Empty(r.Valor.Marcas.Marcadores);
        Assert.Equal(ContagensDoLivro.Zero, r.Valor.Marcas.Contagens);
        Assert.Empty(_marcadores.Gravados);
    }

    [Fact]
    public async Task Numero_par_de_alternancias_deixa_a_pagina_desmarcada_e_impar_marcada_sem_nunca_duplicar()
    {
        var livro = Semear();
        for (var i = 1; i <= 7; i++)
        {
            var r = await Alternar().ExecutarAsync(livro.Id, P(10), CancellationToken.None);
            Assert.Equal(i % 2 == 1, r.Valor.Marcada);
            Assert.True(_marcadores.Gravados.Count <= 1);
        }

        Assert.Single(_marcadores.Gravados);
    }

    [Fact]
    public async Task Alternar_em_paginas_diferentes_acumula_e_a_lista_vem_ordenada_por_pagina()
    {
        var livro = Semear();
        foreach (var p in new[] { 200, 3, 97, 112 })
        {
            await Alternar().ExecutarAsync(livro.Id, P(p), CancellationToken.None);
        }

        var lista = (await Listar().ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.Equal([3, 97, 112, 200], lista.Marcadores.Select(m => m.Pagina.Valor));
        Assert.Equal(4, lista.Contagens.Marcadores);
    }

    [Theory]
    [InlineData(341)]
    [InlineData(1000)]
    [InlineData(int.MaxValue)]
    public async Task Pagina_alem_do_total_e_recusada_e_nada_e_gravado(int pagina)
    {
        var livro = Semear(totalPaginas: 340);

        var r = await Alternar().ExecutarAsync(livro.Id, P(pagina), CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Marcadores.PaginaInvalida, r.Erro.Codigo);
        Assert.Empty(_marcadores.Gravados);
        Assert.Equal(0, _marcadores.Confirmacoes);
    }

    [Fact]
    public async Task Total_de_paginas_desatualizado_para_mais_no_banco_nao_bloqueia_marcar_paginas_que_existem()
    {
        // O PDF foi trocado por um mais curto (200 paginas) e o banco ainda diz 340: marcar uma pagina que existe de verdade funciona.
        var livro = Semear(totalPaginas: 340);

        var r = await Alternar().ExecutarAsync(livro.Id, P(150), CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.True(r.Valor.Marcada);
        Assert.Single(_marcadores.Gravados);
    }

    [Fact]
    public async Task Total_de_paginas_desatualizado_para_menos_no_banco_recusa_so_a_pagina_alem_do_total_sem_lancar_e_sem_gravar()
    {
        // CARACTERIZACAO (auditoria do E7-5): o PDF trocado por um MAIOR (400) com o banco ainda em 340. O caso de uso confia no page_count do banco e recusa a pagina 341+ com
        // 'marcador_pagina_invalida'; as paginas 1..340 seguem funcionando. Nao ha bloqueio geral nem excecao; so a faixa nova fica sem marcador ate o arquivo alterado ser tratado (Q-10 a).
        var livro = Semear(totalPaginas: 340);

        var alem = await Alternar().ExecutarAsync(livro.Id, P(341), CancellationToken.None);
        var dentro = await Alternar().ExecutarAsync(livro.Id, P(340), CancellationToken.None);

        Assert.True(alem.Falhou);
        Assert.Equal(CodigosDeErro.Marcadores.PaginaInvalida, alem.Erro.Codigo);
        Assert.True(dentro.Sucesso);
        Assert.Equal([340], _marcadores.Gravados.Select(m => m.Pagina.Valor));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(340, 340)]
    public async Task Primeira_e_ultima_pagina_sao_validas(int total, int pagina)
    {
        var livro = Semear(totalPaginas: total);

        var r = await Alternar().ExecutarAsync(livro.Id, P(pagina), CancellationToken.None);

        Assert.True(r.Valor.Marcada);
    }

    [Fact]
    public void Pagina_zero_nem_chega_a_existir_o_tipo_a_recusa()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumeroPagina(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumeroPagina(-3));
    }

    [Fact]
    public async Task Livro_inexistente_devolve_livro_nao_encontrado()
    {
        var r = await Alternar().ExecutarAsync(LivroId.Novo(DateTimeOffset.UnixEpoch), P(1), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
        Assert.Empty(_marcadores.Gravados);
    }

    [Fact]
    public async Task Falha_do_banco_ao_gravar_vira_falha_ao_gravar_e_nada_muda()
    {
        var livro = Semear();
        _marcadores.FalharAoGravar = true;

        var r = await Alternar().ExecutarAsync(livro.Id, P(7), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
        Assert.Empty(_marcadores.Gravados);
    }

    [Fact]
    public async Task Falha_na_confirmacao_desfaz_a_alternancia()
    {
        var livro = Semear();
        _marcadores.FalharAoConfirmar = true;

        var r = await Alternar().ExecutarAsync(livro.Id, P(7), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
        Assert.Empty(_marcadores.Gravados);
    }

    [Fact]
    public async Task Falha_ao_abrir_a_unidade_de_trabalho_vira_falha_ao_gravar()
    {
        var livro = Semear();

        var r = await Alternar(new FabricaQueFalha()).ExecutarAsync(livro.Id, P(7), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
    }

    [Fact]
    public async Task Cancelamento_antes_de_comecar_lanca_e_nao_grava()
    {
        var livro = Semear();
        using var cancelado = new CancellationTokenSource();
        await cancelado.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Alternar().ExecutarAsync(livro.Id, P(7), cancelado.Token));

        Assert.Empty(_marcadores.Gravados);
    }

    [Fact]
    public async Task Alternancias_simultaneas_na_mesma_pagina_correm_uma_depois_da_outra_sem_duplicata()
    {
        var livro = Semear();

        var resultados = await Task.WhenAll(Enumerable.Range(0, 9).Select(_ => Alternar().ExecutarAsync(livro.Id, P(50), CancellationToken.None)));

        Assert.All(resultados, r => Assert.True(r.Sucesso));
        Assert.Equal(5, resultados.Count(r => r.Valor.Marcada)); // 9 alternancias: marca, desmarca, ... termina marcada
        Assert.Single(_marcadores.Gravados);
    }

    [Fact]
    public async Task As_contagens_de_destaques_e_notas_vem_da_mesma_consulta_do_banco()
    {
        var livro = Semear();
        _marcadores.OutrasContagens[livro.Id] = (3, 2);

        var r = await Alternar().ExecutarAsync(livro.Id, P(97), CancellationToken.None);

        Assert.Equal(new ContagensDoLivro(1, 3, 2), r.Valor.Marcas.Contagens);
    }

    // ---------- excluir ----------

    [Fact]
    public async Task Excluir_remove_so_o_marcador_pedido_e_devolve_o_conjunto_novo()
    {
        var livro = Semear();
        await Alternar().ExecutarAsync(livro.Id, P(10), CancellationToken.None);
        var alvo = (await Alternar().ExecutarAsync(livro.Id, P(20), CancellationToken.None)).Valor.Marcas.Marcadores.Single(m => m.Pagina.Valor == 20);

        var r = await Excluir().ExecutarAsync(livro.Id, alvo.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal([10], r.Valor.Marcadores.Select(m => m.Pagina.Valor));
        Assert.Equal(1, r.Valor.Contagens.Marcadores);
    }

    [Fact]
    public async Task Excluir_e_idempotente_id_que_nao_existe_e_sucesso_e_nada_muda()
    {
        var livro = Semear();
        await Alternar().ExecutarAsync(livro.Id, P(10), CancellationToken.None);

        var r = await Excluir().ExecutarAsync(livro.Id, Guid.NewGuid(), CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Single(r.Valor.Marcadores);
    }

    [Fact]
    public async Task Excluir_nao_apaga_marcador_de_outro_livro()
    {
        var a = Semear();
        var b = Semear();
        var doB = (await Alternar().ExecutarAsync(b.Id, P(10), CancellationToken.None)).Valor.Marcas.Marcadores.Single();

        var r = await Excluir().ExecutarAsync(a.Id, doB.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Single(_marcadores.Gravados);
    }

    [Fact]
    public async Task Excluir_em_livro_inexistente_e_falha_tipada_e_falha_do_banco_vira_falha_ao_gravar()
    {
        var livro = Semear();
        var marcador = (await Alternar().ExecutarAsync(livro.Id, P(10), CancellationToken.None)).Valor.Marcas.Marcadores.Single();

        var sem = await Excluir().ExecutarAsync(LivroId.Novo(DateTimeOffset.UnixEpoch), marcador.Id, CancellationToken.None);
        _marcadores.FalharAoGravar = true;
        var falha = await Excluir().ExecutarAsync(livro.Id, marcador.Id, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, sem.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, falha.Erro.Codigo);
        Assert.Single(_marcadores.Gravados);
    }

    // ---------- listar e abrir ----------

    [Fact]
    public async Task Listar_livro_sem_marcadores_vem_vazio_com_contagens_zero()
    {
        var livro = Semear();

        var r = await Listar().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Empty(r.Valor.Marcadores);
        Assert.Equal(ContagensDoLivro.Zero, r.Valor.Contagens);
    }

    [Fact]
    public async Task Listar_so_traz_os_marcadores_do_livro_pedido()
    {
        var a = Semear();
        var b = Semear();
        await Alternar().ExecutarAsync(a.Id, P(1), CancellationToken.None);
        await Alternar().ExecutarAsync(b.Id, P(2), CancellationToken.None);
        await Alternar().ExecutarAsync(b.Id, P(3), CancellationToken.None);

        var r = await Listar().ExecutarAsync(b.Id, CancellationToken.None);

        Assert.Equal([2, 3], r.Valor.Marcadores.Select(m => m.Pagina.Valor));
    }

    [Fact]
    public async Task Listar_livro_inexistente_e_falha_ao_ler_do_banco_vira_falha_ao_ler()
    {
        var livro = Semear();

        var sem = await Listar().ExecutarAsync(LivroId.Novo(DateTimeOffset.UnixEpoch), CancellationToken.None);
        _marcadores.FalharAoLer = true;
        var falha = await Listar().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, sem.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoLer, falha.Erro.Codigo);
    }

    [Fact]
    public async Task Abrir_o_livro_ja_traz_os_marcadores_salvos_ordenados_com_as_contagens()
    {
        var livro = Semear();
        await Alternar().ExecutarAsync(livro.Id, P(197), CancellationToken.None);
        await Alternar().ExecutarAsync(livro.Id, P(97), CancellationToken.None);

        var sessao = (await new AbrirLivroParaLeitura(_banco, _posicoes, _marcadores, _armazenamento, NullLogger<AbrirLivroParaLeitura>.Instance)
            .ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.Equal([97, 197], sessao.Marcas.Marcadores.Select(m => m.Pagina.Valor));
        Assert.Equal(2, sessao.Marcas.Contagens.Marcadores);
        Assert.True(sessao.Marcas.TemMarcadorEm(P(97)));
        Assert.False(sessao.Marcas.TemMarcadorEm(P(98)));
    }

    [Fact]
    public async Task Abrir_com_falha_ao_ler_marcadores_devolve_falha_ao_ler()
    {
        var livro = Semear();
        _marcadores.FalharAoLer = true;

        var r = await new AbrirLivroParaLeitura(_banco, _posicoes, _marcadores, _armazenamento, NullLogger<AbrirLivroParaLeitura>.Instance)
            .ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoLer, r.Erro.Codigo);
    }

    [Fact]
    public void Construtores_recusam_dependencias_nulas()
    {
        Assert.Throws<ArgumentNullException>(() => new AlternarMarcador(null!, _relogio, NullLogger<AlternarMarcador>.Instance));
        Assert.Throws<ArgumentNullException>(() => new ExcluirMarcador(null!, NullLogger<ExcluirMarcador>.Instance));
        Assert.Throws<ArgumentNullException>(() => new ListarMarcadores(_banco, null!, NullLogger<ListarMarcadores>.Instance));
    }

    private sealed class FabricaQueFalha : IFabricaDeUnidadeDeTrabalho
    {
        public Task<IUnidadeDeTrabalho> CriarAsync(CancellationToken ct) =>
            throw new FalhaDePersistenciaException("banco fora", new InvalidOperationException());
    }
}
