using System.Reflection;
using System.Xml.Linq;
using Alexandria.Application.Armazenamento;
using Alexandria.Domain;

namespace Alexandria.Application.Tests;

/// <summary>
/// Regras de dependencia da ARCHITECTURE 1.2 e 8.1. Application referencia somente o Domain e o BCL (mais Microsoft.Extensions.Logging.Abstractions, 7d item 9); e a
/// tabela de ProjectReference da solucao e conferida no arquivo de projeto de cada camada.
/// </summary>
public class ArquiteturaDaApplicationTests
{
    private const string AbstracoesDeLog = "Microsoft.Extensions.Logging.Abstractions";

    private static readonly Assembly Application = typeof(IArmazenamentoArquivos).Assembly;

    [Fact]
    public void Assembly_da_Application_referencia_somente_o_Domain_o_BCL_e_as_abstracoes_de_log()
    {
        var fora = Application.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(nome => nome != typeof(LivroId).Assembly.GetName().Name && !EhBcl(nome) && nome != AbstracoesDeLog)
            .ToList();

        Assert.True(fora.Count == 0, "Application referencia fora de Domain e BCL: " + string.Join(", ", fora));
    }

    [Fact]
    public void Application_nao_usa_rede_acesso_a_dados_nem_interface_grafica()
    {
        var proibidos = new[] { "System.Net.Http", "System.Net.Sockets", "System.Net.Primitives", "System.Data", "System.Data.Common", "PresentationFramework", "WindowsBase", "Microsoft.Data.Sqlite", "PDFiumCore" };

        var usados = Application.GetReferencedAssemblies().Select(a => a.Name!).Where(n => proibidos.Contains(n)).ToList();

        Assert.Empty(usados);
    }

    [Fact]
    public void Projeto_da_Application_so_declara_ProjectReference_para_o_Domain_e_um_unico_pacote_as_abstracoes_de_log()
    {
        var referencias = Referencias("Alexandria.Application");

        Assert.Equal([AbstracoesDeLog], referencias.Pacotes);
        Assert.Equal(["Alexandria.Domain"], referencias.Projetos);
    }

    [Theory]
    [InlineData("Alexandria.Domain", new string[0])]
    [InlineData("Alexandria.Infrastructure", new[] { "Alexandria.Application", "Alexandria.Domain" })]
    [InlineData("Alexandria.Desktop", new[] { "Alexandria.Application", "Alexandria.Domain", "Alexandria.Infrastructure" })]
    public void Cada_camada_so_referencia_o_que_a_arquitetura_permite(string projeto, string[] projetosEsperados)
    {
        var referencias = Referencias(projeto);

        Assert.Equal(projetosEsperados.Order(StringComparer.Ordinal), referencias.Projetos.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(referencias.Pacotes, p => p.StartsWith("PDFium", StringComparison.OrdinalIgnoreCase) || p.StartsWith("bblanchon", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Extractor_referencia_so_Application_e_Domain_e_e_o_unico_dono_do_PDFium()
    {
        var referencias = Referencias("Alexandria.Extractor");

        Assert.Equal(["Alexandria.Application", "Alexandria.Domain"], referencias.Projetos.Order(StringComparer.Ordinal));
        Assert.Equal(["PDFiumCore", "bblanchon.PDFium.Win32"], referencias.Pacotes.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Ninguem_alem_do_Extractor_referencia_o_wrapper_do_PDFium_e_o_Extractor_nao_e_referenciado_por_producao()
    {
        // Um so wrapper por executavel (ARCHITECTURE 7a nota 2): o binario nativo fica na pasta do Extractor, nunca na do app.
        foreach (var projeto in new[] { "Alexandria.Domain", "Alexandria.Application", "Alexandria.Infrastructure", "Alexandria.Desktop" })
        {
            var referencias = Referencias(projeto);
            Assert.DoesNotContain(referencias.Pacotes, p => p.Contains("PDFium", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain("Alexandria.Extractor", referencias.Projetos);
        }
    }

    [Fact]
    public void Desktop_so_referencia_o_Extractor_para_ordem_de_build()
    {
        var somenteBuild = XDocument.Load(Localizar("Alexandria.Desktop")).Descendants("ProjectReference")
            .Where(e => string.Equals(e.Attribute("ReferenceOutputAssembly")?.Value, "false", StringComparison.OrdinalIgnoreCase))
            .Select(e => Path.GetFileNameWithoutExtension((e.Attribute("Include")?.Value ?? "?").Replace('\\', '/')))
            .ToList();

        Assert.Equal(["Alexandria.Extractor"], somenteBuild);
    }

    private static bool EhBcl(string nome) =>
        nome is "mscorlib" or "netstandard" or "System" || nome.StartsWith("System.", StringComparison.Ordinal);

    private static (IReadOnlyList<string> Projetos, IReadOnlyList<string> Pacotes) Referencias(string projeto)
    {
        var csproj = XDocument.Load(Localizar(projeto));
        // ReferenceOutputAssembly=false e so ordem de build (o assembly nao entra no projeto): ver Desktop_so_referencia_o_Extractor_para_ordem_de_build.
        var projetos = csproj.Descendants("ProjectReference")
            .Where(e => !string.Equals(e.Attribute("ReferenceOutputAssembly")?.Value, "false", StringComparison.OrdinalIgnoreCase))
            .Select(e => Path.GetFileNameWithoutExtension((e.Attribute("Include")?.Value ?? "?").Replace('\\', '/')))
            .ToList();
        var pacotes = csproj.Descendants("PackageReference").Select(e => e.Attribute("Include")?.Value ?? "?").ToList();
        return (projetos, pacotes);
    }

    private static string Localizar(string projeto)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidato = Path.Combine(dir.FullName, "src", projeto, projeto + ".csproj");
            if (File.Exists(candidato))
            {
                return candidato;
            }
        }

        throw new FileNotFoundException(projeto + ".csproj nao encontrado acima de " + AppContext.BaseDirectory);
    }
}
