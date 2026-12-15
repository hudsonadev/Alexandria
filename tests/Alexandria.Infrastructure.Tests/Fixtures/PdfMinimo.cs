using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Alexandria.Infrastructure.Tests.Fixtures;

/// <summary>
/// Uma pagina sintetica. Sem linhas e sem imagem = pagina vazia (sem fluxo de conteudo). <c>ComImagem</c> desenha uma imagem 1x1 em cinza esticada sobre a pagina
/// inteira (objeto de imagem de verdade, como um scanner faz, so que minima): pagina "digitalizada" sem camada de texto.
/// </summary>
internal sealed record PaginaPdf(
    IReadOnlyList<string> Linhas,
    double Largura = 595,
    double Altura = 842,
    int Rotacao = 0,
    double[]? CropBox = null,
    double[]? MediaBox = null,
    double AnguloDoTexto = 0,
    bool ComImagem = false)
{
    public static PaginaPdf Vazia(double largura = 595, double altura = 842) => new([], largura, altura);
}

/// <summary>Protecao RC4 de 40 bits (V1/R2) do manipulador Standard: so senha de usuario e de dono.</summary>
internal sealed record ProtecaoPdf(string SenhaDoUsuario, string SenhaDoDono);

/// <summary>
/// Escritor de PDF 1.4 minimo, a mao (sem dependencia): Helvetica/WinAnsi, tabela xref valida,
/// /Rotate, /CropBox e criptografia RC4 40 bits. Ferramenta de teste; nao vai ao produto.
/// </summary>
internal static class PdfMinimo
{
    private static readonly byte[] PreenchimentoDeSenha =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    private static readonly byte[] IdentificadorFixo = Encoding.ASCII.GetBytes("ALEXANDRIA-TESTE");
    private const int Permissoes = -3904; // sem imprimir nem editar; bits obrigatorios do R2 ligados

    /// <param name="info">Entradas do dicionario Info (ex.: Title, Author), gravadas como texto UTF-16BE. Nao combinar com <paramref name="protecao"/> (as strings nao sao cifradas).</param>
    public static byte[] Montar(IReadOnlyList<PaginaPdf> paginas, ProtecaoPdf? protecao = null, IReadOnlyDictionary<string, string>? info = null)
    {
        var chaveDeArquivo = protecao is null ? null : CalcularChaveDeArquivo(protecao, out _, out _);
        var objetos = new List<byte[]>(); // indice 0 = objeto 1

        // 1 catalogo, 2 paginas, 3 fonte; depois, para cada pagina: objeto da pagina e (se houver texto) conteudo.
        var primeiroObjetoDePagina = 4;
        var numerosDasPaginas = new List<int>();
        var proximo = primeiroObjetoDePagina;
        var paginasEmObjetos = new List<(PaginaPdf Pagina, int NumeroPagina, int? NumeroConteudo, int? NumeroImagem)>();
        foreach (var pagina in paginas)
        {
            var numeroPagina = proximo++;
            int? numeroConteudo = pagina.Linhas.Count > 0 || pagina.ComImagem ? proximo++ : null;
            int? numeroImagem = pagina.ComImagem ? proximo++ : null;
            numerosDasPaginas.Add(numeroPagina);
            paginasEmObjetos.Add((pagina, numeroPagina, numeroConteudo, numeroImagem));
        }

        objetos.Add(Ascii("<< /Type /Catalog /Pages 2 0 R >>"));
        objetos.Add(Ascii($"<< /Type /Pages /Count {paginas.Count} /Kids [{string.Join(' ', numerosDasPaginas.Select(n => $"{n} 0 R"))}] >>"));
        objetos.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
        foreach (var (pagina, _, numeroConteudo, numeroImagem) in paginasEmObjetos)
        {
            objetos.Add(Ascii(DicionarioDePagina(pagina, numeroConteudo, numeroImagem)));
            if (numeroConteudo is { } numero)
            {
                var fluxo = Latin1(ConteudoDaPagina(pagina));
                if (chaveDeArquivo is not null)
                    fluxo = Rc4.Aplicar(ChaveDoObjeto(chaveDeArquivo, numero), fluxo);
                objetos.Add(Concatenar(Ascii($"<< /Length {fluxo.Length} >>\nstream\n"), fluxo, Ascii("\nendstream")));
            }

            if (numeroImagem is not null)
            {
                // Imagem 1x1, 8 bits, cinza: um unico byte (branco). Nao combinar com protecao (o fluxo nao e cifrado).
                objetos.Add(Concatenar(Ascii("<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Length 1 >>\nstream\n"), [0xFF], Ascii("\nendstream")));
            }
        }

        string trailerExtra = "";
        if (protecao is not null)
        {
            var numeroEncrypt = objetos.Count + 1;
            CalcularChaveDeArquivo(protecao, out var o, out var u);
            objetos.Add(Ascii($"<< /Filter /Standard /V 1 /R 2 /O <{Convert.ToHexString(o)}> /U <{Convert.ToHexString(u)}> /P {Permissoes} >>"));
            trailerExtra = $" /Encrypt {numeroEncrypt} 0 R";
        }

        if (info is { Count: > 0 })
        {
            var entradas = string.Join(' ', info.Select(e => $"/{e.Key} <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(e.Value))}>"));
            objetos.Add(Ascii($"<< {entradas} >>"));
            trailerExtra += $" /Info {objetos.Count} 0 R";
        }

        return Serializar(objetos, trailerExtra);
    }

    /// <summary>Recalcula U a partir da senha informada (algoritmo 4/6 do PDF 1.7); usado pelo teste de consistencia.</summary>
    public static byte[] CalcularChaveDeArquivo(ProtecaoPdf protecao, out byte[] o, out byte[] u)
    {
        var chaveDoDono = MD5.HashData(Preencher(protecao.SenhaDoDono))[..5];
        o = Rc4.Aplicar(chaveDoDono, Preencher(protecao.SenhaDoUsuario));

        var entrada = Concatenar(Preencher(protecao.SenhaDoUsuario), o, BitConverter.GetBytes(Permissoes), IdentificadorFixo);
        var chave = MD5.HashData(entrada)[..5];
        u = Rc4.Aplicar(chave, PreenchimentoDeSenha);
        return chave;
    }

    private static byte[] ChaveDoObjeto(byte[] chaveDeArquivo, int numero) =>
        MD5.HashData(Concatenar(chaveDeArquivo, [(byte)numero, (byte)(numero >> 8), (byte)(numero >> 16), 0, 0]))[..(chaveDeArquivo.Length + 5)];

    private static byte[] Preencher(string senha)
    {
        var bytes = Latin1(senha);
        return Concatenar(bytes.Take(32).ToArray(), PreenchimentoDeSenha)[..32];
    }

    private static string DicionarioDePagina(PaginaPdf p, int? numeroConteudo, int? numeroImagem)
    {
        var caixa = p.MediaBox ?? [0, 0, p.Largura, p.Altura];
        var sb = new StringBuilder("<< /Type /Page /Parent 2 0 R");
        sb.Append(CultureInfo.InvariantCulture, $" /MediaBox [{Numeros(caixa)}]");
        if (p.CropBox is not null)
            sb.Append(CultureInfo.InvariantCulture, $" /CropBox [{Numeros(p.CropBox)}]");
        if (p.Rotacao != 0)
            sb.Append(CultureInfo.InvariantCulture, $" /Rotate {p.Rotacao}");
        sb.Append(" /Resources << /Font << /F1 3 0 R >>");
        if (numeroImagem is { } imagem)
            sb.Append(CultureInfo.InvariantCulture, $" /XObject << /Im1 {imagem} 0 R >>");
        sb.Append(" >>");
        if (numeroConteudo is { } n)
            sb.Append(CultureInfo.InvariantCulture, $" /Contents {n} 0 R");
        return sb.Append(" >>").ToString();
    }

    private static string ConteudoDaPagina(PaginaPdf p)
    {
        var caixa = p.CropBox ?? p.MediaBox ?? [0, 0, p.Largura, p.Altura];
        var x = caixa[0] + 72;
        var y = caixa[3] - 100;
        var radianos = p.AnguloDoTexto * Math.PI / 180;
        var cos = Math.Cos(radianos);
        var sen = Math.Sin(radianos);
        var sb = new StringBuilder();
        if (p.ComImagem)
            sb.Append(CultureInfo.InvariantCulture, $"q\n{p.Largura:0.##} 0 0 {p.Altura:0.##} 0 0 cm\n/Im1 Do\nQ\n");
        if (p.Linhas.Count == 0)
            return sb.ToString().TrimEnd();
        sb.Append("BT\n/F1 14 Tf\n16 TL\n");
        sb.Append(CultureInfo.InvariantCulture, $"{cos:0.####} {sen:0.####} {-sen:0.####} {cos:0.####} {x:0.##} {y:0.##} Tm\n");
        foreach (var linha in p.Linhas)
            sb.Append('(').Append(Escapar(linha)).Append(") Tj T*\n");
        return sb.Append("ET").ToString();
    }

    private static string Escapar(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);

    private static string Numeros(double[] valores) =>
        string.Join(' ', valores.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture)));

    private static byte[] Serializar(List<byte[]> objetos, string trailerExtra)
    {
        using var saida = new MemoryStream();
        Escrever(saida, Concatenar(Ascii("%PDF-1.4\n%"), [0xE2, 0xE3, 0xCF, 0xD3], Ascii("\n")));
        var deslocamentos = new List<long>();
        for (var i = 0; i < objetos.Count; i++)
        {
            deslocamentos.Add(saida.Position);
            Escrever(saida, Ascii($"{i + 1} 0 obj\n"));
            Escrever(saida, objetos[i]);
            Escrever(saida, Ascii("\nendobj\n"));
        }

        var inicioDaXref = saida.Position;
        var xref = new StringBuilder($"xref\n0 {objetos.Count + 1}\n0000000000 65535 f \n");
        foreach (var d in deslocamentos)
            xref.Append(CultureInfo.InvariantCulture, $"{d:D10} 00000 n \n");
        var id = Convert.ToHexString(IdentificadorFixo);
        xref.Append(CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {objetos.Count + 1} /Root 1 0 R /ID [<{id}> <{id}>]{trailerExtra} >>\nstartxref\n{inicioDaXref}\n%%EOF\n");
        Escrever(saida, Ascii(xref.ToString()));
        return saida.ToArray();
    }

    private static void Escrever(Stream destino, byte[] bytes) => destino.Write(bytes);

    private static byte[] Ascii(string texto) => Encoding.ASCII.GetBytes(texto);

    private static byte[] Latin1(string texto) => Encoding.Latin1.GetBytes(texto);

    private static byte[] Concatenar(params byte[][] partes) => [.. partes.SelectMany(p => p)];
}

/// <summary>RC4 simetrico (a mesma operacao cifra e decifra). Apenas para montar a fixture protegida.</summary>
internal static class Rc4
{
    public static byte[] Aplicar(byte[] chave, byte[] dados)
    {
        var s = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + s[i] + chave[i % chave.Length]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
        }
        var saida = new byte[dados.Length];
        for (int k = 0, a = 0, b = 0; k < dados.Length; k++)
        {
            a = (a + 1) & 255;
            b = (b + s[a]) & 255;
            (s[a], s[b]) = (s[b], s[a]);
            saida[k] = (byte)(dados[k] ^ s[(s[a] + s[b]) & 255]);
        }
        return saida;
    }
}
