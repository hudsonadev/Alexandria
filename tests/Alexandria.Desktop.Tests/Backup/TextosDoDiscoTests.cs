using Alexandria.Application.Erros;
using Alexandria.Desktop.Backup;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Backup;

/// <summary>
/// Textos de backup que citam o disco (BACKUP-RESTAURACAO.md 17.7, R-2) e o aviso de erro inesperado (R-1): corretos COM e SEM letra de unidade,
/// sem "em esse disco" nem "no disco esse disco". Funcoes puras: nenhuma janela.
/// </summary>
public sealed class TextosDoDiscoTests
{
    private static Erro Erro(CodigoErro codigo, DetalheDoErro? detalhe = null) => new(codigo, "Mensagem da logica sem acento", detalhe);

    private static void SemFrasesQuebradas(params string[] textos)
    {
        foreach (var texto in textos)
        {
            Assert.DoesNotContain("em esse", texto);
            Assert.DoesNotContain("disco esse", texto);
        }
    }

    [Fact]
    public void Erro_de_backup_sem_espaco_diz_em_letra_ou_nesse_disco()
    {
        var detalhe = new DetalheDoErro(SubcausaDoErro.Nenhuma, 2_000_000_000, 500_000_000);
        var erro = Erro(CodigosDeErro.Backup.SemEspaco, detalhe);

        var comLetra = TextosDeBackup.ErroDeBackup(erro, @"D:\Backups");
        Assert.Equal("O backup não foi feito: falta espaço em D:", comLetra.Titulo);

        var semLetra = TextosDeBackup.ErroDeBackup(erro, @"\\servidor\pasta\Backups");
        Assert.Equal("O backup não foi feito: falta espaço nesse disco", semLetra.Titulo);

        var vazio = TextosDeBackup.ErroDeBackup(Erro(CodigosDeErro.Backup.SemEspaco), "");
        Assert.Equal("O backup não foi feito: falta espaço nesse disco", vazio.Titulo);
        SemFrasesQuebradas(comLetra.Titulo, comLetra.Detalhe, semLetra.Titulo, semLetra.Detalhe, vazio.Titulo, vazio.Detalhe);
    }

    [Theory]
    [InlineData("C:", " livres no disco C:, onde fica a biblioteca, e há ")]
    [InlineData("", " livres no disco onde fica a biblioteca, e há ")]
    [InlineData("esse disco", " livres no disco onde fica a biblioteca, e há ")]
    public void Preparo_sem_espaco_nao_repete_o_disco(string disco, string trecho)
    {
        var detalhe = new DetalheDoErro(SubcausaDoErro.Nenhuma, 2_000_000_000, 500_000_000);
        var texto = TextosDeBackup.ErroDePreparo(Erro(CodigosDeErro.Restauracao.SemEspaco, detalhe), disco, 1_000_000, null);
        Assert.StartsWith("Ela precisa de cerca de ", texto.Corpo);
        Assert.Contains(trecho, texto.Corpo);
        SemFrasesQuebradas(texto.Titulo, texto.Corpo, texto.Passo);
    }

    [Fact]
    public void Preparo_sem_espaco_e_sem_numero_de_livres_tambem_fica_correto_nos_dois_casos()
    {
        var comLetra = TextosDeBackup.ErroDePreparo(Erro(CodigosDeErro.Restauracao.SemEspaco), "C:", 1_000_000, null);
        var semLetra = TextosDeBackup.ErroDePreparo(Erro(CodigosDeErro.Restauracao.SemEspaco), "", 1_000_000, null);
        Assert.EndsWith("livres no disco C:, onde fica a biblioteca.", comLetra.Corpo);
        Assert.EndsWith("livres no disco onde fica a biblioteca.", semLetra.Corpo);
        SemFrasesQuebradas(comLetra.Corpo, semLetra.Corpo);
    }

    [Fact]
    public void Preparo_falha_na_area_e_nao_agendada_dizem_o_disco_ou_a_biblioteca()
    {
        var area = Erro(CodigosDeErro.Restauracao.FalhaNaArea);
        var agenda = Erro(CodigosDeErro.Restauracao.NaoAgendada);

        Assert.Equal("O ALEXANDRIA não conseguiu gravar na pasta temporária do disco C:.", TextosDeBackup.ErroDePreparo(area, "C:", 1, null).Corpo);
        Assert.Equal("O ALEXANDRIA não conseguiu gravar na pasta temporária da biblioteca.", TextosDeBackup.ErroDePreparo(area, "", 1, null).Corpo);
        Assert.Equal("O registro dela não pôde ser gravado no disco C:.", TextosDeBackup.ErroDePreparo(agenda, "C:", 1, null).Corpo);
        Assert.Equal("O registro dela não pôde ser gravado no disco da biblioteca.", TextosDeBackup.ErroDePreparo(agenda, "", 1, null).Corpo);
        Assert.Equal("O registro dela não pôde ser gravado no disco da biblioteca.", TextosDeBackup.ErroDePreparo(agenda, TextosDeBackup.DiscoSemLetra, 1, null).Corpo);
    }

    [Fact]
    public void Erro_inesperado_diz_o_que_houve_e_a_acao_conforme_a_secao_17_7()
    {
        Assert.Equal("O backup ou a restauração parou por um erro inesperado", TextosDeBackup.TituloDoErroInesperado);
        Assert.Equal("Tente de novo pelo menu de três pontos, no alto da biblioteca. Os detalhes estão no log.", TextosDeBackup.DetalheDoErroInesperado);
    }

    [Theory]
    [InlineData(1, "1 livro do backup está sem o PDF. Ele volta com as anotações, mas sem as páginas.")]
    [InlineData(2, "2 livros do backup estão sem o PDF. Eles voltam com as anotações, mas sem as páginas.")]
    public void Aviso_de_ausentes_concorda_no_singular_e_no_plural(int quantidade, string esperado) =>
        Assert.Equal(esperado, TextosDeBackup.AvisoDeAusentesNoBackup(quantidade));
}
