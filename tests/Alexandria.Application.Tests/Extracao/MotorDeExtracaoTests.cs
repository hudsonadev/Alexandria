using System.Xml.Linq;
using Alexandria.Application.Extracao;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>
/// O identificador do motor entra na versao do indice (ARCHITECTURE 4.7). Se alguem subir o PDFiumCore sem mudar o identificador, o indice
/// diria que nada mudou: este teste e a trava.
/// </summary>
public class MotorDeExtracaoTests
{
    [Fact]
    public void Identificador_do_PDFium_acompanha_a_versao_exata_de_PDFiumCore_e_do_binario_em_Directory_Packages_props()
    {
        var versoes = XDocument.Load(Localizar("Directory.Packages.props")).Descendants("PackageVersion")
            .ToDictionary(e => e.Attribute("Include")!.Value, e => e.Attribute("Version")!.Value);

        // Versao EXATA entre colchetes (nunca faixa nem curinga: o NuGet lista PDFiumCore 4688.0.0 como maior).
        Assert.Equal("[157.0.8100]", versoes["PDFiumCore"]);
        Assert.Equal("[157.0.8100]", versoes["bblanchon.PDFium.Win32"]);
        Assert.Equal(MotoresDeExtracao.Pdfium, "pdfium-" + versoes["PDFiumCore"].Trim('[', ']'));
    }

    [Fact]
    public void Nenhum_pacote_de_PDF_alem_dos_da_lista_7d_esta_nas_versoes_centrais()
    {
        var pacotes = XDocument.Load(Localizar("Directory.Packages.props")).Descendants("PackageVersion")
            .Select(e => e.Attribute("Include")!.Value)
            .Where(n => n.Contains("pdf", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();

        // ARCHITECTURE 7(d) itens 4, 5 e 6: PDFiumCore, bblanchon.PDFium.Win32 e PdfPig (este so em teste). Docnet.Core e outros nao.
        Assert.Equal(["PDFiumCore", "PdfPig", "bblanchon.PDFium.Win32"], pacotes);
    }

    private static string Localizar(string arquivo)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidato = Path.Combine(dir.FullName, arquivo);
            if (File.Exists(candidato))
            {
                return candidato;
            }
        }

        throw new FileNotFoundException(arquivo + " nao encontrado acima de " + AppContext.BaseDirectory);
    }
}
