using Alexandria.Application.Extracao;
using Alexandria.Infrastructure.Extracao;
using Alexandria.Infrastructure.Tests.Fixtures;

namespace Alexandria.Infrastructure.Tests.Extracao;

/// <summary>
/// Aceite do E2-2: o extrator REAL (PDFium num processo separado), pelo cliente real, classifica cada fixture sintetica do E1-6.
/// A verdade esperada vem do que o gerador construiu (paginas, texto, protecao, dano), nao do que o extrator devolve.
/// </summary>
public sealed class ExtratorComFixturesTests : IDisposable
{
    private readonly RaizTemporaria _raiz = new();
    private readonly string _pasta;
    private readonly ExtratorEmProcessoSeparado _extrator = ExecutaveisDeTeste.ClienteReal();

    public ExtratorComFixturesTests()
    {
        _pasta = Path.Combine(_raiz.Caminho, "fixtures");
        PdfsSinteticos.GravarEm(_pasta);
    }

    public void Dispose() => _raiz.Dispose();

    [Theory]
    [InlineData("texto-simples.pdf", 1, true)]
    [InlineData(PdfsSinteticos.NomeComEspacosEAcentos, 1, true)]
    [InlineData("quarenta-paginas.pdf", 40, true)]
    [InlineData("texto-variado.pdf", 6, true)]
    [InlineData("rotate-180.pdf", 1, true)]
    [InlineData("rotate-uniforme-90.pdf", 2, true)]
    [InlineData("rotate-uniforme-180.pdf", 2, true)]
    [InlineData("rotate-uniforme-270.pdf", 2, true)]
    [InlineData("borda-cropbox.pdf", 1, true)]
    [InlineData("texto-inclinado.pdf", 1, true)]
    [InlineData("texto-vertical.pdf", 1, true)]
    [InlineData("misto.pdf", 3, true)]
    [InlineData("sem-texto.pdf", 2, false)]
    [InlineData("protegido-dono.pdf", 1, true)] // DEC-021: protegido so pelo dono e importado, como um PDF qualquer
    public async Task Pdf_valido_e_classificado_como_ok_com_paginas_e_indicio_de_texto(string nome, int paginas, bool temTexto)
    {
        var inspecao = await Inspecionar(nome);

        Assert.Equal(ClasseDoPdf.Ok, inspecao.Classe);
        Assert.Equal(paginas, inspecao.TotalPaginas);
        Assert.Equal(temTexto, inspecao.TemTexto);
    }

    [Fact]
    public async Task Pdf_que_exige_senha_para_abrir_e_recusado_como_protegido()
    {
        var inspecao = await Inspecionar("protegido-abrir.pdf");

        Assert.Equal(ClasseDoPdf.ProtegidoPorSenha, inspecao.Classe);
        Assert.Equal(0, inspecao.TotalPaginas);
    }

    [Fact]
    public async Task Arquivo_que_nao_e_pdf_e_classificado_como_nao_e_pdf()
    {
        var inspecao = await Inspecionar("nao-e-pdf.pdf");

        Assert.Equal(ClasseDoPdf.NaoEPdf, inspecao.Classe);
        Assert.Equal(0, inspecao.TotalPaginas);
    }

    [Fact]
    public async Task Arquivo_de_zero_byte_e_classificado_como_vazio()
    {
        var inspecao = await Inspecionar("vazio.pdf");

        Assert.Equal(ClasseDoPdf.Vazio, inspecao.Classe);
        Assert.Equal(0, inspecao.TotalPaginas);
    }

    [Theory]
    [InlineData("truncado.pdf")]
    [InlineData("truncado-fim.pdf")]
    public async Task Pdf_truncado_nao_vira_livro(string nome)
    {
        var inspecao = await Inspecionar(nome);

        Assert.Equal(ClasseDoPdf.Danificado, inspecao.Classe);
    }

    [Fact]
    public async Task Pdf_com_xref_e_startxref_corrompidos_e_recuperado_pelo_pdfium_e_segue_como_ok()
    {
        // O gerador troca a xref e o startxref por lixo, mas o miolo esta intacto: o PDFium reconstroi a tabela e acha as 40
        // paginas. ARCHITECTURE 4.5: "se o PDFium conseguir abrir e achar paginas" o livro entra (a perda, se houver, aparece na extracao).
        var inspecao = await Inspecionar("bytes-corrompidos.pdf");

        Assert.Equal(ClasseDoPdf.Ok, inspecao.Classe);
        Assert.Equal(40, inspecao.TotalPaginas);
        Assert.True(inspecao.TemTexto);
    }

    [Fact]
    public async Task Detalhe_tecnico_nunca_leva_caminho_nem_nome_de_arquivo()
    {
        foreach (var nome in new[] { "truncado.pdf", "nao-e-pdf.pdf", "vazio.pdf", "protegido-abrir.pdf" })
        {
            var inspecao = await Inspecionar(nome);
            var detalhe = inspecao.DetalheTecnico ?? "";
            Assert.DoesNotContain(_raiz.Caminho, detalhe, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(".pdf", detalhe, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Inspecionar_nao_altera_o_arquivo()
    {
        var caminho = Path.Combine(_pasta, "quarenta-paginas.pdf");
        var antes = File.ReadAllBytes(caminho);
        var escritaAntes = File.GetLastWriteTimeUtc(caminho);

        await Inspecionar("quarenta-paginas.pdf");

        Assert.Equal(antes, File.ReadAllBytes(caminho));
        Assert.Equal(escritaAntes, File.GetLastWriteTimeUtc(caminho));
    }

    [Fact]
    public async Task Metadados_do_dicionario_Info_sao_lidos_em_unicode()
    {
        var caminho = Path.Combine(_pasta, "com-info.pdf");
        File.WriteAllBytes(caminho, PdfMinimo.Montar([new PaginaPdf(["conteudo"])], info: new Dictionary<string, string>
        {
            ["Title"] = "Crime e Castigo — edição ☃",
            ["Author"] = "Fíodor Dostoiévski",
            ["Subject"] = "Romance",
            ["Keywords"] = "russo; classico",
            ["Creator"] = "Gerador de teste",
            ["Producer"] = "PdfMinimo",
            ["CreationDate"] = "D:20260102030405Z",
        }));

        var inspecao = (await _extrator.InspecionarAsync(caminho, CancellationToken.None)).Valor;

        Assert.Equal(ClasseDoPdf.Ok, inspecao.Classe);
        Assert.NotNull(inspecao.Metadados);
        Assert.Equal("Crime e Castigo — edição ☃", inspecao.Metadados.Titulo);
        Assert.Equal("Fíodor Dostoiévski", inspecao.Metadados.Autor);
        Assert.Equal("Romance", inspecao.Metadados.Assunto);
        Assert.Equal("russo; classico", inspecao.Metadados.Palavras);
        Assert.Equal("Gerador de teste", inspecao.Metadados.Criador);
        Assert.Equal("PdfMinimo", inspecao.Metadados.Produtor);
        Assert.Equal("D:20260102030405Z", inspecao.Metadados.DataCriacao);
    }

    [Fact]
    public async Task Metadados_ausentes_ou_vazios_voltam_nulos()
    {
        var semInfo = await Inspecionar("texto-simples.pdf");
        Assert.Null(semInfo.Metadados);

        var caminho = Path.Combine(_pasta, "info-vazio.pdf");
        File.WriteAllBytes(caminho, PdfMinimo.Montar([new PaginaPdf(["x"])], info: new Dictionary<string, string> { ["Title"] = "", ["Author"] = "   " }));
        var comInfoVazio = (await _extrator.InspecionarAsync(caminho, CancellationToken.None)).Valor;
        Assert.Null(comInfoVazio.Metadados?.Titulo);
        Assert.Null(comInfoVazio.Metadados?.Autor);
    }

    [Fact]
    public async Task Metadados_tem_controle_removido_e_tamanho_limitado()
    {
        var caminho = Path.Combine(_pasta, "info-hostil.pdf");
        File.WriteAllBytes(caminho, PdfMinimo.Montar([new PaginaPdf(["x"])], info: new Dictionary<string, string>
        {
            ["Title"] = "A\u0001B\u0007C\nD",
            ["Author"] = new string('a', 5000),
        }));

        var meta = (await _extrator.InspecionarAsync(caminho, CancellationToken.None)).Valor.Metadados;

        Assert.NotNull(meta);
        Assert.Equal("ABCD", meta.Titulo);
        Assert.Equal(500, meta.Autor!.Length);
    }

    [Fact]
    public async Task Cada_chamada_e_um_processo_novo_e_o_cliente_e_reutilizavel()
    {
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(ClasseDoPdf.Ok, (await Inspecionar("texto-simples.pdf")).Classe);
        }
    }

    private async Task<InspecaoPdf> Inspecionar(string nome)
    {
        var resultado = await _extrator.InspecionarAsync(Path.Combine(_pasta, nome), CancellationToken.None);
        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : $"{resultado.Erro.Codigo}: {resultado.Erro.Mensagem}");
        return resultado.Valor;
    }
}
