using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Alexandria.Infrastructure.Tests.Amostra;

namespace Alexandria.Infrastructure.Tests.Distribuicao;

/// <summary>
/// E7-4 parte B: tools\gerar-instalador.ps1 (Windows PowerShell 5.1) roda de verdade, mas SEMPRE contra um ISCC falso criado numa pasta
/// temporaria (um .cmd que registra os argumentos e cria um Setup.exe vazio). O Inno Setup real nao e usado nem instalado aqui.
/// Nao toca em %LocalAppData%\ALEXANDRIA nem na pasta artefatos\ do repositorio.
/// </summary>
public class GerarInstaladorScriptTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "alexandria-tests", "instalador-" + Guid.NewGuid().ToString("N"));

    public GerarInstaladorScriptTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        try { Directory.Delete(_temp, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void Sem_ISCC_instalado_aborta_com_instrucao_em_portugues_e_nao_baixa_nada()
    {
        var vazio = Directory.CreateDirectory(Path.Combine(_temp, "sem-inno")).FullName;

        // Os locais padrao do Inno ficam apontados para uma pasta vazia; sem ALEXANDRIA_ISCC nada e encontrado.
        var (codigo, saida) = Rodar(AmbienteSemInno(vazio), "-Pasta", Directory.CreateDirectory(Path.Combine(_temp, "pub")).FullName);

        Assert.True(codigo == 3, saida);
        Assert.Contains("ISCC.exe", saida);
        Assert.Contains("jrsoftware.org", saida);
        Assert.Contains("Inno Setup 6", saida);
        Assert.Contains("ALEXANDRIA_ISCC", saida);
        Assert.Empty(Directory.GetFileSystemEntries(vazio));
    }

    [Fact]
    public void Variavel_ALEXANDRIA_ISCC_apontando_para_arquivo_inexistente_aborta()
    {
        var ambiente = AmbienteSemInno(Directory.CreateDirectory(Path.Combine(_temp, "sem-inno")).FullName);
        ambiente["ALEXANDRIA_ISCC"] = Path.Combine(_temp, "nao-existe", "ISCC.exe");

        var (codigo, saida) = Rodar(ambiente, "-Pasta", _temp);

        Assert.True(codigo == 3, saida);
        Assert.Contains("ALEXANDRIA_ISCC aponta para um arquivo que nao existe", saida);
    }

    [Fact]
    public void Pasta_publicada_inexistente_aborta_sem_chamar_o_ISCC()
    {
        var iscc = CriarIsccFalso();

        var (codigo, saida) = Rodar(AmbienteComIscc(iscc), "-Pasta", Path.Combine(_temp, "nao-existe"));

        Assert.True(codigo == 4, saida);
        Assert.Contains("a pasta publicada nao existe", saida);
        Assert.False(File.Exists(ArquivoDeArgumentos(iscc)));
    }

    [Fact]
    public void Pasta_publicada_invalida_aborta_sem_chamar_o_ISCC_e_sem_gerar_Setup()
    {
        var iscc = CriarIsccFalso();
        var pasta = Directory.CreateDirectory(Path.Combine(_temp, "publicacao-vazia")).FullName;
        var saidaDoSetup = Path.Combine(_temp, "saida");

        var (codigo, saida) = Rodar(AmbienteComIscc(iscc), "-Pasta", pasta, "-Saida", saidaDoSetup);

        Assert.True(codigo == 5, saida);
        Assert.Contains("arquivo obrigatorio ausente: Alexandria.exe", saida);
        Assert.Contains("nao passou na verificacao", saida);
        Assert.False(File.Exists(ArquivoDeArgumentos(iscc)));
        Assert.False(Directory.Exists(saidaDoSetup));
    }

    [Fact]
    public void Versao_da_publicacao_diferente_do_projeto_aborta()
    {
        var iscc = CriarIsccFalso();
        var pasta = CriarPublicacaoDeTeste("9.9.9");

        var (codigo, saida) = Rodar(AmbienteComIscc(iscc), "-Pasta", pasta, "-Saida", Path.Combine(_temp, "saida"), "-PularVerificacaoSoParaTestes");

        Assert.True(codigo == 6, saida);
        Assert.Contains("a publicacao e da versao 9.9.9", saida);
        Assert.False(File.Exists(ArquivoDeArgumentos(iscc)));
    }

    [Fact]
    public void Gera_o_Setup_passa_versao_e_pasta_por_D_e_grava_o_hash_correto()
    {
        var iscc = CriarIsccFalso();
        var versao = VersaoDoProjeto();
        var pasta = CriarPublicacaoDeTeste(versao);
        var saidaDoSetup = Path.Combine(_temp, "saida");

        var (codigo, saida) = Rodar(AmbienteComIscc(iscc), "-Pasta", pasta, "-Saida", saidaDoSetup, "-PularVerificacaoSoParaTestes");

        Assert.True(codigo == 0, saida);
        var setup = Path.Combine(saidaDoSetup, $"Alexandria-{versao}-Setup.exe");
        Assert.True(File.Exists(setup), saida);

        var argumentos = File.ReadAllText(ArquivoDeArgumentos(iscc));
        Assert.Contains($"/DVersao={versao}", argumentos);
        Assert.Contains("/DPastaPublicada=" + pasta, argumentos);
        Assert.Contains("/O" + saidaDoSetup, argumentos);
        Assert.Contains($"/FAlexandria-{versao}-Setup", argumentos);
        Assert.EndsWith(Path.Combine("instalador", "Alexandria.iss"), argumentos.Trim(), StringComparison.Ordinal);

        var hashEsperado = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(setup))).ToLowerInvariant();
        Assert.Contains(hashEsperado, saida);
        Assert.Equal($"{hashEsperado}  Alexandria-{versao}-Setup.exe\n", File.ReadAllText(setup + ".sha256"));
    }

    [Fact]
    public void Recusa_sobrescrever_um_Setup_ja_gerado()
    {
        var iscc = CriarIsccFalso();
        var versao = VersaoDoProjeto();
        var pasta = CriarPublicacaoDeTeste(versao);
        var saidaDoSetup = Path.Combine(_temp, "saida");
        Directory.CreateDirectory(saidaDoSetup);
        var setup = Path.Combine(saidaDoSetup, $"Alexandria-{versao}-Setup.exe");
        File.WriteAllText(setup, "setup anterior");

        var (codigo, saida) = Rodar(AmbienteComIscc(iscc), "-Pasta", pasta, "-Saida", saidaDoSetup, "-PularVerificacaoSoParaTestes");

        Assert.True(codigo == 7, saida);
        Assert.Contains("o script nao sobrescreve", saida);
        Assert.Equal("setup anterior", File.ReadAllText(setup));
        Assert.False(File.Exists(ArquivoDeArgumentos(iscc)));
    }

    [Fact]
    public void Recusa_rodar_se_houver_processo_com_o_nome_checado_e_nao_encerra_nada()
    {
        // Processo FALSO, criado e encerrado aqui: copia renomeada (nome unico) de um exe inofensivo do sistema.
        var nome = "AlexandriaFalso" + Guid.NewGuid().ToString("N")[..8];
        var copia = Path.Combine(_temp, nome + ".exe");
        File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "ping.exe"), copia);
        var iscc = CriarIsccFalso();
        using var falso = Process.Start(new ProcessStartInfo(copia, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            var ambiente = AmbienteComIscc(iscc);
            ambiente["ALEXANDRIA_PROCESSOS_A_CHECAR"] = nome;

            var (codigo, saida) = Rodar(ambiente, "-Pasta", CriarPublicacaoDeTeste(VersaoDoProjeto()), "-Saida", Path.Combine(_temp, "saida"), "-PularVerificacaoSoParaTestes");

            Assert.True(codigo == 2, saida);
            Assert.Contains("ha processo do ALEXANDRIA em execucao (" + nome, saida);
            Assert.False(falso.HasExited, "o script nao pode encerrar o processo");
            Assert.False(File.Exists(ArquivoDeArgumentos(iscc)));
        }
        finally
        {
            if (!falso.HasExited) { falso.Kill(); falso.WaitForExit(); }
        }
    }

    [Fact]
    public void Texto_do_script_nao_baixa_nada_nao_assina_e_nao_encerra_processos()
    {
        var texto = File.ReadAllText(Path.Combine(LocalizadorDaAmostra.RaizDoRepositorio(), "tools", "gerar-instalador.ps1"));

        Assert.DoesNotMatch(new Regex(@"(?i)Invoke-WebRequest|Invoke-RestMethod|DownloadFile|Start-BitsTransfer|\bcurl\b|\bwget\b|WebClient"), texto);
        Assert.DoesNotMatch(new Regex(@"(?i)signtool|Set-AuthenticodeSignature"), texto);
        Assert.DoesNotMatch(new Regex(@"(?i)Stop-Process|\.Kill\(|taskkill"), texto);
        Assert.Contains("jrsoftware.org", texto, StringComparison.Ordinal);
        // Padrao da checagem de processos: o app e o extractor, quando a variavel dos testes nao existe.
        Assert.Contains("$nomesChecados = @('Alexandria', 'Alexandria.Extractor')", texto, StringComparison.Ordinal);
    }

    private static string VersaoDoProjeto()
    {
        var props = File.ReadAllText(Path.Combine(LocalizadorDaAmostra.RaizDoRepositorio(), "Directory.Build.props"));
        return Regex.Match(props, @"<Version>([^<]+)</Version>").Groups[1].Value.Trim();
    }

    /// <summary>Pasta "publicada" so com o VERSAO.txt (a verificacao real e pulada nos testes que usam este metodo).</summary>
    private string CriarPublicacaoDeTeste(string versao)
    {
        var pasta = Directory.CreateDirectory(Path.Combine(_temp, "publicacao-" + Guid.NewGuid().ToString("N")[..6])).FullName;
        File.WriteAllText(Path.Combine(pasta, "VERSAO.txt"), versao + "\n");
        return pasta;
    }

    /// <summary>ISCC falso: registra os argumentos (um por linha) em args.log e cria o Setup vazio em /O + /F + .exe.</summary>
    private string CriarIsccFalso()
    {
        var pasta = Directory.CreateDirectory(Path.Combine(_temp, "iscc-falso")).FullName;
        File.WriteAllText(Path.Combine(pasta, "iscc-falso.ps1"),
            """
            $args | Add-Content -Path (Join-Path $PSScriptRoot 'args.log') -Encoding ASCII
            $o = ($args | Where-Object { $_ -like '/O*' } | Select-Object -First 1).Substring(2)
            $f = ($args | Where-Object { $_ -like '/F*' } | Select-Object -First 1).Substring(2)
            New-Item -ItemType File -Path (Join-Path $o ($f + '.exe')) | Out-Null
            exit 0
            """);
        var cmd = Path.Combine(pasta, "ISCC.cmd");
        File.WriteAllText(cmd, "@echo off\r\npowershell -NoProfile -ExecutionPolicy Bypass -File \"%~dp0iscc-falso.ps1\" %*\r\nexit /b %ERRORLEVEL%\r\n");
        return cmd;
    }

    private static string ArquivoDeArgumentos(string iscc) => Path.Combine(Path.GetDirectoryName(iscc)!, "args.log");

    private static Dictionary<string, string?> AmbienteSemInno(string pastaVazia) => new()
    {
        ["ALEXANDRIA_ISCC"] = null,
        ["LOCALAPPDATA"] = pastaVazia,
        ["ProgramFiles"] = pastaVazia,
        ["ProgramFiles(x86)"] = pastaVazia,
    };

    private static Dictionary<string, string?> AmbienteComIscc(string iscc) => new() { ["ALEXANDRIA_ISCC"] = iscc };

    /// <summary>
    /// Roda o script com a checagem de processos apontada para um nome que nao existe (ALEXANDRIA_PROCESSOS_A_CHECAR): outras suites
    /// em paralelo criam Alexandria.Extractor.exe legitimos, e o que se testa aqui nao e essa trava (ela tem teste proprio).
    /// </summary>
    private static (int Codigo, string Saida) Rodar(Dictionary<string, string?> ambiente, params string[] argumentos)
    {
        if (!ambiente.ContainsKey("ALEXANDRIA_PROCESSOS_A_CHECAR"))
        {
            ambiente["ALEXANDRIA_PROCESSOS_A_CHECAR"] = "AlexandriaProcessoQueNaoExiste-" + Guid.NewGuid().ToString("N");
        }

        return RodarUmaVez(ambiente, argumentos);
    }

    private static (int Codigo, string Saida) RodarUmaVez(Dictionary<string, string?> ambiente, params string[] argumentos)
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
        foreach (var (chave, valor) in ambiente)
        {
            if (valor is null) { psi.Environment.Remove(chave); } else { psi.Environment[chave] = valor; }
        }

        foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(raiz, "tools", "gerar-instalador.ps1") }.Concat(argumentos))
        {
            psi.ArgumentList.Add(a);
        }

        using var processo = Process.Start(psi)!;
        var saida = processo.StandardOutput.ReadToEndAsync();
        var erro = processo.StandardError.ReadToEndAsync();
        if (!processo.WaitForExit(120_000))
        {
            processo.Kill(entireProcessTree: true);
            throw new TimeoutException("gerar-instalador.ps1 nao terminou em 120 s.");
        }

        processo.WaitForExit();
        return (processo.ExitCode, saida.Result + erro.Result);
    }
}
