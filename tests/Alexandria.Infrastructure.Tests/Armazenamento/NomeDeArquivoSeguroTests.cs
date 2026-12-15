using System.Text;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

public sealed class NomeDeArquivoSeguroTests
{
    [Theory]
    [InlineData(@"../../evil.pdf", "evil.pdf")]
    [InlineData(@"..\..\evil.pdf", "evil.pdf")]
    [InlineData(@"C:\Windows\System32\a.pdf", "a.pdf")]
    [InlineData(@"\\srv\share\x.pdf", "x.pdf")]
    [InlineData(@"\\?\C:\a.pdf", "a.pdf")]
    [InlineData("A.PDF", "A.pdf")]
    [InlineData("a.pdf.", "a.pdf")]
    [InlineData("a.pdf   ", "a.pdf")]
    [InlineData("a. . .pdf", "a.pdf")]
    [InlineData("a:b.pdf", "a_b.pdf")]
    [InlineData("a.pdf:Zone.Identifier", "a.pdf_Zone.Identifier.pdf")]
    [InlineData("a<b>c|d?e*f\"g.pdf", "a_b_c_d_e_f_g.pdf")]
    [InlineData("tab\there\r\n.pdf", "tabhere.pdf")]
    [InlineData("abc\u202Efdp.exe", "abcfdp.exe.pdf")]
    [InlineData("a\u2028b.pdf", "a_b.pdf")]
    [InlineData("relatório de leitura – edição nº 1 ção.pdf", "relatório de leitura – edição nº 1 ção.pdf")]
    [InlineData("  espaco no inicio.pdf", "espaco no inicio.pdf")]
    [InlineData("sem extensao", "sem extensao.pdf")]
    [InlineData("livro.txt", "livro.txt.pdf")]
    public void Sanitiza_nomes_hostis(string entrada, string esperado)
    {
        Assert.Equal(esperado, NomeDeArquivoSeguro.Sanitizar(entrada));
    }

    [Fact]
    public void Substituto_solto_vira_sublinhado()
    {
        Assert.Equal("a_b.pdf", NomeDeArquivoSeguro.Sanitizar("a\uD800b.pdf"));
        Assert.Equal("_.pdf", NomeDeArquivoSeguro.Sanitizar("\uDC00"));
    }

    [Theory]
    [InlineData("CON.pdf", "_CON.pdf")]
    [InlineData("con", "_con.pdf")]
    [InlineData("NUL", "_NUL.pdf")]
    [InlineData("nul.txt", "_nul.txt.pdf")]
    [InlineData("PRN.pdf", "_PRN.pdf")]
    [InlineData("AUX", "_AUX.pdf")]
    [InlineData("COM1.pdf", "_COM1.pdf")]
    [InlineData("com9", "_com9.pdf")]
    [InlineData("COM0", "_COM0.pdf")]
    [InlineData("LPT1.pdf", "_LPT1.pdf")]
    [InlineData("COM\u00B9", "_COM\u00B9.pdf")]
    [InlineData("CONIN$", "_CONIN$.pdf")]
    [InlineData("CON .pdf", "_CON.pdf")]
    [InlineData("CONSOLE.pdf", "CONSOLE.pdf")]
    [InlineData("COM10.pdf", "COM10.pdf")]
    public void Nomes_de_dispositivo_ganham_prefixo(string entrada, string esperado)
    {
        Assert.Equal(esperado, NomeDeArquivoSeguro.Sanitizar(entrada));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    [InlineData(".pdf")]
    [InlineData(@"pasta\")]
    [InlineData("\u0001\u0002")]
    public void Nome_vazio_ou_so_de_lixo_vira_nome_padrao(string? entrada)
    {
        Assert.Equal("livro.pdf", NomeDeArquivoSeguro.Sanitizar(entrada));
    }

    [Fact]
    public void Nome_longo_e_truncado_em_80_caracteres_mais_extensao()
    {
        var resultado = NomeDeArquivoSeguro.Sanitizar(new string('a', 300) + ".pdf");

        Assert.Equal(new string('a', 80) + ".pdf", resultado);
    }

    [Fact]
    public void Truncamento_nao_parte_par_substituto_nem_sequencia_combinada()
    {
        var emojis = NomeDeArquivoSeguro.Sanitizar(string.Concat(Enumerable.Repeat("😀", 200)));
        var combinados = NomeDeArquivoSeguro.Sanitizar(string.Concat(Enumerable.Repeat("e\u0301", 200)));

        Assert.Equal(string.Concat(Enumerable.Repeat("😀", 40)) + ".pdf", emojis);
        Assert.Equal(string.Concat(Enumerable.Repeat("\u00E9", 80)) + ".pdf", combinados);
        Assert.True(NomeDeArquivoSeguro.EhSeguro(emojis));
    }

    [Fact]
    public void Truncamento_que_termina_em_espaco_ou_ponto_e_reaparado()
    {
        var resultado = NomeDeArquivoSeguro.Sanitizar(new string('a', 79) + " .bbb");

        Assert.Equal(new string('a', 79) + ".pdf", resultado);
    }

    [Fact]
    public void Truncamento_que_expoe_nome_reservado_ainda_ganha_prefixo()
    {
        var resultado = NomeDeArquivoSeguro.Sanitizar("CON" + new string(' ', 200) + "x");

        Assert.Equal("_CON.pdf", resultado);
    }

    [Fact]
    public void Unicode_nfc_e_nfd_dao_o_mesmo_nome()
    {
        var nfc = NomeDeArquivoSeguro.Sanitizar("a\u00E7\u00E3o \u00E9.pdf");
        var nfd = NomeDeArquivoSeguro.Sanitizar("a\u0063\u0327a\u0303o e\u0301.pdf");

        Assert.Equal(nfc, nfd);
        Assert.True(nfd.IsNormalized(NormalizationForm.FormC));
    }

    [Fact]
    public void Todo_resultado_e_seguro_para_uma_bateria_de_entradas()
    {
        var entradas = new[]
        {
            "..", ".", "../", "a/../../b", "COM1.", "LPT2 .pdf", "\u0000", "nul\0", @"a\b\c:d.pdf", "a.pdf.pdf.pdf",
            new string('\u00E7', 500), new string(' ', 400), "\uFEFFa.pdf", "a\u200Bb.pdf", "\uDC00\uD800", "~$a.pdf", "CON:.pdf",
        };

        foreach (var entrada in entradas)
        {
            var resultado = NomeDeArquivoSeguro.Sanitizar(entrada);
            Assert.True(NomeDeArquivoSeguro.EhSeguro(resultado), $"Inseguro para a entrada de indice {Array.IndexOf(entradas, entrada)}");
            Assert.EndsWith(".pdf", resultado);
            Assert.True(resultado.Length <= 84);
        }
    }

    [Theory]
    [InlineData("a.pdf", true)]
    [InlineData("Vol..1.pdf", true)]
    [InlineData("a b ç.pdf", true)]
    [InlineData("", false)]
    [InlineData("..", false)]
    [InlineData("a.pdf ", false)]
    [InlineData("a.pdf.", false)]
    [InlineData(" a.pdf", false)]
    [InlineData("a:b.pdf", false)]
    [InlineData("a/b.pdf", false)]
    [InlineData(@"a\b.pdf", false)]
    [InlineData("CON.pdf", false)]
    [InlineData("a\0.pdf", false)]
    [InlineData("a\n.pdf", false)]
    public void Confere_nome_ja_gravado(string nome, bool esperado)
    {
        Assert.Equal(esperado, NomeDeArquivoSeguro.EhSeguro(nome));
    }

    [Fact]
    public void Nome_gravado_acima_de_255_e_recusado()
    {
        Assert.False(NomeDeArquivoSeguro.EhSeguro(new string('a', 256)));
        Assert.True(NomeDeArquivoSeguro.EhSeguro(new string('a', 255)));
    }
}
