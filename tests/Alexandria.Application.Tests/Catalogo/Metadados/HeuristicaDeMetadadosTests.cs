using Alexandria.Application.Catalogo.Metadados;
using Alexandria.Application.Extracao;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Catalogo.Metadados;

/// <summary>Heuristica de titulo e autor (ARCHITECTURE 4.2, DEC-006): funcao pura, testada com casos sinteticos hostis.</summary>
public class HeuristicaDeMetadadosTests
{
    /// <summary>Nome de arquivo com "_" e "-" sem espacos e em minusculas: o titulo de fallback e "Meditacoes marco aurelio".</summary>
    private const string Origem = @"C:\origem\meditacoes_marco-aurelio.pdf";

    private const string TituloDoArquivo = "Meditacoes marco aurelio";

    private static MetadadosPdf Pdf(string? titulo = null, string? autor = null) =>
        new(titulo, autor, null, null, null, null, null);

    private static MetadadosResolvidos Resolver(string? titulo, string? autor = null, string origem = Origem) =>
        HeuristicaDeMetadados.Resolver(Pdf(titulo, autor), origem);

    // ------------------------------------------------------------------ titulo plausivel

    [Theory]
    [InlineData("Dom Casmurro", "Dom Casmurro")]
    [InlineData("  Dom   Casmurro \t", "Dom Casmurro")]
    [InlineData("Dom\nCasmurro", "Dom Casmurro")]
    [InlineData("Dom\u00A0Casmurro\u2028", "Dom Casmurro")]
    [InlineData("Meditações", "Meditações")]
    [InlineData("A Hora da Estrela: Ação & Reação (2ª edição)", "A Hora da Estrela: Ação & Reação (2ª edição)")]
    [InlineData("Os Lusíadas", "Os Lusíadas")]
    [InlineData("Word of Mouth", "Word of Mouth")] // comeca com nome de programa, mas e um titulo
    [InlineData("Guerra e/ou Paz", "Guerra e/ou Paz")] // barra no meio nao e caminho
    [InlineData("Qual é a sua .NET?", "Qual é a sua .NET?")]
    [InlineData("戦争と平和", "戦争と平和")]
    [InlineData("1984", "1984")] // titulo-numero curto e titulo
    [InlineData("451", "451")]
    [InlineData("مئة عام من العزلة", "مئة عام من العزلة")]
    [InlineData("Война и мир", "Война и мир")]
    public void Titulo_plausivel_do_pdf_vira_o_titulo_com_espacos_normalizados(string bruto, string esperado)
    {
        var r = Resolver(bruto);

        Assert.Equal(esperado, r.Titulo);
        Assert.Equal(FonteDosMetadados.Pdf, r.Fonte);
    }

    [Fact]
    public void Titulo_do_pdf_e_normalizado_para_NFC()
    {
        var nfd = "Meditac\u0327o\u0303es".Normalize(System.Text.NormalizationForm.FormD);

        var r = Resolver(nfd);

        Assert.Equal("Meditações", r.Titulo);
        Assert.True(r.Titulo.IsNormalized(System.Text.NormalizationForm.FormC));
        Assert.Equal(FonteDosMetadados.Pdf, r.Fonte);
    }

    [Fact]
    public void Caracteres_de_formatacao_invisiveis_e_controles_bidirecionais_sao_removidos_do_titulo_bom()
    {
        var r = Resolver("\uFEFFMedita\u200Bções\u202E");

        Assert.Equal("Meditações", r.Titulo);
        Assert.Equal(FonteDosMetadados.Pdf, r.Fonte);
    }

    [Fact]
    public void Titulo_exatamente_no_limite_de_500_e_aceito()
    {
        var r = Resolver(new string('a', 500));

        Assert.Equal(new string('a', 500), r.Titulo);
        Assert.Equal(FonteDosMetadados.Pdf, r.Fonte);
    }

    // ------------------------------------------------------------------ titulo ruim cai para o nome do arquivo

    public static TheoryData<string?> TitulosRuins => new()
    {
        null, "", "   ", "\t\r\n", "\u00A0\u2003",
        // placeholders de programa
        "Untitled", "untitled", "UNTITLED", "Untitled-1", "Untitled 2", "Document1", "Document 12", "Documento1", "Documento 3",
        "Sem título", "Sem titulo", "SEM TÍTULO", "Novo documento", "New Document", "Title", "Titulo", "Unknown", "null",
        // Microsoft Office e afins
        "Microsoft Word - x.docx", "Microsoft Word - Capítulo 1", "microsoft excel - planilha", "Microsoft PowerPoint - Aula 3",
        "Microsoft Word", "Microsoft Publisher - cartaz.pub",
        // sobra de modelo
        "Modelo PageMaker", "modelo pagemaker", "Template Word", "Modelo", "Template 2",
        // extensoes e nomes de arquivo
        "x.docx", "relatório.DOC", "livro.pdf", "capa.indd", "Untitled.pdf", "dom_casmurro", "livro_final_v2",
        // caminhos e URLs
        @"C:\Users\h\Desktop\livro.pdf", @"\\servidor\pasta\livro", "/home/u/livro", "./livro", "file:///c:/x", "https://site.com/livro",
        @"Meus Documentos\livro",
        // so numeros, ids e pontuacao
        "20190312", "0001234", "12345", "0001", "0", "12.345-6", "1984.", "---", "...", "?????", "!!!", "***", "( )", "_",
        "3f2504e0-4f89-11d3-9a0c-0305e82c3301", "{3F2504E0-4F89-11D3-9A0C-0305E82C3301}", "d41d8cd98f00b204e9800998ecf8427e",
        // nomes de programa
        "PScript5.dll", "Acrobat Distiller 9.0", "Adobe InDesign CS6", "pdfTeX-1.40.21", "PDFCreator Version 1.7.3", "Microsoft Print to PDF",
        // controle, invisiveis, encoding quebrado
        "Dom\u0001Casmurro", "\0Dom", "Dom\u007FCasmurro", "\u202E", "\u202E\u202D\u200B", "\uFFFD\uFFFD", "Dom\uFFFDCasmurro",
    };

    [Theory]
    [MemberData(nameof(TitulosRuins))]
    public void Titulo_ruim_cai_para_o_nome_do_arquivo_limpo(string? bruto)
    {
        var r = Resolver(bruto);

        Assert.Equal(TituloDoArquivo, r.Titulo);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, r.Fonte);
    }

    [Fact]
    public void Titulo_de_10_mil_caracteres_e_rejeitado()
    {
        var r = Resolver(new string('a', 10_000));

        Assert.Equal(TituloDoArquivo, r.Titulo);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, r.Fonte);
    }

    [Fact]
    public void Titulo_de_501_caracteres_e_rejeitado_mesmo_depois_de_colapsar_espacos()
    {
        var r = Resolver(new string('a', 501));
        var colapsavel = Resolver("a" + new string(' ', 600) + "b"); // vira "a b": cabe

        Assert.Equal(FonteDosMetadados.NomeDoArquivo, r.Fonte);
        Assert.Equal("a b", colapsavel.Titulo);
        Assert.Equal(FonteDosMetadados.Pdf, colapsavel.Fonte);
    }

    [Fact]
    public void Metadados_nulos_ou_vazios_usam_o_nome_do_arquivo()
    {
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, HeuristicaDeMetadados.Resolver(null, Origem).Fonte);
        Assert.Equal(TituloDoArquivo, HeuristicaDeMetadados.Resolver(null, Origem).Titulo);
        Assert.Null(HeuristicaDeMetadados.Resolver(null, Origem).Autor);
        Assert.Equal(TituloDoArquivo, HeuristicaDeMetadados.Resolver(new MetadadosPdf(null, null, null, null, null, null, null), Origem).Titulo);
    }

    [Fact]
    public void Extensao_falsificada_com_controle_bidirecional_e_pega_depois_da_limpeza()
    {
        var r = Resolver("livro\u202Egpj.pdf");

        Assert.Equal(FonteDosMetadados.NomeDoArquivo, r.Fonte);
    }

    [Fact]
    public void Outros_campos_do_pdf_nao_influenciam_o_titulo()
    {
        var pdf = new MetadadosPdf("Dom Casmurro", null, "Romance", "k1;k2", "Microsoft Word", "Acrobat Distiller", "D:20200101000000");

        var r = HeuristicaDeMetadados.Resolver(pdf, Origem);

        Assert.Equal("Dom Casmurro", r.Titulo);
        Assert.Equal(FonteDosMetadados.Pdf, r.Fonte);
    }

    // ------------------------------------------------------------------ autor

    [Theory]
    [InlineData("Machado de Assis", "Machado de Assis")]
    [InlineData("  Machado   de\tAssis  ", "Machado de Assis")]
    [InlineData("Clarice Lispector; Rubem Braga", "Clarice Lispector; Rubem Braga")]
    [InlineData("José de Alencar", "José de Alencar")]
    [InlineData("Anonymous", "Anonymous")]
    [InlineData("J. R. R. Tolkien", "J. R. R. Tolkien")]
    public void Autor_plausivel_do_pdf_e_mantido(string bruto, string esperado) =>
        Assert.Equal(esperado, Resolver("Dom Casmurro", bruto).Autor);

    [Fact]
    public void Autor_em_NFD_vira_NFC()
    {
        var nfd = "Jose\u0301 de Alencar";

        Assert.Equal("José de Alencar", Resolver("Dom Casmurro", nfd).Autor);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Unknown")]
    [InlineData("UNKNOWN")]
    [InlineData("Desconhecido")]
    [InlineData("admin")]
    [InlineData("Administrator")]
    [InlineData("Usuário")]
    [InlineData("User")]
    [InlineData("Windows User")]
    [InlineData("Autor")]
    [InlineData("Author")]
    [InlineData("Microsoft")]
    [InlineData("Baixe Livros")]
    [InlineData("baixelivros")]
    [InlineData("www.baixelivros.com.br")]
    [InlineData("baixelivros.com.br")]
    [InlineData("https://site.org/x")]
    [InlineData("fulano@exemplo.com")]
    [InlineData(";")]
    [InlineData("Microsoft Word")]
    [InlineData("Acrobat Distiller 9.0")]
    [InlineData("12345")]
    [InlineData("---")]
    [InlineData("\u202E")]
    [InlineData("Machado\u0001Assis")]
    [InlineData("Machado\uFFFDAssis")]
    [InlineData(@"C:\Users\h")]
    [InlineData("livro.pdf")]
    [InlineData("machado_de_assis")]
    public void Autor_ruim_ou_vazio_fica_em_branco(string? bruto) =>
        Assert.Null(Resolver("Dom Casmurro", bruto).Autor);

    [Fact]
    public void Autor_de_10_mil_caracteres_ou_acima_de_500_e_descartado()
    {
        Assert.Null(Resolver("Dom Casmurro", new string('a', 10_000)).Autor);
        Assert.Null(Resolver("Dom Casmurro", new string('a', 501)).Autor);
        Assert.Equal(new string('a', 500), Resolver("Dom Casmurro", new string('a', 500)).Autor);
    }

    [Fact]
    public void Autor_nao_e_aproveitado_quando_o_titulo_do_pdf_e_lixo_pois_a_ficha_toda_e_suspeita()
    {
        var r = Resolver("Modelo PageMaker", "Machado de Assis");

        Assert.Equal(TituloDoArquivo, r.Titulo);
        Assert.Null(r.Autor);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, r.Fonte);
    }

    [Fact]
    public void Titulo_comecado_por_modelo_mas_com_sentido_proprio_nao_e_sobra_de_modelo()
    {
        Assert.Equal(FonteDosMetadados.Pdf, Resolver("Modelo Atômico de Bohr").Fonte);
        Assert.Equal(FonteDosMetadados.Pdf, Resolver("Template Method em C#").Fonte);
    }

    [Fact]
    public void Titulo_numero_curto_mantem_o_autor_e_a_fonte_pdf()
    {
        var r = Resolver("1984", "George Orwell");

        Assert.Equal(("1984", "George Orwell", FonteDosMetadados.Pdf), (r.Titulo, r.Autor, r.Fonte));
    }

    [Fact]
    public void Titulo_bom_sem_autor_e_fonte_pdf_com_autor_nulo()
    {
        var r = Resolver("Dom Casmurro", null);

        Assert.Equal(FonteDosMetadados.Pdf, r.Fonte);
        Assert.Null(r.Autor);
    }

    // ------------------------------------------------------------------ nome do arquivo

    [Theory]
    [InlineData(@"C:\x\Dom_Casmurro.pdf", "Dom Casmurro")]
    [InlineData(@"C:\x\dom-casmurro.pdf", "Dom casmurro")]
    [InlineData(@"C:\x\dom_casmurro.pdf", "Dom casmurro")]
    [InlineData(@"C:\x\Machado de Assis - Dom Casmurro.pdf", "Machado de Assis - Dom Casmurro")]
    [InlineData(@"C:\x\Machado_-_Dom_Casmurro.pdf", "Machado - Dom Casmurro")]
    [InlineData(@"C:\x\Machado_de_Assis_-_Dom-Casmurro.pdf", "Machado de Assis - Dom Casmurro")]
    [InlineData(@"C:\x\DOM CASMURRO.pdf", "DOM CASMURRO")] // capitalizacao conservadora: nao mexe em MAIUSCULAS
    [InlineData(@"C:\x\Dom Casmurro (2ª ed).pdf", "Dom Casmurro (2ª ed)")]
    [InlineData(@"C:\x\iPhone Guide.pdf", "iPhone Guide")] // mistura de caixa nao e tocada
    [InlineData(@"C:\x\Dom Casmurro.PDF", "Dom Casmurro")]
    [InlineData(@"C:\x\livro.docx.pdf", "Livro")]
    [InlineData(@"C:\x\acao.pdf", "Acao")] // nunca inventa acento
    [InlineData(@"C:\x\Ação.pdf", "Ação")]
    [InlineData(@"C:\x\a.b.c.pdf", "A.b.c")]
    [InlineData(@"C:\x\livro", "Livro")]
    [InlineData(@"C:\x\  Dom   Casmurro  .pdf", "Dom Casmurro")]
    [InlineData("/home/u/dom_casmurro.pdf", "Dom casmurro")]
    [InlineData(@"C:\x\1984.pdf", "1984")]
    [InlineData(@"C:\x\戦争と平和.pdf", "戦争と平和")]
    public void Nome_do_arquivo_vira_titulo_limpo(string origem, string esperado)
    {
        var r = HeuristicaDeMetadados.Resolver(null, origem);

        Assert.Equal(esperado, r.Titulo);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, r.Fonte);
    }

    [Fact]
    public void Nome_do_arquivo_em_NFD_vira_NFC()
    {
        var origem = @"C:\x\" + "Meditac\u0327o\u0303es.pdf".Normalize(System.Text.NormalizationForm.FormD);

        Assert.Equal("Meditações", HeuristicaDeMetadados.Resolver(null, origem).Titulo);
    }

    [Theory]
    [InlineData(@"C:\x\.pdf")]
    [InlineData(@"C:\x\___.pdf")]
    [InlineData(@"C:\x\---.pdf")]
    [InlineData(@"C:\x\ - .pdf")]
    [InlineData(@"C:\x\   .pdf")]
    public void Nome_sem_nada_aproveitavel_vira_sem_titulo(string origem)
    {
        var r = HeuristicaDeMetadados.Resolver(null, origem);

        Assert.Equal("Sem título", r.Titulo);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, r.Fonte);
    }

    [Fact]
    public void Nome_de_arquivo_gigante_e_truncado_em_500_sem_partir_par_substituto_nem_marca_combinante()
    {
        var emoji = "\U0001F4DA"; // par substituto
        var origem = @"C:\x\" + string.Concat(Enumerable.Repeat("Ab" + emoji, 400)) + ".pdf";

        var titulo = HeuristicaDeMetadados.Resolver(null, origem).Titulo;

        Assert.InRange(titulo.Length, 400, 500);
        Assert.False(char.IsHighSurrogate(titulo[^1]));
        Assert.True(titulo.IsNormalized());
    }

    [Fact]
    public void Nome_do_arquivo_com_10_mil_caracteres_cabe_no_limite()
    {
        var titulo = HeuristicaDeMetadados.Resolver(null, @"C:\x\" + new string('a', 10_000) + ".pdf").Titulo;

        Assert.Equal(500, titulo.Length);
    }

    [Fact]
    public void Caminho_vazio_ou_em_branco_e_defeito_de_quem_chama() =>
        Assert.Throws<ArgumentException>(() => HeuristicaDeMetadados.Resolver(null, " "));

    [Fact]
    public void Resultado_sempre_respeita_o_limite_e_nao_tem_controle_nem_espaco_nas_pontas()
    {
        string?[] entradas = ["Dom Casmurro", "  x  ", "\u202Ex", new string('z', 499) + " ", null, "Untitled"];
        foreach (var entrada in entradas)
        {
            var r = Resolver(entrada, entrada);

            Assert.False(string.IsNullOrWhiteSpace(r.Titulo));
            Assert.True(r.Titulo.Length <= 500);
            Assert.Equal(r.Titulo.Trim(), r.Titulo);
            Assert.DoesNotContain(r.Titulo.ToCharArray(), char.IsControl);
        }
    }
}
