using Alexandria.Application.Catalogo;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;

namespace Alexandria.Desktop.Tests.Estante;

/// <summary>
/// LEITOR-ERROS 13.4: o dialogo de remover e o aviso depois de remover contam marcadores, destaques e notas (so os que existem, nessa ordem),
/// com concordancia de numero, genero e artigo. Todas as 7 combinacoes de presenca e as variacoes de singular e plural.
/// </summary>
public sealed class FormatadorDeMarcasTests
{
    [Theory]
    // as 7 combinacoes de presenca, no plural
    [InlineData(2, 3, 1, "Nas duas opções, os 2 marcadores, 3 destaques e 1 nota deste livro são apagados de vez.")]
    [InlineData(2, 3, 0, "Nas duas opções, os 2 marcadores e 3 destaques deste livro são apagados de vez.")]
    [InlineData(2, 0, 4, "Nas duas opções, os 2 marcadores e 4 notas deste livro são apagados de vez.")]
    [InlineData(0, 3, 4, "Nas duas opções, os 3 destaques e 4 notas deste livro são apagados de vez.")]
    [InlineData(2, 0, 0, "Nas duas opções, os 2 marcadores deste livro são apagados de vez.")]
    [InlineData(0, 3, 0, "Nas duas opções, os 3 destaques deste livro são apagados de vez.")]
    [InlineData(0, 0, 4, "Nas duas opções, as 4 notas deste livro são apagadas de vez.")]
    // singular: o artigo concorda com o primeiro item e o verbo com o conjunto
    [InlineData(1, 0, 0, "Nas duas opções, o 1 marcador deste livro é apagado de vez.")]
    [InlineData(0, 1, 0, "Nas duas opções, o 1 destaque deste livro é apagado de vez.")]
    [InlineData(0, 0, 1, "Nas duas opções, a 1 nota deste livro é apagada de vez.")]
    [InlineData(1, 1, 1, "Nas duas opções, o 1 marcador, 1 destaque e 1 nota deste livro são apagados de vez.")]
    [InlineData(1, 2, 3, "Nas duas opções, o 1 marcador, 2 destaques e 3 notas deste livro são apagados de vez.")]
    [InlineData(0, 1, 2, "Nas duas opções, o 1 destaque e 2 notas deste livro são apagados de vez.")]
    [InlineData(0, 2, 1, "Nas duas opções, os 2 destaques e 1 nota deste livro são apagados de vez.")]
    public void A_frase_de_perda_da_Estante_conta_as_tres_marcas_e_concorda(int marcadores, int destaques, int notas, string esperado)
    {
        Assert.Equal(esperado, FormatadorDeTextos.PerdaDasAnotacoes(marcadores, destaques, notas));
    }

    [Theory]
    [InlineData(2, 3, 1, "Os 2 marcadores, 3 destaques e 1 nota deste livro são apagados de vez.")]
    [InlineData(1, 0, 0, "O 1 marcador deste livro é apagado de vez.")]
    [InlineData(0, 0, 1, "A 1 nota deste livro é apagada de vez.")]
    [InlineData(0, 0, 2, "As 2 notas deste livro são apagadas de vez.")]
    [InlineData(0, 2, 0, "Os 2 destaques deste livro são apagados de vez.")]
    public void A_variante_sem_PDF_nao_diz_nas_duas_opcoes(int marcadores, int destaques, int notas, string esperado)
    {
        Assert.Equal(esperado, FormatadorDeTextos.PerdaDasAnotacoes(marcadores, destaques, notas, nasDuasOpcoes: false));
    }

    [Fact]
    public void Sem_nenhuma_marca_nao_ha_frase_nem_contagem()
    {
        Assert.Null(FormatadorDeTextos.PerdaDasAnotacoes(0, 0, 0));
        Assert.Null(FormatadorDeTextos.PerdaDasAnotacoes(0, 0, 0, nasDuasOpcoes: false));
        Assert.Null(FormatadorDeTextos.ContagemDeAnotacoes(0, 0, 0));
        Assert.Null(FormatadorDeTextos.AnotacoesApagadas(0, 0, 0));
        Assert.False(new RemocaoViewModel("X", new ContagemRemocao(0, 0, 0)).TemTextoDaPerda);
        Assert.True(new RemocaoViewModel("X", new ContagemRemocao(0, 0, 3)).TemTextoDaPerda);
    }

    [Theory]
    [InlineData(2, 3, 1, "2 marcadores, 3 destaques e 1 nota apagados")]
    [InlineData(1, 1, 1, "1 marcador, 1 destaque e 1 nota apagados")]
    [InlineData(2, 3, 0, "2 marcadores e 3 destaques apagados")]
    [InlineData(2, 0, 4, "2 marcadores e 4 notas apagados")]
    [InlineData(0, 3, 1, "3 destaques e 1 nota apagados")]
    [InlineData(0, 1, 1, "1 destaque e 1 nota apagados")]
    [InlineData(1, 0, 0, "1 marcador apagado")]
    [InlineData(2, 0, 0, "2 marcadores apagados")]
    [InlineData(0, 1, 0, "1 destaque apagado")]
    [InlineData(0, 2, 0, "2 destaques apagados")]
    [InlineData(0, 0, 1, "1 nota apagada")]
    [InlineData(0, 0, 2, "2 notas apagadas")]
    public void O_aviso_de_remocao_concorda_com_as_tres_marcas(int marcadores, int destaques, int notas, string esperado)
    {
        Assert.Equal(esperado, FormatadorDeTextos.AnotacoesApagadas(marcadores, destaques, notas));
    }

    [Theory]
    [InlineData(2, 3, 1, "2 marcadores, 3 destaques e 1 nota")]
    [InlineData(0, 3, 1, "3 destaques e 1 nota")]
    [InlineData(0, 0, 2, "2 notas")]
    public void A_contagem_e_uma_lista_com_virgulas_e_e_antes_do_ultimo(int marcadores, int destaques, int notas, string esperado)
    {
        Assert.Equal(esperado, FormatadorDeTextos.ContagemDeAnotacoes(marcadores, destaques, notas));
    }

    [Fact]
    public void O_dialogo_sem_PDF_nao_tem_opcoes_nem_apagar_o_pdf_e_diz_que_ele_ja_nao_estava_na_pasta()
    {
        var dialogo = new RemocaoViewModel("Meditações", new ContagemRemocao(Destaques: 3, Notas: 1, Marcadores: 2), pdfPresente: false);

        Assert.Equal("Remover “Meditações”?", dialogo.Titulo);
        Assert.Equal("Os 2 marcadores, 3 destaques e 1 nota deste livro são apagados de vez.", dialogo.TextoDaPerda);
        Assert.Equal("O PDF já não estava na pasta da biblioteca.", dialogo.TextoDoPdf);
        Assert.False(dialogo.TemOpcoesDePdf);

        dialogo.ApagarOPdf = true; // nao ha o que apagar: o modo nao muda
        Assert.False(dialogo.ApagarOPdf);
        Assert.True(dialogo.SoDaBiblioteca);
        Assert.Equal(ModoRemocao.SoDaBiblioteca, dialogo.Modo);
        Assert.Equal("Remover", dialogo.TextoDoBotao);
        Assert.False(dialogo.BotaoEhPerigoCheio);
    }

    [Fact]
    public void O_dialogo_com_PDF_conta_marcadores_e_oferece_as_duas_opcoes()
    {
        var dialogo = new RemocaoViewModel("Meditações", new ContagemRemocao(Destaques: 3, Notas: 1, Marcadores: 2));

        Assert.Equal("Nas duas opções, os 2 marcadores, 3 destaques e 1 nota deste livro são apagados de vez.", dialogo.TextoDaPerda);
        Assert.True(dialogo.TemOpcoesDePdf);
        Assert.Null(dialogo.TextoDoPdf);
        dialogo.ApagarOPdf = true;
        Assert.Equal(ModoRemocao.ApagarTambemOPdf, dialogo.Modo);
    }

    [Fact]
    public void O_aviso_depois_de_remover_conta_marcadores_e_com_PDF_continua_com_a_frase_do_destino()
    {
        var aviso = EstanteViewModel.AvisoDeRemocao(new RelatorioRemocao(
            "Meditações", new ContagemRemocao(3, 1, 2), ModoRemocao.SoDaBiblioteca, DestinoDoPdf.ContinuaNaPasta, null, null));

        Assert.Equal("“Meditações” saiu da biblioteca", aviso.Titulo);
        Assert.Equal("2 marcadores, 3 destaques e 1 nota apagados. O PDF continua na pasta da biblioteca.", aviso.Detalhe);
    }

    [Fact]
    public void O_aviso_do_livro_sem_PDF_nao_fala_do_pdf_e_sem_marcas_so_tem_a_primeira_linha()
    {
        var comMarcas = EstanteViewModel.AvisoDeRemocao(new RelatorioRemocao(
            "Meditações", new ContagemRemocao(3, 1, 2), ModoRemocao.SoDaBiblioteca, DestinoDoPdf.JaNaoEstavaNaPasta, null, null));
        var semMarcas = EstanteViewModel.AvisoDeRemocao(new RelatorioRemocao(
            "Meditações", new ContagemRemocao(0, 0, 0), ModoRemocao.SoDaBiblioteca, DestinoDoPdf.JaNaoEstavaNaPasta, null, null));

        Assert.Equal("2 marcadores, 3 destaques e 1 nota apagados.", comMarcas.Detalhe);
        Assert.DoesNotContain("PDF", comMarcas.Detalhe);
        Assert.Null(semMarcas.Detalhe);
        Assert.Equal("“Meditações” saiu da biblioteca", semMarcas.Titulo);
    }

    [Fact]
    public void Apagar_tambem_o_pdf_que_ja_nao_estava_na_pasta_mantem_a_frase_aprovada()
    {
        var aviso = EstanteViewModel.AvisoDeRemocao(new RelatorioRemocao(
            "X", new ContagemRemocao(0, 0, 0), ModoRemocao.ApagarTambemOPdf, DestinoDoPdf.JaNaoEstavaNaPasta, null, null));

        Assert.Equal("O PDF já não estava na pasta da biblioteca.", aviso.Detalhe);
    }
}
