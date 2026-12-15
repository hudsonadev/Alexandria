using UglyToad.PdfPig;
using UglyToad.PdfPig.Exceptions;

namespace Alexandria.Infrastructure.Tests.Fixtures;

public sealed class PdfsSinteticosTests
{
    public static TheoryData<string> NomesValidos() => [.. PdfsSinteticos.Todos.Where(f => f.Valido).Select(f => f.Nome)];

    [Fact]
    public void Catalogo_cobre_os_casos_do_plano_de_testes()
    {
        var nomes = PdfsSinteticos.Todos.Select(f => f.Nome).ToHashSet();

        foreach (var esperado in new[]
        {
            "texto-simples.pdf", "quarenta-paginas.pdf", "texto-variado.pdf", "rotate-180.pdf",
            "rotate-uniforme-90.pdf", "rotate-uniforme-180.pdf", "rotate-uniforme-270.pdf",
            "borda-cropbox.pdf", "texto-inclinado.pdf", "texto-vertical.pdf", "sem-texto.pdf", "misto.pdf",
            "protegido-abrir.pdf", "protegido-dono.pdf", "truncado.pdf", "truncado-fim.pdf",
            "bytes-corrompidos.pdf", "nao-e-pdf.pdf", "vazio.pdf",
        })
            Assert.Contains(esperado, nomes);
        Assert.Contains(nomes, n => n.Contains(' ') && n.Any(c => c > 127));
    }

    [Fact]
    public void Geracao_e_deterministica()
    {
        foreach (var fixture in PdfsSinteticos.Todos)
            Assert.Equal(fixture.Bytes, PdfsSinteticos.Todos.Single(f => f.Nome == fixture.Nome).Bytes);

        var a = PdfsSinteticos.Gerar().Select(f => f.Bytes).ToList();
        var b = PdfsSinteticos.Gerar().Select(f => f.Bytes).ToList();
        for (var i = 0; i < a.Count; i++)
            Assert.Equal(a[i], b[i]);
    }

    [Theory]
    [MemberData(nameof(NomesValidos))]
    public void Estrutura_minima_esta_integra(string nome)
    {
        var bytes = PdfsSinteticos.Obter(nome).Bytes;
        var texto = System.Text.Encoding.Latin1.GetString(bytes);

        Assert.StartsWith("%PDF-1.", texto);
        Assert.EndsWith("%%EOF\n", texto);
        var posicaoStartxref = texto.LastIndexOf("startxref", StringComparison.Ordinal);
        var deslocamento = int.Parse(texto[(posicaoStartxref + "startxref".Length)..].Split('\n', StringSplitOptions.RemoveEmptyEntries)[0]);
        Assert.Equal("xref", texto.Substring(deslocamento, 4));
    }

    [Theory]
    [MemberData(nameof(NomesValidos))]
    public void Pdfpig_abre_e_confere_paginas_texto_e_rotacao(string nome)
    {
        var fixture = PdfsSinteticos.Obter(nome);

        using var documento = PdfDocument.Open(fixture.Bytes, ParaFixture(fixture));

        Assert.Equal(fixture.Paginas.Count, documento.NumberOfPages);
        for (var i = 0; i < fixture.Paginas.Count; i++)
        {
            var pagina = documento.GetPage(i + 1);
            Assert.Equal(fixture.Paginas[i].Rotacao, pagina.Rotation.Value);
            foreach (var palavra in fixture.Paginas[i].PalavrasEsperadas)
                Assert.Contains(palavra, pagina.Text, StringComparison.Ordinal);
            if (fixture.Paginas[i].PalavrasEsperadas.Count == 0)
                Assert.Equal(string.Empty, pagina.Text.Trim());
        }
    }

    [Fact]
    public void Texto_com_acentos_sobrevive_ao_ciclo_de_gravar_e_ler()
    {
        var fixture = PdfsSinteticos.Obter("texto-simples.pdf");

        using var documento = PdfDocument.Open(fixture.Bytes);

        Assert.Contains("coração", documento.GetPage(1).Text);
        Assert.Contains("ÂNGULO", documento.GetPage(1).Text);
    }

    [Fact]
    public void Geometria_das_paginas_segue_o_declarado()
    {
        using var variado = PdfDocument.Open(PdfsSinteticos.Obter("texto-variado.pdf").Bytes);
        var tamanhos = Enumerable.Range(1, variado.NumberOfPages)
            .Select(i => (variado.GetPage(i).Width, variado.GetPage(i).Height)).ToList();

        Assert.Contains((595.0, 842.0), tamanhos);   // A4
        Assert.Contains((612.0, 792.0), tamanhos);   // Letter
        Assert.Contains((842.0, 595.0), tamanhos);   // paisagem

        using var corte = PdfDocument.Open(PdfsSinteticos.Obter("borda-cropbox.pdf").Bytes);
        Assert.NotEqual(corte.GetPage(1).MediaBox.Bounds, corte.GetPage(1).CropBox.Bounds);
    }

    [Fact]
    public void Protegido_abrir_exige_a_senha_do_usuario()
    {
        var fixture = PdfsSinteticos.Obter("protegido-abrir.pdf");

        Assert.Throws<PdfDocumentEncryptedException>(() => PdfDocument.Open(fixture.Bytes));
        Assert.ThrowsAny<Exception>(() => PdfDocument.Open(fixture.Bytes, new ParsingOptions { Passwords = ["errada"], UseLenientParsing = false }));

        using var aberto = PdfDocument.Open(fixture.Bytes, new ParsingOptions { Passwords = [PdfsSinteticos.SenhaDoUsuario] });
        Assert.Contains("segredo", aberto.GetPage(1).Text);
    }

    [Fact]
    public void Protegido_dono_abre_sem_senha_mas_tem_permissoes_restritas()
    {
        var fixture = PdfsSinteticos.Obter("protegido-dono.pdf");

        using var aberto = PdfDocument.Open(fixture.Bytes);

        Assert.True(aberto.IsEncrypted);
        Assert.Contains("restrito", aberto.GetPage(1).Text);
    }

    [Theory]
    [InlineData("truncado.pdf")]
    [InlineData("truncado-fim.pdf")]
    [InlineData("bytes-corrompidos.pdf")]
    [InlineData("nao-e-pdf.pdf")]
    [InlineData("vazio.pdf")]
    public void Pdfpig_estrito_recusa_os_danificados_com_excecao_e_sem_derrubar_o_processo(string nome)
    {
        var fixture = PdfsSinteticos.Obter(nome);

        Assert.ThrowsAny<Exception>(() =>
        {
            using var doc = PdfDocument.Open(fixture.Bytes, new ParsingOptions { UseLenientParsing = false });
            for (var i = 1; i <= doc.NumberOfPages; i++)
                _ = doc.GetPage(i).Text;
        });
    }

    [Fact]
    public void Truncados_sao_prefixos_do_pdf_original_e_corrompido_difere_dele()
    {
        var original = PdfsSinteticos.Obter("quarenta-paginas.pdf").Bytes;
        var truncado = PdfsSinteticos.Obter("truncado.pdf").Bytes;
        var truncadoFim = PdfsSinteticos.Obter("truncado-fim.pdf").Bytes;
        var corrompido = PdfsSinteticos.Obter("bytes-corrompidos.pdf").Bytes;

        Assert.True(truncado.Length < original.Length);
        Assert.True(truncadoFim.Length < original.Length);
        Assert.False(System.Text.Encoding.Latin1.GetString(truncadoFim).Contains("startxref", StringComparison.Ordinal));
        Assert.Equal(original.Length, corrompido.Length);
        Assert.NotEqual(original, corrompido);
        Assert.Empty(PdfsSinteticos.Obter("vazio.pdf").Bytes);
        Assert.StartsWith("Isto", System.Text.Encoding.ASCII.GetString(PdfsSinteticos.Obter("nao-e-pdf.pdf").Bytes));
    }

    [Fact]
    public void Gravar_em_pasta_cria_todos_os_arquivos_inclusive_nome_com_espacos_e_acentos()
    {
        using var raiz = new RaizTemporaria();

        var caminhos = PdfsSinteticos.GravarEm(raiz.Caminho);

        Assert.Equal(PdfsSinteticos.Todos.Count, caminhos.Count);
        Assert.All(caminhos, c => Assert.True(File.Exists(c)));
        Assert.Contains(caminhos, c => Path.GetFileName(c).Contains("ção", StringComparison.Ordinal) && Path.GetFileName(c).Contains(' '));
        Assert.Equal(PdfsSinteticos.Obter("texto-simples.pdf").Bytes, File.ReadAllBytes(Path.Combine(raiz.Caminho, "texto-simples.pdf")));
    }

    private static ParsingOptions ParaFixture(FixturePdf fixture) => new()
    {
        UseLenientParsing = false,
        Passwords = fixture.Senha is null ? [] : [fixture.Senha],
    };
}
