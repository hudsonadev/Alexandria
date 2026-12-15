using Alexandria.Application.Catalogo;

namespace Alexandria.Infrastructure.Armazenamento;

/// <summary>Lista os PDFs diretamente numa pasta (E2-4): sem recursao, so a extensao .pdf, em ordem alfabetica.</summary>
public sealed class ListadorDePastas : IListadorDePastas
{
    private const string ExtensaoPdf = ".pdf";

    public TipoDeOrigem Classificar(string caminho) =>
        Directory.Exists(caminho) ? TipoDeOrigem.Pasta : File.Exists(caminho) ? TipoDeOrigem.Arquivo : TipoDeOrigem.Inexistente;

    public IReadOnlyList<string> ListarPdfs(string pasta) =>
        Directory.EnumerateFiles(pasta, "*" + ExtensaoPdf, SearchOption.TopDirectoryOnly)
            // O filtro do Windows casa tambem "x.pdfx" (extensao de 3 letras): conferir o fim do nome.
            .Where(arquivo => arquivo.EndsWith(ExtensaoPdf, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
