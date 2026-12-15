using Alexandria.Application.Leitura;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Leitura;

/// <summary>E4-2: a regra de "ja estava destacado" (cobertura por area) e os limites dos destaques.</summary>
public sealed class GeometriaDeDestaquesTests
{
    private static RetanguloNormalizado R(double x0, double y0, double x1, double y1) => new(x0, y0, x1, y1);

    [Fact]
    public void Sem_destaques_existentes_ou_sem_area_nova_a_cobertura_e_zero()
    {
        Assert.Equal(0, GeometriaDeDestaques.FracaoCoberta([R(0.1, 0.1, 0.5, 0.2)], []));
        Assert.Equal(0, GeometriaDeDestaques.FracaoCoberta([], [R(0.1, 0.1, 0.5, 0.2)]));
    }

    [Fact]
    public void Retangulo_igual_ou_contido_esta_coberto_por_inteiro()
    {
        var existente = new[] { R(0.1, 0.1, 0.9, 0.2) };

        Assert.Equal(1, GeometriaDeDestaques.FracaoCoberta([R(0.1, 0.1, 0.9, 0.2)], existente), 12);
        Assert.Equal(1, GeometriaDeDestaques.FracaoCoberta([R(0.3, 0.12, 0.4, 0.18)], existente), 12);
    }

    [Fact]
    public void Cobertura_parcial_e_a_fracao_da_area_nova()
    {
        // novo: 0,4 x 0,1; existente cobre a metade esquerda
        var f = GeometriaDeDestaques.FracaoCoberta([R(0.1, 0.1, 0.5, 0.2)], [R(0.0, 0.0, 0.3, 0.5)]);

        Assert.Equal(0.5, f, 9);
    }

    [Fact]
    public void Retangulos_novos_que_se_sobrepoem_contam_a_area_uma_vez_so()
    {
        var f = GeometriaDeDestaques.FracaoCoberta([R(0.1, 0.1, 0.3, 0.2), R(0.2, 0.1, 0.4, 0.2)], [R(0.1, 0.1, 0.4, 0.2)]);

        Assert.Equal(1, f, 9);
    }

    [Fact]
    public void Existentes_que_se_sobrepoem_tambem_nao_contam_em_dobro()
    {
        var f = GeometriaDeDestaques.FracaoCoberta([R(0.1, 0.1, 0.5, 0.2)], [R(0.1, 0.1, 0.3, 0.2), R(0.2, 0.1, 0.3, 0.2)]);

        Assert.Equal(0.5, f, 9);
    }

    [Fact]
    public void Dois_existentes_que_juntos_cobrem_o_novo_somam()
    {
        var f = GeometriaDeDestaques.FracaoCoberta([R(0.1, 0.1, 0.5, 0.2)], [R(0.1, 0.1, 0.3, 0.2), R(0.3, 0.1, 0.5, 0.2)]);

        Assert.Equal(1, f, 9);
    }

    [Fact]
    public void Rects_que_so_se_tocam_na_borda_nao_cobrem_nada()
    {
        Assert.Equal(0, GeometriaDeDestaques.FracaoCoberta([R(0.1, 0.1, 0.3, 0.2)], [R(0.3, 0.1, 0.5, 0.2)]));
        Assert.Equal(0, GeometriaDeDestaques.FracaoCoberta([R(0.1, 0.1, 0.3, 0.2)], [R(0.1, 0.2, 0.3, 0.3)]));
    }

    [Fact]
    public void Limites_dos_destaques_sao_os_do_banco_e_da_arquitetura()
    {
        Assert.Equal(500, LimitesDeDestaque.RetangulosPorDestaque);
        Assert.Equal(2, LimitesDeDestaque.PaginasPorSelecao);
        Assert.Equal(20_000, LimitesDeDestaque.CaracteresDaCitacao);
        Assert.Equal(2_000, LimitesDeDestaque.PorLivro);
        Assert.Equal(0.95, CriarDestaque.LimiteDeRepeticao);
    }
}
