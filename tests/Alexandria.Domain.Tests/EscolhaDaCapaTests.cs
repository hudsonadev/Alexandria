namespace Alexandria.Domain.Tests;

/// <summary>A escolha da capa (DEC-055): invariantes do modo/pagina e a regra de leitura "pagina que nao existe mais vale pagina 1, sem apagar a escolha".</summary>
public class EscolhaDaCapaTests
{
    [Fact]
    public void O_padrao_e_a_pagina_1_sem_numero()
    {
        EscolhaDaCapa padrao = default;

        Assert.Equal(ModoDaCapa.Primeira, padrao.Modo);
        Assert.Null(padrao.Pagina);
        Assert.Equal(EscolhaDaCapa.Primeira, padrao);
        Assert.Equal(1, padrao.PaginaDaCapa(340));
    }

    [Fact]
    public void Livro_sem_escolha_expressa_tem_capa_primeira()
    {
        var livro = new Livro(
            LivroId.Novo(DateTimeOffset.UnixEpoch), "Titulo", null, null, null, null, FonteDosMetadados.Pdf, "livros/x/a.pdf", "a.pdf", 10,
            new HashSha256(new string('a', 64)), 5, SituacaoTexto.Ok, 1, DateTimeOffset.UnixEpoch, null);

        Assert.Equal(EscolhaDaCapa.Primeira, livro.Capa);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Pagina_menor_que_1_e_recusada_no_modo_pagina(int pagina)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => EscolhaDaCapa.DaPagina(pagina));
        Assert.Throws<ArgumentOutOfRangeException>(() => new EscolhaDaCapa(ModoDaCapa.Pagina, pagina));
    }

    [Fact]
    public void Modo_pagina_exige_numero_e_os_outros_modos_o_proibem()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new EscolhaDaCapa(ModoDaCapa.Pagina));
        Assert.Throws<ArgumentException>(() => new EscolhaDaCapa(ModoDaCapa.Primeira, 3));
        Assert.Throws<ArgumentException>(() => new EscolhaDaCapa(ModoDaCapa.Desenhada, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new EscolhaDaCapa((ModoDaCapa)9));
    }

    [Theory]
    [InlineData(1, 340, 1)]
    [InlineData(2, 340, 2)]
    [InlineData(340, 340, 340)] // a ultima pagina existe
    [InlineData(341, 340, 1)] // uma alem do fim: pagina 1
    [InlineData(5000, 12, 1)]
    public void Pagina_escolhida_vale_se_existe_e_pagina_1_se_passou_do_total(int escolhida, int total, int esperada)
    {
        Assert.Equal(esperada, EscolhaDaCapa.DaPagina(escolhida).PaginaDaCapa(total));
    }

    [Fact]
    public void A_pagina_alem_do_total_nao_apaga_a_escolha_guardada()
    {
        var escolha = EscolhaDaCapa.DaPagina(50);

        Assert.Equal(1, escolha.PaginaDaCapa(10));
        Assert.Equal(50, escolha.Pagina); // voltar o PDF antigo restaura a escolha
        Assert.Equal(50, escolha.PaginaDaCapa(100));
    }

    [Fact]
    public void Capa_desenhada_nao_tem_pagina_para_renderizar()
    {
        Assert.Null(EscolhaDaCapa.Desenhada.PaginaDaCapa(340));
        Assert.Null(EscolhaDaCapa.Desenhada.Pagina);
    }
}
