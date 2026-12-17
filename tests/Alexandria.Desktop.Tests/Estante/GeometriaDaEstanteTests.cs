using System.Windows;
using Alexandria.Desktop.Controles;

namespace Alexandria.Desktop.Tests.Estante;

/// <summary>Geometria pura da estante de madeira (ESTANTE-MADEIRA.md secao 3): sem WPF, so numeros.</summary>
public sealed class GeometriaDaEstanteTests
{
    [Theory]
    // 1.1.0: coluna de 132 e vao de 40 (passo 172). Em 1280, 1366, 1440, 1600 e 1920 (menos 8 px de rolagem) sao 6, 6, 7, 8 e 10 colunas.
    [InlineData(1272, 6)]
    [InlineData(1358, 6)]
    [InlineData(1432, 7)]
    [InlineData(1592, 8)]
    [InlineData(1912, 10)]
    public void Com_liras_as_colunas_seguem_a_formula_da_secao_3(double largura, int colunas)
    {
        Assert.Equal(colunas, GeometriaDaEstante.CalcularColunas(largura, compacto: false));
    }

    [Theory]
    // Compacto: piso((L - 64 + 40) / 172): 1024 vira 5 colunas.
    [InlineData(1100, 6)]
    [InlineData(1024, 5)]
    [InlineData(1160, 6)]
    [InlineData(1196, 6)]
    public void Sem_liras_as_colunas_sao_as_do_G3(double largura, int colunas)
    {
        Assert.Equal(colunas, GeometriaDaEstante.CalcularColunas(largura, compacto: true));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(10, false)]
    [InlineData(-5, true)]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(double.NaN, true)]
    public void Largura_sem_sentido_nunca_da_menos_de_uma_coluna(double largura, bool compacto)
    {
        Assert.Equal(1, GeometriaDaEstante.CalcularColunas(largura, compacto));
    }

    [Fact]
    public void A_largura_minima_para_n_colunas_e_exata()
    {
        // n colunas com liras cabem em 160 + 172 n; um DIP a menos perde uma.
        Assert.Equal(6, GeometriaDaEstante.CalcularColunas(160 + 172 * 6, false));
        Assert.Equal(5, GeometriaDaEstante.CalcularColunas(160 + 172 * 6 - 1, false));
        Assert.Equal(6, GeometriaDaEstante.CalcularColunas(24 + 172 * 6, true));
        Assert.Equal(5, GeometriaDaEstante.CalcularColunas(24 + 172 * 6 - 1, true));
    }

    [Fact]
    public void Com_liras_a_primeira_capa_fica_em_100_e_as_pontas_em_4_e_xD_mais_88()
    {
        var g = GeometriaDaEstante.Calcular(1272, itens: 24, compacto: false);

        Assert.True(g.ComMoldura);
        Assert.Equal(6, g.Colunas);
        Assert.Equal(6, g.ColunasUsadas);
        Assert.Equal(4, g.Fileiras);
        Assert.Equal(100, g.X0);
        Assert.Equal(12, g.XDaLiraEsquerda);
        Assert.Equal(100 + 172 * 6 - 40 + 8, g.XDaLiraDireita); // xD = 1100
        Assert.Equal(4, g.Esquerda);
        Assert.Equal(g.XDaLiraDireita + 88, g.Direita);
        Assert.Equal(80, g.XDoPosteEsquerdo);
    }

    [Fact]
    public void A_estante_abraca_so_as_colunas_usadas()
    {
        var g = GeometriaDaEstante.Calcular(1272, itens: 3, compacto: false);

        Assert.Equal(6, g.Colunas);
        Assert.Equal(3, g.ColunasUsadas);
        Assert.Equal(1, g.Fileiras);
        Assert.Equal(100 + 172 * 3 - 40 + 8, g.XDaLiraDireita); // xD = 584
        Assert.Equal(584 + 88, g.Direita);
    }

    [Fact]
    public void Vertical_com_moldura_cornija_72_a_92_fileira_k_em_92_mais_284k()
    {
        var g = GeometriaDaEstante.Calcular(1272, itens: 13, compacto: false); // 3 fileiras

        Assert.Equal(3, g.Fileiras);
        Assert.Equal(72, g.YDaCornija);
        Assert.Equal(92, g.TopoDaFileira(0));
        Assert.Equal(92 + 284, g.TopoDaFileira(1));
        Assert.Equal(92 + 284 * 2, g.TopoDaFileira(2));
        Assert.Equal(92 + 180, g.YDaTabua(0));
        Assert.Equal(92 + 284 + 180, g.YDaTabua(1));
        Assert.Equal(92 + 284 * 3 + 32, g.YDaBase);
        Assert.Equal(g.YDaBase + 70, g.Altura);
    }

    [Fact]
    public void Posicao_das_capas_e_dos_itens()
    {
        var g = GeometriaDaEstante.Calcular(1272, itens: 13, compacto: false);

        // Capa(i) e a COLUNA de 132; a capa real (100 a 132, ou 120 desenhada) fica a esquerda dela.
        Assert.Equal(new Rect(100, 108, 132, 168), g.Capa(0));
        Assert.Equal(new Rect(100, 108, 120, 168), g.Capa(0, 120));
        Assert.Equal(new Rect(100 + 172 * 5, 108, 132, 168), g.Capa(5));
        Assert.Equal(new Rect(100, 108 + 284, 132, 168), g.Capa(6)); // 1a da 2a fileira
        Assert.Equal(new Rect(100, 108 + 284 * 2, 132, 168), g.Capa(12)); // 13o livro: 3a fileira, 1a coluna
        Assert.Equal(new Rect(100, 108 + 284 * 2, 132, 268), g.Item(12)); // o item inclui a legenda: 168 + 28 + 72
        Assert.Equal(268, GeometriaDaEstante.AlturaDoItem);
    }

    [Fact]
    public void A_capa_invade_4_px_a_face_de_cima_da_tabua_e_a_legenda_vem_a_28_da_capa()
    {
        var g = GeometriaDaEstante.Calcular(1272, itens: 6, compacto: false);

        var capa = g.Capa(0);
        Assert.Equal(g.YDaTabua(0) + 4, capa.Bottom); // t+184 contra a tabua em t+180
        Assert.Equal(g.TopoDaFileira(0) + 212, g.YDaLegenda(0)); // t+212
        Assert.Equal(capa.Bottom + 28, g.YDaLegenda(0));
        Assert.Equal(g.YDaLegenda(0) + 72, g.Item(0).Bottom);
    }

    [Fact]
    public void Compacto_sem_liras_primeira_capa_em_32_tabuas_de_24_e_primeira_fileira_em_40()
    {
        var g = GeometriaDaEstante.Calcular(1100, itens: 14, compacto: true);

        Assert.False(g.ComMoldura);
        Assert.Equal(6, g.Colunas);
        Assert.Equal(32, g.X0);
        Assert.Equal(24, g.Esquerda);
        Assert.Equal(32 + 172 * 6 - 40 + 8, g.Direita); // fim da ultima coluna + 8
        Assert.Equal(40, g.TopoDaFileira(0));
        Assert.Equal(40 + 284, g.TopoDaFileira(1));
        Assert.Equal(40 + 284 * 3 + 32, g.YDaBase);
        Assert.Equal(g.YDaBase + 70, g.Altura);
        Assert.Equal(new Rect(32, 56, 132, 168), g.Capa(0));
    }

    [Fact]
    public void Compacto_com_uma_so_fileira_curta_acompanha_as_capas_usadas()
    {
        var g = GeometriaDaEstante.Calcular(1100, itens: 2, compacto: true);

        Assert.Equal(2, g.ColunasUsadas);
        Assert.Equal(32 + 172 * 2 - 40 + 8, g.Direita);
    }

    [Fact]
    public void Sem_itens_nao_ha_altura()
    {
        var g = GeometriaDaEstante.Calcular(1272, itens: 0, compacto: false);

        Assert.Equal(0, g.Fileiras);
        Assert.Equal(0, g.Altura);
    }

    [Fact]
    public void O_indice_cai_na_fileira_e_coluna_certas()
    {
        var g = GeometriaDaEstante.Calcular(1272, itens: 20, compacto: false);

        Assert.Equal((0, 0), g.PosicaoDe(0));
        Assert.Equal((0, 5), g.PosicaoDe(5));
        Assert.Equal((1, 0), g.PosicaoDe(6));
        Assert.Equal((3, 1), g.PosicaoDe(19));
    }

    [Fact]
    public void O_cabecalho_alinha_com_a_primeira_capa()
    {
        Assert.Equal(100, GeometriaDaEstante.Calcular(1272, 5, false).X0);
        Assert.Equal(32, GeometriaDaEstante.Calcular(1100, 5, true).X0);
    }
}

/// <summary>A estante vazia: o movel inteiro, centrado, com a mensagem no vao.</summary>
public sealed class GeometriaDaEstanteVaziaTests
{
    [Fact]
    public void Vao_de_560_por_232_centrado_com_a_mensagem_de_200_dentro()
    {
        var g = GeometriaDaEstanteVazia.Calcular(1280, 744, compacto: false);

        Assert.True(g.ComMoldura);
        Assert.Equal(560, g.Vao.Width);
        Assert.Equal(232, g.Vao.Height);
        Assert.Equal(560, g.Mensagem.Width);
        Assert.Equal(200, g.Mensagem.Height);
        Assert.Equal(g.Vao.Y + 16, g.Mensagem.Y);
        Assert.Equal(g.Vao.X, g.Mensagem.X);
        // Centrado: o movel (vao + 200) sobra igual dos dois lados.
        Assert.Equal(1280 - g.Direita, g.Esquerda, 1);
        Assert.Equal(g.X + 100, g.XDoVao);
    }

    [Theory]
    [InlineData(1024, 560)]
    [InlineData(700, 492)]
    [InlineData(1280, 560)]
    public void O_vao_e_o_menor_entre_560_e_a_largura_menos_208(double largura, double vao)
    {
        Assert.Equal(vao, GeometriaDaEstanteVazia.Calcular(largura, 700, false).Vao.Width);
    }

    [Fact]
    public void Compacto_o_vao_e_a_largura_menos_64_e_sem_moldura()
    {
        var g = GeometriaDaEstanteVazia.Calcular(900, 700, compacto: true);

        Assert.False(g.ComMoldura);
        Assert.Equal(560, g.Vao.Width);
        Assert.Equal(g.X + 32, g.XDoVao);
        Assert.Equal(g.X + 24, g.Esquerda);
    }

    [Fact]
    public void As_tabuas_ficam_32_acima_da_base_e_a_lira_pisa_na_tabua()
    {
        var g = GeometriaDaEstanteVazia.Calcular(1280, 744, false);

        Assert.Equal(g.Vao.Bottom, g.YDaTabua);
        Assert.Equal(g.YDaTabua + 20 + 32, g.YDaBase);
        Assert.Equal(g.YDaTabua + 4, g.YDaLira + 188); // o pe pisa 4 px na face de cima
        Assert.Equal(g.XDoVao + 560 + 8, g.XDaLiraDireita);
        Assert.Equal(g.Direita, g.XDaLiraDireita + 80 + 8);
    }

    [Fact]
    public void O_movel_inteiro_mede_366_com_a_hera_e_cabe_na_area()
    {
        var g = GeometriaDaEstanteVazia.Calcular(1280, 744, false);

        var topoDaHera = g.TopoDaCornija - 32;
        Assert.Equal(366, g.YDaBase + 30 - topoDaHera);
        Assert.Equal((744 - 366) / 2.0, topoDaHera, 1);
    }

    [Fact]
    public void Area_baixa_demais_nunca_corta_a_hera_para_cima_do_topo()
    {
        var g = GeometriaDaEstanteVazia.Calcular(1280, 200, false);

        Assert.True(g.TopoDaCornija - 32 >= 0);
    }

    [Fact]
    public void Os_postes_ligam_a_cornija_a_lira_e_a_tabua_a_base()
    {
        var g = GeometriaDaEstanteVazia.Calcular(1280, 744, false);

        Assert.Equal(g.Vao.Y - 2, g.YDoPosteDeCima);
        Assert.Equal(g.YDaLira + 6, g.YDoPosteDeCima + g.AlturaDoPosteDeCima); // desce ate 6 px dentro da lira
        Assert.Equal(g.YDaTabua + 18, g.YDoPosteDeBaixo);
        Assert.Equal(g.YDaBase + 2, g.YDoPosteDeBaixo + g.AlturaDoPosteDeBaixo); // ate 2 px dentro da base
    }
}
