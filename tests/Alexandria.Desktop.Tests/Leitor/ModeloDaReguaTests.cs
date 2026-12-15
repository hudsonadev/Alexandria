using Alexandria.Desktop.Leitor.Regua;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Modelo da régua (E3-3) sem WPF: posição por página, marcas, hit-test do trilho e das marcas, textos do FLUXO.</summary>
public sealed class ModeloDaReguaTests
{
    private static ModeloDaRegua Livro(int total, int atual, params int[] marcadores) =>
        ModeloDaRegua.Criar(total, atual, marcadores.Select(p => (p, TipoDeMarcaDaRegua.Marcador)));

    // ---------- posição por página ----------

    [Fact]
    public void Primeira_pagina_fica_em_0_e_a_ultima_em_1_e_a_posicao_atual_acompanha_a_pagina()
    {
        var regua = Livro(340, 112);

        Assert.Equal(0d, regua.PosicaoDaPagina(1));
        Assert.Equal(1d, regua.PosicaoDaPagina(340));
        Assert.Equal(111d / 339d, regua.PosicaoAtual, precision: 12);
        Assert.Equal(112, regua.PaginaAtual);
        Assert.Equal(340, regua.TotalPaginas);
    }

    [Fact]
    public void Livro_de_uma_pagina_tem_tudo_em_zero_e_qualquer_clique_vai_para_a_pagina_1()
    {
        var regua = Livro(1, 1, 1);

        Assert.Equal(0d, regua.PosicaoAtual);
        Assert.Equal(0d, Assert.Single(regua.Marcas).Posicao);
        foreach (var x in new[] { 0d, 0.3, 0.5, 1d, -4d, 9d })
        {
            Assert.Equal(1, regua.PaginaNaPosicao(x));
        }
    }

    [Fact]
    public void Livro_de_duas_paginas_divide_o_trilho_no_meio()
    {
        var regua = Livro(2, 1);

        Assert.Equal(1, regua.PaginaNaPosicao(0.49));
        Assert.Equal(2, regua.PaginaNaPosicao(0.5)); // meio: arredonda para cima
        Assert.Equal(2, regua.PaginaNaPosicao(1));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(100)]
    [InlineData(340)]
    [InlineData(1000)]
    [InlineData(5000)]
    public void Ida_e_volta_pagina_posicao_pagina_devolve_a_mesma_pagina_e_a_posicao_cresce_sem_saltos_para_tras(int total)
    {
        var regua = Livro(total, 1);
        var anterior = -1d;

        for (var pagina = 1; pagina <= total; pagina++)
        {
            var posicao = regua.PosicaoDaPagina(pagina);
            Assert.InRange(posicao, 0d, 1d);
            Assert.True(posicao >= anterior);
            Assert.Equal(pagina, regua.PaginaNaPosicao(posicao));
            anterior = posicao;
        }
    }

    // ---------- hit-test do trilho ----------

    [Fact]
    public void Hit_test_nos_limites_0_e_1_da_primeira_e_a_ultima_pagina()
    {
        var regua = Livro(340, 50);

        Assert.Equal(1, regua.PaginaNaPosicao(0));
        Assert.Equal(340, regua.PaginaNaPosicao(1));
        Assert.Equal(1, regua.PaginaNaPosicao(0.0001));
        Assert.Equal(340, regua.PaginaNaPosicao(0.9999));
    }

    [Theory]
    [InlineData(-0.5)]
    [InlineData(-1e9)]
    [InlineData(double.NegativeInfinity)]
    public void Coordenada_antes_do_inicio_prende_na_primeira_pagina(double x) => Assert.Equal(1, Livro(340, 50).PaginaNaPosicao(x));

    [Theory]
    [InlineData(1.0000001)]
    [InlineData(37d)]
    [InlineData(double.PositiveInfinity)]
    public void Coordenada_depois_do_fim_prende_na_ultima_pagina(double x) => Assert.Equal(340, Livro(340, 50).PaginaNaPosicao(x));

    [Fact]
    public void Coordenada_que_nao_e_numero_e_defeito_de_quem_chama()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Livro(340, 1).PaginaNaPosicao(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => Livro(340, 1, 5).MarcaNaPosicao(double.NaN, 0.01));
    }

    [Fact]
    public void Meio_do_trilho_de_340_paginas_cai_na_pagina_171_arredondando_para_cima()
    {
        Assert.Equal(171, Livro(340, 1).PaginaNaPosicao(0.5)); // 0,5 x 339 = 169,5 -> 170 -> pagina 171
    }

    [Fact]
    public void Regua_vazia_nao_tem_pagina_para_onde_ir()
    {
        var vazia = ModeloDaRegua.Vazia;

        Assert.Equal(0, vazia.PaginaNaPosicao(0.5));
        Assert.Equal(0d, vazia.PosicaoAtual);
        Assert.Equal(0d, vazia.PosicaoDaPagina(7));
        Assert.Empty(vazia.Marcas);
        Assert.Same(vazia, ModeloDaRegua.Criar(0, 0, [(3, TipoDeMarcaDaRegua.Marcador)]));
    }

    // ---------- pagina atual ----------

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-8, 1)]
    [InlineData(341, 340)]
    [InlineData(1, 1)]
    [InlineData(340, 340)]
    public void Pagina_atual_fora_do_livro_e_presa_ao_intervalo(int informada, int esperada) =>
        Assert.Equal(esperada, Livro(340, informada).PaginaAtual);

    // ---------- marcas ----------

    [Fact]
    public void Marcas_vem_ordenadas_sem_repeticao_e_sem_paginas_fora_do_livro()
    {
        var regua = ModeloDaRegua.Criar(
            340, 112,
            [(200, TipoDeMarcaDaRegua.Marcador), (97, TipoDeMarcaDaRegua.Marcador), (97, TipoDeMarcaDaRegua.Marcador), (0, TipoDeMarcaDaRegua.Marcador),
             (341, TipoDeMarcaDaRegua.Marcador), (97, TipoDeMarcaDaRegua.Destaque), (-1, TipoDeMarcaDaRegua.Nota)]);

        Assert.Equal(
            [(97, TipoDeMarcaDaRegua.Marcador), (97, TipoDeMarcaDaRegua.Destaque), (200, TipoDeMarcaDaRegua.Marcador)],
            regua.Marcas.Select(m => (m.Pagina, m.Tipo)));
        Assert.Equal(96d / 339d, regua.Marcas[0].Posicao, precision: 12);
    }

    [Fact]
    public void Marca_traz_pagina_e_rotulo_e_o_texto_da_dica_do_FLUXO()
    {
        var marca = Livro(340, 112, 103).Marcas.Single();

        Assert.Equal(103, marca.Pagina);
        Assert.Equal("Marcador", marca.Rotulo);
        Assert.Equal("p. 103 · Marcador · clique para ir", marca.Dica);
        Assert.Equal("p. 103, Marcador", marca.NomeParaLeitorDeTela);
    }

    [Theory]
    [InlineData(TipoDeMarcaDaRegua.Destaque, "p. 103 · Destaque · clique para ir")]
    [InlineData(TipoDeMarcaDaRegua.Nota, "p. 103 · Nota · clique para ir")]
    public void Dica_dos_outros_tipos_segue_o_mesmo_formato(TipoDeMarcaDaRegua tipo, string esperado) =>
        Assert.Equal(esperado, new MarcaDaRegua(103, tipo, 0.3).Dica);

    [Fact]
    public void Nome_da_regua_para_leitor_de_tela_diz_pagina_atual_e_total()
    {
        Assert.Equal("Posição: página 112 de 340", Livro(340, 112).NomeParaLeitorDeTela);
    }

    [Fact]
    public void Marca_recusa_pagina_menor_que_1_e_posicao_fora_de_0_a_1()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MarcaDaRegua(0, TipoDeMarcaDaRegua.Marcador, 0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MarcaDaRegua(1, TipoDeMarcaDaRegua.Marcador, 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MarcaDaRegua(1, TipoDeMarcaDaRegua.Marcador, double.NaN));
    }

    // ---------- hit-test das marcas ----------

    [Fact]
    public void Hit_test_da_marca_pega_a_mais_proxima_dentro_da_tolerancia()
    {
        var regua = Livro(340, 1, 97, 103, 200);
        var em103 = regua.PosicaoDaPagina(103);

        Assert.Equal(103, regua.MarcaNaPosicao(em103 + 0.001, 0.005)!.Pagina);
        Assert.Equal(97, regua.MarcaNaPosicao(regua.PosicaoDaPagina(97) - 0.002, 0.005)!.Pagina);
        Assert.Null(regua.MarcaNaPosicao(0.9, 0.005));
        Assert.Null(regua.MarcaNaPosicao(em103 + 0.02, 0.005));
    }

    [Fact]
    public void Hit_test_da_marca_nos_limites_da_tolerancia_e_com_marcas_nas_pontas()
    {
        var regua = Livro(340, 1, 1, 340);

        Assert.Equal(1, regua.MarcaNaPosicao(0, 0)!.Pagina); // tolerancia 0: so o ponto exato
        Assert.Equal(340, regua.MarcaNaPosicao(1, 0)!.Pagina);
        Assert.Equal(340, regua.MarcaNaPosicao(1.2, 0.25)!.Pagina);
        Assert.Null(regua.MarcaNaPosicao(0.0001, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => regua.MarcaNaPosicao(0.5, -0.1));
    }

    [Fact]
    public void Marcas_vizinhas_na_mesma_tolerancia_desempatam_pela_mais_perto_e_depois_pela_menor_pagina()
    {
        var regua = Livro(340, 1, 100, 101);
        var meio = (regua.PosicaoDaPagina(100) + regua.PosicaoDaPagina(101)) / 2;

        Assert.Equal(101, regua.MarcaNaPosicao(regua.PosicaoDaPagina(101) - 0.0001, 0.01)!.Pagina);
        Assert.Equal(100, regua.MarcaNaPosicao(meio, 0.01)!.Pagina); // empate exato: fica a de menor pagina
    }

    [Fact]
    public void Regua_sem_marcas_nao_acerta_nenhuma_marca()
    {
        Assert.Null(Livro(340, 1).MarcaNaPosicao(0.5, 1));
    }
}
