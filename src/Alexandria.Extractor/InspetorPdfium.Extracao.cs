using System.Diagnostics;
using Alexandria.Application.Extracao;
using Alexandria.Application.Extracao.Protocolo;
using PDFiumCore;

namespace Alexandria.Extractor;

/// <summary>Como terminou <see cref="InspetorPdfium.Extrair"/>.</summary>
internal enum DesfechoDaExtracao
{
    Concluida,
    LimiteDePaginasExcedido,
    ParametroInvalido,
}

/// <summary>
/// Extracao de texto por pagina (E5-1, ARCHITECTURE 4.3). Texto BRUTO do PDFium (<c>FPDFText_GetText</c>); nunca <c>page.Text</c> do PdfPig (PoC-2 A8).
/// Nada de normalizar aqui: quem normaliza e classifica e o app.
/// </summary>
internal sealed partial class InspetorPdfium
{
    /// <summary>Tipo de objeto de pagina "imagem" do PDFium (FPDF_PAGEOBJ_IMAGE).</summary>
    private const int ObjetoDeImagem = 3;

    /// <summary>Quantos objetos de pagina sao varridos procurando imagem. Pagina com mais objetos que isto e tratada pelos primeiros (so um indicio).</summary>
    internal const int LimiteDeObjetosVarridos = 2_000;

    /// <summary>
    /// Abre o PDF e entrega, em ordem, a inspecao e depois as paginas pedidas, pelo <paramref name="emitir"/>. Documento que nao abre: so a inspecao.
    /// Pagina que falha vira mensagem <c>falhou</c> e a extracao segue. Cancelamento lanca <see cref="OperationCanceledException"/> entre paginas.
    /// </summary>
    public DesfechoDaExtracao Extrair(string caminho, OpcoesDeExtracao opcoes, Action<MensagemDoExtrator> emitir, out int paginasEntregues, CancellationToken ct)
    {
        paginasEntregues = 0;
        using var arquivo = AbrirArquivo(caminho);
        if (RecusarSemAbrir(arquivo) is { } recusa)
        {
            emitir(MensagemDoExtrator.DeInspecao(recusa, MotoresDeExtracao.Pdfium));
            return DesfechoDaExtracao.Concluida;
        }

        using var leitor = new LeitorDoPdf(arquivo);
        var documento = fpdfview.FPDF_LoadCustomDocument(leitor.Acesso, null);
        if (documento is null)
        {
            emitir(MensagemDoExtrator.DeInspecao(ClassificarFalhaDeAbertura((int)fpdfview.FPDF_GetLastError()), MotoresDeExtracao.Pdfium));
            return DesfechoDaExtracao.Concluida;
        }

        try
        {
            var inspecao = InspecionarAberto(documento, ct);
            if (inspecao.Classe != ClasseDoPdf.Ok)
            {
                emitir(MensagemDoExtrator.DeInspecao(inspecao, MotoresDeExtracao.Pdfium));
                return DesfechoDaExtracao.Concluida;
            }

            if (inspecao.TotalPaginas > ProtocoloDoExtrator.LimiteDePaginas)
            {
                return DesfechoDaExtracao.LimiteDePaginasExcedido;
            }

            if (opcoes.PrimeiraPagina > inspecao.TotalPaginas || (opcoes.PaginasAIgnorar?.Any(p => p < 1 || p > inspecao.TotalPaginas) ?? false))
            {
                return DesfechoDaExtracao.ParametroInvalido;
            }

            emitir(MensagemDoExtrator.DeInspecao(inspecao, MotoresDeExtracao.Pdfium));
            for (var numero = opcoes.PrimeiraPagina; numero <= inspecao.TotalPaginas; numero++)
            {
                ct.ThrowIfCancellationRequested();
                if (opcoes.PaginasAIgnorar?.Contains(numero) ?? false)
                {
                    continue;
                }

                emitir(MensagemDoExtrator.DePagina(LerPagina(documento, numero)));
                paginasEntregues++;
            }

            return DesfechoDaExtracao.Concluida;
        }
        finally
        {
            fpdfview.FPDF_CloseDocument(documento);
            GC.KeepAlive(leitor);
        }
    }

    private static PaginaExtraida LerPagina(FpdfDocumentT documento, int numero)
    {
        var cronometro = Stopwatch.StartNew();
        FpdfPageT? pagina = null;
        try
        {
            pagina = fpdfview.FPDF_LoadPage(documento, numero - 1);
            if (pagina is null)
            {
                return Falhou(numero, "pdfium_pagina", cronometro);
            }

            var imagens = ContarImagens(pagina);
            var textoDaPagina = fpdf_text.FPDFTextLoadPage(pagina);
            if (textoDaPagina is null)
            {
                return Falhou(numero, "pdfium_texto", cronometro);
            }

            try
            {
                var contados = Math.Max(0, fpdf_text.FPDFTextCountChars(textoDaPagina));
                var texto = LerTexto(textoDaPagina, contados, out var truncada);
                return new PaginaExtraida(
                    numero,
                    SituacaoDaLeituraDaPagina.Ok,
                    texto,
                    new IndicadoresDaPagina(contados, imagens, truncada, (int)cronometro.ElapsedMilliseconds));
            }
            finally
            {
                fpdf_text.FPDFTextClosePage(textoDaPagina);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException)
        {
            // O conteudo do PDF nunca derruba a sessao: a pagina e marcada como falha, sem mensagem de excecao (pode trazer caminho).
            return Falhou(numero, "excecao", cronometro);
        }
        finally
        {
            if (pagina is not null)
            {
                fpdfview.FPDF_ClosePage(pagina);
            }
        }
    }

    private static PaginaExtraida Falhou(int numero, string detalhe, Stopwatch cronometro) => new(
        numero,
        SituacaoDaLeituraDaPagina.Falhou,
        string.Empty,
        new IndicadoresDaPagina(0, 0, false, (int)cronometro.ElapsedMilliseconds),
        detalhe);

    private static string LerTexto(FpdfTextpageT textoDaPagina, int contados, out bool truncada)
    {
        truncada = contados > ProtocoloDoExtrator.LimiteDeCaracteresPorPagina;
        var pedir = Math.Min(contados, ProtocoloDoExtrator.LimiteDeCaracteresPorPagina);
        if (pedir == 0)
        {
            return string.Empty;
        }

        var buffer = new ushort[pedir + 1]; // +1: o PDFium escreve o terminador nulo
        var escritos = fpdf_text.FPDFTextGetText(textoDaPagina, 0, pedir, ref buffer[0]);
        var comprimento = Math.Clamp(escritos - 1, 0, pedir);
        var caracteres = new char[comprimento];
        for (var i = 0; i < comprimento; i++)
        {
            caracteres[i] = (char)buffer[i];
        }

        return GarantirUtf16Valido(caracteres, ref truncada);
    }

    /// <summary>
    /// Substitui substituto solto por U+FFFD (o serializador JSON recusaria UTF-16 invalido; e o U+FFFD fica visivel ao classificador como sinal de qualidade)
    /// e, se o corte por limite partiu um par ao meio, descarta a metade que sobrou.
    /// </summary>
    internal static string GarantirUtf16Valido(char[] caracteres, ref bool truncada)
    {
        var comprimento = caracteres.Length;
        if (truncada && comprimento > 0 && char.IsHighSurrogate(caracteres[comprimento - 1]))
        {
            comprimento--;
        }

        for (var i = 0; i < comprimento; i++)
        {
            var c = caracteres[i];
            if (char.IsHighSurrogate(c) && i + 1 < comprimento && char.IsLowSurrogate(caracteres[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(c))
            {
                caracteres[i] = '\uFFFD';
            }
        }

        return new string(caracteres, 0, comprimento);
    }

    private static int ContarImagens(FpdfPageT pagina)
    {
        var objetos = Math.Min(fpdf_edit.FPDFPageCountObjects(pagina), LimiteDeObjetosVarridos);
        var imagens = 0;
        for (var i = 0; i < objetos; i++)
        {
            var objeto = fpdf_edit.FPDFPageGetObject(pagina, i);
            if (objeto is not null && fpdf_edit.FPDFPageObjGetType(objeto) == ObjetoDeImagem)
            {
                imagens++;
            }
        }

        return imagens;
    }
}
