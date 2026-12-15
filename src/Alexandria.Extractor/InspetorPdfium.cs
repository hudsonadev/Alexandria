using System.Runtime.InteropServices;
using System.Text;
using Alexandria.Application.Extracao;
using PDFiumCore;

namespace Alexandria.Extractor;

/// <summary>
/// Inspecao com PDFium (PDFiumCore 157.0.8100 + binario bblanchon fixado): abre o documento, conta paginas, le o dicionario Info
/// e procura sinal de texto. A inspecao NAO extrai texto de pagina: so pergunta quantos caracteres a pagina tem. A extracao (E5-1) esta em InspetorPdfium.Extracao.cs.
/// O arquivo e lido por um FileStream (aberto so para leitura) atraves do callback do PDFium, sem converter o caminho para ANSI
/// (caminhos com acento ou outro alfabeto funcionam) e sem carregar o PDF inteiro na memoria.
/// </summary>
internal sealed partial class InspetorPdfium : IDisposable
{
    public const int LimiteDeMetadadoEmCaracteres = 500;

    /// <summary>Quantas paginas, do inicio, sao olhadas procurando texto. Livro sem texto nas primeiras 50 e tratado como sem texto.</summary>
    public const int PaginasOlhadasParaTexto = 50;

    /// <summary>Caracteres que uma pagina precisa ter para contar como "tem texto" (igual ao limiar de 5 da ARCHITECTURE 4.4).</summary>
    public const int CaracteresMinimosPorPagina = 5;

    private const int TamanhoDaAssinatura = 1024;
    private const int ErroFormato = 3;
    private const int ErroSenha = 4;
    private const int ErroArquivo = 2;
    private const int ErroSeguranca = 5;

    private static readonly byte[] AssinaturaPdf = "%PDF-"u8.ToArray();

    private bool _liberado;

    public InspetorPdfium() => fpdfview.FPDF_InitLibrary();

    public InspecaoPdf Inspecionar(string caminho, CancellationToken ct)
    {
        using var arquivo = AbrirArquivo(caminho);
        if (RecusarSemAbrir(arquivo) is { } recusa)
        {
            return recusa;
        }

        using var leitor = new LeitorDoPdf(arquivo);
        var documento = fpdfview.FPDF_LoadCustomDocument(leitor.Acesso, null);
        if (documento is null)
        {
            return ClassificarFalhaDeAbertura((int)fpdfview.FPDF_GetLastError());
        }

        try
        {
            return InspecionarAberto(documento, ct);
        }
        finally
        {
            fpdfview.FPDF_CloseDocument(documento);
            GC.KeepAlive(leitor);
        }
    }

    // FileShare.Read: outros podem ler enquanto lemos; ninguem escreve. Excecoes de E/S sobem para a sessao.
    private static FileStream AbrirArquivo(string caminho) =>
        new(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, FileOptions.RandomAccess);

    /// <summary>Classes que se decidem sem o PDFium (arquivo vazio, sem assinatura). Nulo = pode abrir.</summary>
    private static InspecaoPdf? RecusarSemAbrir(FileStream arquivo)
    {
        if (arquivo.Length == 0)
        {
            return Sem(ClasseDoPdf.Vazio, "arquivo_vazio");
        }

        return TemAssinatura(arquivo) ? null : Sem(ClasseDoPdf.NaoEPdf, "sem_assinatura_pdf");
    }

    private static InspecaoPdf InspecionarAberto(FpdfDocumentT documento, CancellationToken ct)
    {
        var paginas = fpdfview.FPDF_GetPageCount(documento);
        if (paginas <= 0)
        {
            return Sem(ClasseDoPdf.Danificado, "sem_paginas");
        }

        var metadados = LerMetadados(documento);
        var temTexto = HaTexto(documento, paginas, ct);
        return new InspecaoPdf(ClasseDoPdf.Ok, paginas, metadados.EstaVazio ? null : metadados, temTexto, DetalheTecnico: null);
    }

    public void Dispose()
    {
        if (!_liberado)
        {
            _liberado = true;
            fpdfview.FPDF_DestroyLibrary();
        }
    }

    private static InspecaoPdf Sem(ClasseDoPdf classe, string detalhe) => new(classe, 0, null, false, detalhe);

    private static InspecaoPdf ClassificarFalhaDeAbertura(int erro) => erro switch
    {
        ErroSenha => Sem(ClasseDoPdf.ProtegidoPorSenha, "pdfium_senha"),
        ErroFormato => Sem(ClasseDoPdf.Danificado, "pdfium_formato"),
        ErroArquivo => Sem(ClasseDoPdf.ErroInesperado, "pdfium_arquivo"),
        ErroSeguranca => Sem(ClasseDoPdf.ErroInesperado, "pdfium_seguranca"),
        _ => Sem(ClasseDoPdf.ErroInesperado, $"pdfium_erro_{erro}"),
    };

    /// <summary>A especificacao aceita o cabecalho %PDF- em qualquer ponto dos primeiros 1024 bytes.</summary>
    private static bool TemAssinatura(FileStream arquivo)
    {
        var inicio = new byte[(int)Math.Min(TamanhoDaAssinatura, arquivo.Length)];
        arquivo.Position = 0;
        arquivo.ReadExactly(inicio);
        arquivo.Position = 0;
        return inicio.AsSpan().IndexOf(AssinaturaPdf) >= 0;
    }

    private static bool HaTexto(FpdfDocumentT documento, int paginas, CancellationToken ct)
    {
        for (var i = 0; i < Math.Min(paginas, PaginasOlhadasParaTexto); i++)
        {
            ct.ThrowIfCancellationRequested();
            var pagina = fpdfview.FPDF_LoadPage(documento, i);
            if (pagina is null)
            {
                continue; // pagina ruim nao decide nada aqui; a extracao (E5) trata cada pagina
            }

            try
            {
                var texto = fpdf_text.FPDFTextLoadPage(pagina);
                if (texto is null)
                {
                    continue;
                }

                try
                {
                    if (fpdf_text.FPDFTextCountChars(texto) >= CaracteresMinimosPorPagina)
                    {
                        return true;
                    }
                }
                finally
                {
                    fpdf_text.FPDFTextClosePage(texto);
                }
            }
            finally
            {
                fpdfview.FPDF_ClosePage(pagina);
            }
        }

        return false;
    }

    private static MetadadosPdf LerMetadados(FpdfDocumentT documento) => new(
        Ler(documento, "Title"),
        Ler(documento, "Author"),
        Ler(documento, "Subject"),
        Ler(documento, "Keywords"),
        Ler(documento, "Creator"),
        Ler(documento, "Producer"),
        Ler(documento, "CreationDate"));

    private static string? Ler(FpdfDocumentT documento, string chave)
    {
        const ulong LimiteDeLeituraEmBytes = 1024 * 1024;
        var necessario = fpdf_doc.FPDF_GetMetaText(documento, chave, IntPtr.Zero, 0);
        if (necessario <= 2 || necessario > LimiteDeLeituraEmBytes)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal((int)necessario);
        try
        {
            var escritos = fpdf_doc.FPDF_GetMetaText(documento, chave, buffer, necessario);
            if (escritos <= 2)
            {
                return null;
            }

            var bytes = new byte[(int)escritos - 2]; // sem o terminador UTF-16
            Marshal.Copy(buffer, bytes, 0, bytes.Length);
            return Limpar(Encoding.Unicode.GetString(bytes));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Tira caracteres de controle, apara e limita o tamanho (sem cortar um par substituto ao meio). Vazio vira nulo.</summary>
    internal static string? Limpar(string texto)
    {
        var limpo = new string(texto.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (limpo.Length > LimiteDeMetadadoEmCaracteres)
        {
            var corte = LimiteDeMetadadoEmCaracteres;
            limpo = char.IsHighSurrogate(limpo[corte - 1]) ? limpo[..(corte - 1)] : limpo[..corte];
        }

        return limpo.Length == 0 ? null : limpo;
    }

    /// <summary>Entrega bytes do FileStream ao PDFium. Nunca deixa excecao voltar para o codigo nativo.</summary>
    private sealed unsafe class LeitorDoPdf : IDisposable
    {
        private readonly FileStream _arquivo;
        private readonly PDFiumCore.Delegates.Func_int___IntPtr_ulong_bytePtr_ulong _callback;

        public LeitorDoPdf(FileStream arquivo)
        {
            _arquivo = arquivo;
            _callback = LerBloco; // referencia viva enquanto o documento existir
            Acesso = new FPDF_FILEACCESS { MFileLen = (ulong)arquivo.Length, MGetBlock = _callback, MParam = IntPtr.Zero };
        }

        public FPDF_FILEACCESS Acesso { get; }

        public void Dispose() => Acesso.Dispose();

        private int LerBloco(IntPtr parametro, ulong posicao, byte* destino, ulong tamanho)
        {
            try
            {
                if (posicao > (ulong)_arquivo.Length || tamanho > (ulong)int.MaxValue)
                {
                    return 0;
                }

                _arquivo.Position = (long)posicao;
                var lidos = 0;
                while ((ulong)lidos < tamanho)
                {
                    var n = _arquivo.Read(new Span<byte>(destino + lidos, (int)tamanho - lidos));
                    if (n == 0)
                    {
                        return 0; // pediu alem do fim
                    }

                    lidos += n;
                }

                return 1;
            }
            catch (Exception)
            {
                return 0; // erro de E/S: o PDFium trata como arquivo ilegivel
            }
        }
    }
}
