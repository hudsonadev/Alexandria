using System.Reflection;
using System.Xml.Linq;

namespace Alexandria.Domain.Tests;

/// <summary>
/// Regra de dependencia (ARCHITECTURE.md 1.2 e 8.1): Domain nao depende de nada fora do BCL.
/// Dois testes independentes: o grafo de referencias do assembly compilado (reflexao) e o
/// arquivo de projeto (nenhum ProjectReference nem PackageReference).
/// </summary>
public class ArquiteturaDeDependenciasTests
{
    private static readonly Assembly Dominio = typeof(LivroId).Assembly;

    [Fact]
    public void Assembly_do_Domain_referencia_somente_o_BCL()
    {
        var fora = Dominio.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(nome => !EhBcl(nome))
            .ToList();

        Assert.True(fora.Count == 0, "Domain referencia fora do BCL: " + string.Join(", ", fora));
    }

    [Fact]
    public void Projeto_do_Domain_nao_declara_ProjectReference_nem_PackageReference()
    {
        var csproj = XDocument.Load(LocalizarCsprojDoDomain());

        var referencias = csproj.Descendants()
            .Where(e => e.Name.LocalName is "ProjectReference" or "PackageReference" or "Reference")
            .Select(e => e.Name.LocalName + " " + (e.Attribute("Include")?.Value ?? "?"))
            .ToList();

        Assert.True(referencias.Count == 0, "Domain declara referencias: " + string.Join("; ", referencias));
    }

    [Fact]
    public void Domain_nao_usa_rede_nem_acesso_a_dados_nem_interface_grafica()
    {
        var proibidos = new[] { "System.Net.Http", "System.Net.Sockets", "System.Net.Primitives", "System.Data", "PresentationFramework", "WindowsBase" };

        var usados = Dominio.GetReferencedAssemblies().Select(a => a.Name!)
            .Where(n => proibidos.Contains(n)).ToList();

        Assert.Empty(usados);
    }

    private static bool EhBcl(string nome) =>
        nome is "mscorlib" or "netstandard" or "System" || nome.StartsWith("System.", StringComparison.Ordinal);

    private static string LocalizarCsprojDoDomain()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidato = Path.Combine(dir.FullName, "src", "Alexandria.Domain", "Alexandria.Domain.csproj");
            if (File.Exists(candidato))
                return candidato;
        }
        throw new FileNotFoundException("Alexandria.Domain.csproj nao encontrado acima de " + AppContext.BaseDirectory);
    }
}
