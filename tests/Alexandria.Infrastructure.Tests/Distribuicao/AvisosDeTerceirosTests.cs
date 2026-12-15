using System.Text.Json;
using Alexandria.Infrastructure.Tests.Amostra;

namespace Alexandria.Infrastructure.Tests.Distribuicao;

/// <summary>
/// E7-4: todo pacote NuGet que vai para a publicacao precisa constar de THIRD-PARTY-NOTICES.txt (R-06). A lista copiada vem do
/// project.assets.json restaurado (o mesmo que o publish usa); a verificacao da pasta ja publicada fica em tools\verificar-publicacao.ps1.
/// </summary>
public class AvisosDeTerceirosTests
{
    private static readonly string[] Projetos = ["Alexandria.Desktop", "Alexandria.Extractor"];

    [Fact]
    public void Todo_pacote_que_vai_na_publicacao_consta_do_arquivo_de_avisos()
    {
        var raiz = LocalizadorDaAmostra.RaizDoRepositorio();
        var avisos = File.ReadAllText(Path.Combine(raiz, "THIRD-PARTY-NOTICES.txt"));

        var copiados = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var projeto in Projetos)
        {
            var assets = File.ReadAllText(Path.Combine(raiz, "src", projeto, "obj", "project.assets.json"));
            copiados.UnionWith(PacotesCopiados(assets));
        }

        Assert.True(copiados.Count >= 15, "a leitura do project.assets.json devolveu pacotes de menos: " + copiados.Count);
        Assert.Empty(SemAviso(copiados, avisos));
    }

    [Fact]
    public void Pacote_ausente_do_arquivo_de_avisos_e_detectado()
    {
        var avisos = "* Dapper 2.1.100\n    Distribuido: sim\n";
        var assets = """
            { "targets": { "net10.0-windows": {
                "Dapper/2.1.100": { "type": "package", "runtime": { "lib/net8.0/Dapper.dll": {} } },
                "Fulano.Novo/1.2.3": { "type": "package", "runtime": { "lib/net8.0/Fulano.dll": {} } },
                "So.Compila/1.0.0": { "type": "package", "compile": { "lib/net8.0/So.dll": {} } },
                "Marcador/1.0.0": { "type": "package", "runtime": { "lib/net8.0/_._": {} } },
                "Meu.Projeto/1.0.0": { "type": "project", "runtime": { "bin/Meu.dll": {} } }
            } } }
            """;

        var copiados = PacotesCopiados(assets);

        Assert.Equal(["Dapper 2.1.100", "Fulano.Novo 1.2.3"], copiados.OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal(["Fulano.Novo 1.2.3"], SemAviso(copiados, avisos));
    }

    [Fact]
    public void Versao_diferente_no_arquivo_de_avisos_conta_como_ausente()
    {
        var avisos = "* Dapper 2.1.99\n";
        Assert.Equal(["Dapper 2.1.100"], SemAviso(["Dapper 2.1.100"], avisos));
    }

    [Fact]
    public void Arquivo_de_avisos_nao_afirma_texto_de_licenca_sem_ter_lido()
    {
        var avisos = File.ReadAllText(Path.Combine(LocalizadorDaAmostra.RaizDoRepositorio(), "THIRD-PARTY-NOTICES.txt"));

        // Os itens que nao foram lidos na origem precisam aparecer marcados, e o resumo da secao 9 precisa existir.
        Assert.Contains("[NAO VERIFICADO]", avisos);
        Assert.Contains("9. ITENS NAO VERIFICADOS", avisos);
        Assert.Contains("WebView2 Runtime: NAO e redistribuido", avisos);
        // Texto da Apache-2.0 do PDF.js e MIT da .NET Foundation presentes (as referencias [TEXTO-PADRAO] apontam para eles).
        Assert.Contains("Apache License", avisos);
        Assert.Contains("Permission is hereby granted, free of charge", avisos);
    }

    /// <summary>"Id Versao" de cada pacote com ao menos um arquivo real (nao "_._") de runtime, native ou resource.</summary>
    internal static IReadOnlyList<string> PacotesCopiados(string projectAssetsJson)
    {
        using var doc = JsonDocument.Parse(projectAssetsJson);
        var alvos = doc.RootElement.GetProperty("targets").EnumerateObject().ToList();
        var alvo = alvos.FirstOrDefault(a => a.Name.EndsWith("/win-x64", StringComparison.Ordinal));
        if (alvo.Value.ValueKind == JsonValueKind.Undefined)
        {
            alvo = alvos[0];
        }

        var resultado = new List<string>();
        foreach (var biblioteca in alvo.Value.EnumerateObject())
        {
            if (biblioteca.Value.GetProperty("type").GetString() != "package")
            {
                continue;
            }

            var temArquivo = new[] { "runtime", "native", "runtimeTargets", "resource" }.Any(categoria =>
                biblioteca.Value.TryGetProperty(categoria, out var arquivos)
                && arquivos.EnumerateObject().Any(a => !a.Name.EndsWith("/_._", StringComparison.Ordinal)));
            if (temArquivo)
            {
                resultado.Add(biblioteca.Name.Replace('/', ' '));
            }
        }

        return resultado;
    }

    internal static IReadOnlyList<string> SemAviso(IEnumerable<string> pacotes, string avisos)
    {
        var linhas = avisos.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return pacotes.Where(p => !linhas.Contains("* " + p)).ToList();
    }
}
