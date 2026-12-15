using Alexandria.Infrastructure.Backup;

namespace Alexandria.Infrastructure.Tests.Backup;

public sealed class NomesDoPacoteTests
{
    [Theory]
    [InlineData("alexandria.db")]
    [InlineData("manifesto.json")]
    [InlineData("livros/019b3c1e-7a00-7000-8000-000000000001/Dom Casmurro.pdf")]
    [InlineData("livros/019b3c1e-7a00-7000-8000-000000000001/relatório – ção 日本.pdf")]
    [InlineData("livros/a/b.pdf")]
    public void Nomes_legitimos_passam(string nome) => Assert.True(NomeDeEntradaDoPacote.EhSeguro(nome), nome);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../fuga.pdf")]
    [InlineData("livros/../../fuga.pdf")]
    [InlineData("livros/./a.pdf")]
    [InlineData("/absoluto.pdf")]
    [InlineData("\\\\servidor\\x\\a.pdf")]
    [InlineData("C:\\Windows\\a.pdf")]
    [InlineData("C:/Windows/a.pdf")]
    [InlineData("livros\\a.pdf")]
    [InlineData("livros//a.pdf")]
    [InlineData("livros/a.pdf/")]
    [InlineData("livros/CON")]
    [InlineData("livros/con.txt")]
    [InlineData("livros/NUL.pdf")]
    [InlineData("livros/COM1.pdf")]
    [InlineData("livros/lpt9.pdf")]
    [InlineData("livros/AUX/a.pdf")]
    [InlineData("livros/a.pdf.")]
    [InlineData("livros/a.pdf ")]
    [InlineData("livros/ a.pdf")]
    [InlineData("livros/a:fluxo.pdf")]
    [InlineData("livros/a?.pdf")]
    [InlineData("livros/a*.pdf")]
    [InlineData("livros/a|b.pdf")]
    [InlineData("livros/a\"b.pdf")]
    [InlineData("livros/a<b>.pdf")]
    [InlineData("livros/a\u0000b.pdf")]
    [InlineData("livros/a\nb.pdf")]
    public void Nomes_perigosos_sao_recusados(string? nome) => Assert.False(NomeDeEntradaDoPacote.EhSeguro(nome), nome);

    [Fact]
    public void Segmento_e_nome_muito_longos_sao_recusados()
    {
        Assert.False(NomeDeEntradaDoPacote.EhSeguro("livros/" + new string('a', 256)));
        Assert.True(NomeDeEntradaDoPacote.EhSeguro("livros/" + new string('a', 255)));
        Assert.False(NomeDeEntradaDoPacote.EhSeguro(string.Join("/", Enumerable.Repeat(new string('a', 200), 6))));
    }

    [Fact]
    public void Nome_do_backup_tem_o_padrao_e_o_sufixo_deterministico()
    {
        var hora = new DateTimeOffset(2026, 1, 2, 3, 4, 59, TimeSpan.FromHours(-3));

        Assert.Equal("ALEXANDRIA-2026-01-02-0304.alexandria-backup", NomeDoBackup.Compor(hora, 1));
        Assert.Equal("ALEXANDRIA-2026-01-02-0304-2.alexandria-backup", NomeDoBackup.Compor(hora, 2));
        Assert.Equal("ALEXANDRIA-2026-01-02-0304-17.alexandria-backup", NomeDoBackup.Compor(hora, 17));
        Assert.Throws<ArgumentOutOfRangeException>(() => NomeDoBackup.Compor(hora, 0));
    }

    [Fact]
    public void Nome_do_backup_usa_a_cultura_invariante_e_zeros_a_esquerda()
    {
        var anterior = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ar-SA"); // calendario e digitos diferentes
            Assert.Equal("ALEXANDRIA-2026-01-02-0005.alexandria-backup", NomeDoBackup.Compor(new DateTimeOffset(2026, 1, 2, 0, 5, 0, TimeSpan.Zero), 1));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = anterior;
        }
    }
}
