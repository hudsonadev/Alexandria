using Alexandria.Application.Busca;
using Alexandria.Application.Extracao;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>DEC-045 (E5-5): o normalizador dobra letras sem decomposicao Unicode, no indice e na consulta (a MESMA funcao), e a versao sobe para 2.</summary>
public sealed class DobraDeLetrasTests
{
    private readonly NormalizadorDeTexto _n = new();

    [Fact]
    public void A_versao_do_normalizador_e_2_para_a_reindexacao_por_versao_refazer_os_livros_da_versao_1()
    {
        Assert.Equal(2, NormalizadorDeTexto.Versao);
        Assert.Equal(2, _n.VersaoDoNormalizador);
    }

    [Theory]
    [InlineData("ø", "o")]
    [InlineData("Ø", "O")]
    [InlineData("ł", "l")]
    [InlineData("Ł", "L")]
    [InlineData("đ", "d")]
    [InlineData("Đ", "D")]
    [InlineData("ħ", "h")]
    [InlineData("Ħ", "H")]
    [InlineData("ŧ", "t")]
    [InlineData("Ŧ", "T")]
    [InlineData("ı", "i")]
    public void Cada_letra_da_tabela_vira_a_sua_base_preservando_a_caixa(string entrada, string esperado) =>
        Assert.Equal(esperado, _n.Normalizar(entrada));

    [Theory]
    [InlineData("Søren Kierkegaard", "Soren Kierkegaard")]
    [InlineData("Łódź", "Lódź")] // so as letras da tabela mudam; o acento fica para o tokenizador do FTS
    [InlineData("ınıcıo", "inicio")]
    [InlineData("Hađi Hħ", "Hadi Hh")]
    public void Dobra_no_meio_do_texto(string entrada, string esperado) => Assert.Equal(esperado, _n.Normalizar(entrada));

    [Fact]
    public void Dobra_e_idempotente_e_nao_mexe_em_letras_comuns()
    {
        var saida = _n.Normalizar("Søren Łódź ı");

        Assert.Equal(saida, _n.Normalizar(saida));
        Assert.Equal("coracao pessego", _n.Normalizar("coracao pessego"));
        Assert.Equal("açaí ÂNGULO", _n.Normalizar("açaí ÂNGULO"));
    }

    [Theory]
    [InlineData("soren", "Søren")]
    [InlineData("Søren", "soren")]
    [InlineData("lodz", "Łodz")]
    [InlineData("ı", "i")]
    public void A_consulta_digitada_com_ou_sem_a_letra_gera_a_mesma_expressao_do_texto_indexado(string digitado, string indexado)
    {
        var construtor = new ConstrutorDeConsultaFts();

        var consulta = construtor.Construir(digitado);
        var doIndice = construtor.Construir(indexado);

        Assert.False(consulta.EstaVazia);
        Assert.Equal(doIndice.Expressao.ToLowerInvariant(), consulta.Expressao.ToLowerInvariant());
    }
}
