using System.Diagnostics;
using System.Text;
using Alexandria.Infrastructure.Tests.Amostra;

namespace Alexandria.Infrastructure.Tests.Distribuicao;

/// <summary>
/// E7-4: os scripts de distribuicao (tools\*.ps1, Windows PowerShell 5.1) rodam de verdade. So leitura de arquivos do repositorio e
/// de pastas temporarias; nao publicam nada, nao instalam nada e nao tocam em %LocalAppData%\ALEXANDRIA.
/// </summary>
public class ScriptsDeDistribuicaoTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "alexandria-tests", "distribuicao-" + Guid.NewGuid().ToString("N"));

    public ScriptsDeDistribuicaoTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        try { Directory.Delete(_temp, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void Arquivo_de_avisos_da_raiz_corresponde_ao_que_o_gerador_produz()
    {
        // Precisa dos runtime packs win-x64 no cache do NuGet (vem de um publish autocontido). Sem eles nao ha como conferir: pula.
        if (!RuntimePackNoCache())
        {
            return;
        }

        var (codigo, saida) = Rodar("gerar-avisos.ps1", "-Verificar");

        Assert.True(codigo == 0, "gerar-avisos.ps1 -Verificar falhou:\n" + saida);
    }

    [Fact]
    public void Verificacao_recusa_pasta_vazia_e_lista_o_que_falta()
    {
        var pasta = Directory.CreateDirectory(Path.Combine(_temp, "vazia")).FullName;

        var (codigo, saida) = Rodar("verificar-publicacao.ps1", "-Pasta", pasta, "-SemExecutarExtractor");

        Assert.Equal(1, codigo);
        Assert.Contains("arquivo obrigatorio ausente: Alexandria.exe", saida);
        Assert.Contains(@"arquivo obrigatorio ausente: extractor\pdfium.dll", saida);
        Assert.Contains("VERIFICACAO FALHOU", saida);
    }

    [Fact]
    public void Verificacao_acusa_pdfjs_adulterado_pdb_de_teste_e_pacote_sem_aviso()
    {
        var pasta = Directory.CreateDirectory(Path.Combine(_temp, "adulterada")).FullName;
        var pdfjs = Directory.CreateDirectory(Path.Combine(pasta, "Viewer", "pdfjs")).FullName;
        File.WriteAllText(Path.Combine(pdfjs, "pdf.mjs"), "conteudo adulterado");
        File.WriteAllText(Path.Combine(pdfjs, "MANIFESTO.sha256"), new string('0', 64) + "  pdf.mjs\n");
        File.WriteAllText(Path.Combine(pdfjs, "intruso.js"), "x");
        File.WriteAllText(Path.Combine(pasta, "Alexandria.pdb"), "x");
        File.WriteAllText(Path.Combine(pasta, "xunit.core.dll"), "x");
        File.Copy(Path.Combine(LocalizadorDaAmostra.RaizDoRepositorio(), "THIRD-PARTY-NOTICES.txt"), Path.Combine(pasta, "THIRD-PARTY-NOTICES.txt"));
        File.WriteAllText(Path.Combine(pasta, "Alexandria.deps.json"),
            """{ "libraries": { "Fulano.Novo/1.2.3": { "type": "package" }, "Dapper/2.1.100": { "type": "package" } } }""");

        var (codigo, saida) = Rodar("verificar-publicacao.ps1", "-Pasta", pasta, "-SemExecutarExtractor");

        Assert.Equal(1, codigo);
        Assert.Contains("pdfjs: hash diferente em pdf.mjs", saida);
        Assert.Contains("pdfjs: arquivo fora do manifesto: intruso.js", saida);
        Assert.Contains("arquivo indesejado: Alexandria.pdb", saida);
        Assert.Contains("arquivo indesejado: xunit.core.dll", saida);
        Assert.Contains("pacote copiado sem aviso em THIRD-PARTY-NOTICES.txt: Fulano.Novo 1.2.3", saida);
        Assert.DoesNotContain("sem aviso em THIRD-PARTY-NOTICES.txt: Dapper", saida);
    }

    [Fact]
    public void Publicar_recusa_pasta_de_saida_ja_ocupada()
    {
        var ocupada = Directory.CreateDirectory(Path.Combine(_temp, "ocupada")).FullName;
        File.WriteAllText(Path.Combine(ocupada, "qualquer.txt"), "x");

        var (codigo, saida) = Rodar("publicar.ps1", "-Saida", ocupada);

        // Falha antes de compilar qualquer coisa (ou aborta por haver o app em execucao: codigo 2). Nunca escreve na pasta.
        Assert.NotEqual(0, codigo);
        Assert.Equal("qualquer.txt", Assert.Single(Directory.GetFileSystemEntries(ocupada).Select(e => Path.GetFileName(e))));
        Assert.True(saida.Contains("ja existe e nao esta vazia", StringComparison.Ordinal) || codigo == 2, saida);
    }

    private static bool RuntimePackNoCache()
    {
        var cache = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (string.IsNullOrWhiteSpace(cache))
        {
            cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        }

        var pasta = Path.Combine(cache, "microsoft.netcore.app.runtime.win-x64");
        return Directory.Exists(pasta) && Directory.EnumerateDirectories(pasta, "10.*").Any();
    }

    private static (int Codigo, string Saida) Rodar(string script, params string[] argumentos)
    {
        var raiz = LocalizadorDaAmostra.RaizDoRepositorio();
        var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        var psi = new ProcessStartInfo(powershell)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(raiz, "tools", script) }.Concat(argumentos))
        {
            psi.ArgumentList.Add(a);
        }

        using var processo = Process.Start(psi)!;
        var saida = processo.StandardOutput.ReadToEndAsync();
        var erro = processo.StandardError.ReadToEndAsync();
        if (!processo.WaitForExit(120_000))
        {
            processo.Kill(entireProcessTree: true);
            throw new TimeoutException("O script " + script + " nao terminou em 120 s.");
        }

        processo.WaitForExit();
        return (processo.ExitCode, saida.Result + erro.Result);
    }
}
