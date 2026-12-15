namespace Alexandria.Desktop.Tests;

/// <summary>
/// ARCHITECTURE 1.2: o Desktop so conhece Alexandria.Infrastructure na raiz de composicao (pasta Composicao/).
/// Varre o codigo-fonte porque a regra e por pasta, que a reflexao nao enxerga.
/// </summary>
public sealed class ArquiteturaDoDesktopTests
{
    [Fact]
    public void Infrastructure_so_aparece_na_pasta_Composicao()
    {
        var pastaDoDesktop = LocalizarPastaDoDesktop();
        var composicao = Path.Combine(pastaDoDesktop, "Composicao") + Path.DirectorySeparatorChar;

        var infratores = Directory.EnumerateFiles(pastaDoDesktop, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.StartsWith(composicao, StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\"))
            .Where(f => File.ReadAllText(f).Contains("Alexandria.Infrastructure", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.True(infratores.Count == 0, "Fora de Composicao/ usam Infrastructure: " + string.Join(", ", infratores));
    }

    [Fact]
    public void Desktop_nao_referencia_pacote_do_Serilog()
    {
        // O Serilog fica atras de Infrastructure (FabricaDeLog); o Desktop so fala ILogger.
        var csproj = File.ReadAllText(Path.Combine(LocalizarPastaDoDesktop(), "Alexandria.Desktop.csproj"));

        Assert.DoesNotContain("Serilog", csproj, StringComparison.Ordinal);
    }

    private static string LocalizarPastaDoDesktop()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidato = Path.Combine(dir.FullName, "src", "Alexandria.Desktop");
            if (Directory.Exists(candidato))
            {
                return candidato;
            }
        }

        throw new DirectoryNotFoundException("src\\Alexandria.Desktop nao encontrado acima de " + AppContext.BaseDirectory);
    }
}
