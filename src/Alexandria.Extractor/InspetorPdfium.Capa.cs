using System.Buffers.Binary;
using Alexandria.Application.Extracao.Protocolo;
using PDFiumCore;

namespace Alexandria.Extractor;

/// <summary>Como terminou <see cref="InspetorPdfium.RenderizarCapa"/>.</summary>
internal enum DesfechoDaCapa
{
    Renderizada,
    PaginaInexistente,
    PdfProtegido,
    PdfInvalido,
    PdfVazio,
    RenderFalhou,
    LarguraExcedida,
}

/// <summary>Medidas do bitmap gravado. <see cref="PixelsNaoBrancos"/> conta os pixels com algum canal diferente de 255 (pagina em branco = 0).</summary>
internal readonly record struct CapaRenderizada(int Largura, int Altura, long PixelsNaoBrancos);

/// <summary>Renderiza uma pagina em BGRA para a capa do livro (1.1.0, DEC-055). Mesma abertura do inspetor: FileStream somente leitura atras do callback do PDFium.</summary>
internal sealed partial class InspetorPdfium
{
    /// <summary>FPDF_ANNOT: desenha as anotacoes (carimbos, campos) como o leitor desenha.</summary>
    private const int RenderComAnotacoes = 0x01;

    /// <summary>Formato de bitmap do PDFium: BGRA, 4 bytes por pixel (FPDFBitmap_BGRA).</summary>
    private const int BitmapBgra = 4;

    internal const int TamanhoDoCabecalhoBmp = 54;

    /// <summary>
    /// Abre o PDF, renderiza <paramref name="pagina"/> (1-based) na <paramref name="altura"/> pedida, com fundo branco opaco e largura pela razao da pagina (rotacao aplicada),
    /// e grava o bitmap em <paramref name="saida"/> como BMP 32 bpp top-down. O arquivo de saida e NOVO (nunca sobrescreve) e some se a gravacao falhar.
    /// Excecoes de E/S (PDF ilegivel, saida que ja existe) sobem para a sessao.
    /// </summary>
    public DesfechoDaCapa RenderizarCapa(string caminho, int pagina, int altura, string saida, CancellationToken ct, out CapaRenderizada capa)
    {
        capa = default;
        using var arquivo = AbrirArquivo(caminho);
        if (arquivo.Length == 0)
        {
            return DesfechoDaCapa.PdfVazio;
        }

        if (!TemAssinatura(arquivo))
        {
            return DesfechoDaCapa.PdfInvalido;
        }

        using var leitor = new LeitorDoPdf(arquivo);
        var documento = fpdfview.FPDF_LoadCustomDocument(leitor.Acesso, null);
        if (documento is null)
        {
            return (int)fpdfview.FPDF_GetLastError() switch
            {
                ErroSenha => DesfechoDaCapa.PdfProtegido,
                ErroFormato => DesfechoDaCapa.PdfInvalido,
                _ => DesfechoDaCapa.RenderFalhou,
            };
        }

        try
        {
            var total = fpdfview.FPDF_GetPageCount(documento);
            if (total <= 0)
            {
                return DesfechoDaCapa.PdfInvalido;
            }

            if (pagina > total)
            {
                return DesfechoDaCapa.PaginaInexistente;
            }

            ct.ThrowIfCancellationRequested();
            return RenderizarPagina(documento, pagina, altura, saida, out capa);
        }
        finally
        {
            fpdfview.FPDF_CloseDocument(documento);
            GC.KeepAlive(leitor);
        }
    }

    private static unsafe DesfechoDaCapa RenderizarPagina(FpdfDocumentT documento, int numero, int altura, string saida, out CapaRenderizada capa)
    {
        capa = default;
        var pagina = fpdfview.FPDF_LoadPage(documento, numero - 1);
        if (pagina is null)
        {
            return DesfechoDaCapa.RenderFalhou;
        }

        try
        {
            float larguraDaPagina = fpdfview.FPDF_GetPageWidthF(pagina), alturaDaPagina = fpdfview.FPDF_GetPageHeightF(pagina);
            if (!(larguraDaPagina > 0) || !(alturaDaPagina > 0) || !float.IsFinite(larguraDaPagina) || !float.IsFinite(alturaDaPagina))
            {
                return DesfechoDaCapa.RenderFalhou;
            }

            var largura = Math.Max(1, (int)Math.Round((double)larguraDaPagina * altura / alturaDaPagina, MidpointRounding.AwayFromZero));
            if (largura > ProtocoloDoExtrator.LarguraMaximaDaCapa)
            {
                return DesfechoDaCapa.LarguraExcedida;
            }

            var bitmap = fpdfview.FPDFBitmapCreateEx(largura, altura, BitmapBgra, IntPtr.Zero, 0);
            if (bitmap is null)
            {
                return DesfechoDaCapa.RenderFalhou;
            }

            try
            {
                fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, largura, altura, 0xFFFFFFFF);
                fpdfview.FPDF_RenderPageBitmap(bitmap, pagina, 0, 0, largura, altura, 0, RenderComAnotacoes);
                var passo = fpdfview.FPDFBitmapGetStride(bitmap);
                var origem = (byte*)fpdfview.FPDFBitmapGetBuffer(bitmap).ToPointer();
                if (origem is null || passo < largura * 4)
                {
                    return DesfechoDaCapa.RenderFalhou;
                }

                var naoBrancos = GravarBmp(saida, origem, largura, altura, passo);
                capa = new CapaRenderizada(largura, altura, naoBrancos);
                return DesfechoDaCapa.Renderizada;
            }
            finally
            {
                fpdfview.FPDFBitmapDestroy(bitmap);
            }
        }
        finally
        {
            fpdfview.FPDF_ClosePage(pagina);
        }
    }

    /// <summary>BMP 32 bpp top-down (altura negativa), BI_RGB: cabecalho de 54 bytes e as linhas sem preenchimento. Devolve quantos pixels nao sao brancos.</summary>
    private static unsafe long GravarBmp(string saida, byte* origem, int largura, int altura, int passo)
    {
        var bytesDaLinha = largura * 4;
        var bytesDaImagem = (long)bytesDaLinha * altura;
        var cabecalho = new byte[TamanhoDoCabecalhoBmp];
        cabecalho[0] = (byte)'B';
        cabecalho[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(cabecalho.AsSpan(2), (int)(TamanhoDoCabecalhoBmp + bytesDaImagem));
        BinaryPrimitives.WriteInt32LittleEndian(cabecalho.AsSpan(10), TamanhoDoCabecalhoBmp);
        BinaryPrimitives.WriteInt32LittleEndian(cabecalho.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(cabecalho.AsSpan(18), largura);
        BinaryPrimitives.WriteInt32LittleEndian(cabecalho.AsSpan(22), -altura);
        BinaryPrimitives.WriteInt16LittleEndian(cabecalho.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(cabecalho.AsSpan(28), 32);
        BinaryPrimitives.WriteInt32LittleEndian(cabecalho.AsSpan(34), (int)bytesDaImagem);
        BinaryPrimitives.WriteInt32LittleEndian(cabecalho.AsSpan(38), 2835);
        BinaryPrimitives.WriteInt32LittleEndian(cabecalho.AsSpan(42), 2835);

        long naoBrancos = 0;
        var concluido = false;

        // CreateNew fora do try: se a saida ja existe, a excecao sobe e o arquivo alheio NAO e apagado (so apaga o que este metodo criou).
        var fluxo = new FileStream(saida, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024);
        try
        {
            using (fluxo)
            {
                fluxo.Write(cabecalho);
                for (var y = 0; y < altura; y++)
                {
                    var linha = new ReadOnlySpan<byte>(origem + (long)y * passo, bytesDaLinha);
                    fluxo.Write(linha);
                    for (var x = 0; x < bytesDaLinha; x += 4)
                    {
                        if (linha[x] != 255 || linha[x + 1] != 255 || linha[x + 2] != 255)
                        {
                            naoBrancos++;
                        }
                    }
                }

                fluxo.Flush();
            }

            concluido = true;
            return naoBrancos;
        }
        finally
        {
            if (!concluido)
            {
                TentarApagar(saida);
            }
        }
    }

    private static void TentarApagar(string caminho)
    {
        try
        {
            File.Delete(caminho);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nada a fazer: o app apaga a sua pasta temporaria depois.
        }
    }
}
