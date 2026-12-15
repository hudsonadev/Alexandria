namespace Alexandria.Infrastructure.Tests.Fixtures;

/// <summary>Texto esperado de uma pagina da fixture (verdade conhecida; vazio = sem texto).</summary>
internal sealed record PaginaEsperada(IReadOnlyList<string> PalavrasEsperadas, int Rotacao);

/// <summary>Uma fixture: bytes e a verdade esperada. <c>Valido</c> = o PDF deve abrir; <c>Senha</c> = senha para abrir.</summary>
internal sealed record FixturePdf(string Nome, byte[] Bytes, IReadOnlyList<PaginaEsperada> Paginas, bool Valido = true, string? Senha = null);

/// <summary>
/// Catalogo de PDFs sinteticos (ARCHITECTURE 8.4) gerados em memoria, de forma deterministica.
/// Nenhum arquivo e versionado: os testes gravam numa pasta temporaria quando precisam de caminho.
/// </summary>
internal static class PdfsSinteticos
{
    public const string SenhaDoUsuario = "senha";
    public const string NomeComEspacosEAcentos = "relatório de leitura – edição nº 1 ção.pdf";

    private static readonly Lazy<IReadOnlyList<FixturePdf>> Catalogo = new(() => Gerar().ToList());

    public static IReadOnlyList<FixturePdf> Todos => Catalogo.Value;

    public static FixturePdf Obter(string nome) => Todos.Single(f => f.Nome == nome);

    public static IReadOnlyList<string> GravarEm(string pasta)
    {
        Directory.CreateDirectory(pasta);
        var caminhos = new List<string>();
        foreach (var fixture in Todos)
        {
            var caminho = Path.Combine(pasta, fixture.Nome);
            File.WriteAllBytes(caminho, fixture.Bytes);
            caminhos.Add(caminho);
        }
        return caminhos;
    }

    public static IEnumerable<FixturePdf> Gerar()
    {
        var simples = Documento("texto-simples.pdf", [Pagina("coração", "ÂNGULO", "pêssego e açaí", "lingüiça")]);
        yield return simples;
        yield return Renomear(simples, NomeComEspacosEAcentos);

        var quarenta = Documento("quarenta-paginas.pdf",
            Enumerable.Range(1, 40).Select(i => Pagina($"pagina{i:D2}", $"termo{i:D2}unico")).ToList());
        yield return quarenta;

        yield return Documento("texto-variado.pdf",
        [
            Pagina(595, 842, 0, "a4retrato"),
            Pagina(612, 792, 0, "letterretrato"),
            Pagina(420, 595, 0, "a5retrato"),
            Pagina(842, 595, 0, "paisagem"),
            Pagina(595, 842, 90, "rotacionado90"),
            Pagina(595, 842, 270, "rotacionado270"),
        ]);
        yield return Documento("rotate-180.pdf", [Pagina(595, 842, 180, "rotacionado180")]);
        foreach (var graus in new[] { 90, 180, 270 })
        {
            yield return Documento($"rotate-uniforme-{graus}.pdf",
            [
                Pagina(595, 842, graus, $"a4graus{graus}"),
                Pagina(612, 792, graus, $"letter{graus}graus"),
            ]);
        }

        yield return DocumentoComPaginas("borda-cropbox.pdf",
            [new PaginaPdf(["bordacropbox"], MediaBox: [-50, -50, 545, 792], CropBox: [20, 30, 500, 700], Rotacao: 180)],
            [new PaginaEsperada(["bordacropbox"], 180)]);
        yield return DocumentoComPaginas("texto-inclinado.pdf",
            [new PaginaPdf(["textoinclinado"], AnguloDoTexto: 30)], [new PaginaEsperada(["textoinclinado"], 0)]);
        yield return DocumentoComPaginas("texto-vertical.pdf",
            [new PaginaPdf(["textovertical"], AnguloDoTexto: 90)], [new PaginaEsperada(["textovertical"], 0)]);

        yield return DocumentoComPaginas("sem-texto.pdf",
            [PaginaPdf.Vazia(), PaginaPdf.Vazia()], [new PaginaEsperada([], 0), new PaginaEsperada([], 0)]);
        yield return DocumentoComPaginas("misto.pdf",
            [new PaginaPdf(["primeiramisto"]), PaginaPdf.Vazia(), new PaginaPdf(["terceiramisto"])],
            [new PaginaEsperada(["primeiramisto"], 0), new PaginaEsperada([], 0), new PaginaEsperada(["terceiramisto"], 0)]);

        yield return Protegido("protegido-abrir.pdf", new ProtecaoPdf(SenhaDoUsuario, "dono"), "segredo", SenhaDoUsuario);
        yield return Protegido("protegido-dono.pdf", new ProtecaoPdf("", "dono"), "restrito", senha: null);

        var original = quarenta.Bytes;
        yield return Danificado("truncado.pdf", original[..(original.Length * 6 / 10)]);
        yield return Danificado("truncado-fim.pdf", CortarAntesDaXref(original));
        yield return Danificado("bytes-corrompidos.pdf", Corromper(original));
        yield return Danificado("nao-e-pdf.pdf", System.Text.Encoding.ASCII.GetBytes("Isto nao e um PDF, apenas texto simples."));
        yield return Danificado("vazio.pdf", []);
    }

    private static PaginaPdf Pagina(params string[] linhas) => new(linhas);

    private static PaginaPdf Pagina(double largura, double altura, int rotacao, params string[] linhas) =>
        new(linhas, largura, altura, rotacao);

    private static FixturePdf Documento(string nome, IReadOnlyList<PaginaPdf> paginas) =>
        DocumentoComPaginas(nome, paginas, paginas.Select(p => new PaginaEsperada(p.Linhas, p.Rotacao)).ToList());

    private static FixturePdf DocumentoComPaginas(string nome, IReadOnlyList<PaginaPdf> paginas, IReadOnlyList<PaginaEsperada> esperadas) =>
        new(nome, PdfMinimo.Montar(paginas), esperadas);

    private static FixturePdf Protegido(string nome, ProtecaoPdf protecao, string palavra, string? senha) =>
        new(nome, PdfMinimo.Montar([Pagina(palavra)], protecao), [new PaginaEsperada([palavra], 0)], Valido: true, Senha: senha);

    private static FixturePdf Danificado(string nome, byte[] bytes) => new(nome, bytes, [], Valido: false);

    private static FixturePdf Renomear(FixturePdf origem, string nome) => origem with { Nome = nome };

    private static byte[] CortarAntesDaXref(byte[] pdf)
    {
        var texto = System.Text.Encoding.Latin1.GetString(pdf);
        return pdf[..texto.LastIndexOf("\nxref", StringComparison.Ordinal)];
    }

    /// <summary>Mesmo tamanho, mas com o cabecalho da xref, o deslocamento do startxref e um miolo trocados por lixo.</summary>
    private static byte[] Corromper(byte[] pdf)
    {
        var saida = (byte[])pdf.Clone();
        var texto = System.Text.Encoding.Latin1.GetString(pdf);
        var xref = texto.LastIndexOf("\nxref", StringComparison.Ordinal) + 1;
        var startxref = texto.LastIndexOf("startxref", StringComparison.Ordinal);
        for (var i = 0; i < 24; i++)
            saida[xref + i] = 0xFF;
        for (var i = 0; i < 6; i++)
            saida[startxref + "startxref\n".Length + i] = (byte)'9';
        for (var i = pdf.Length / 3; i < pdf.Length / 3 + 64; i++)
            saida[i] = 0x00;
        return saida;
    }
}
