using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Alexandria.Infrastructure.Tests.Amostra;

namespace Alexandria.Infrastructure.Tests.Distribuicao;

/// <summary>
/// G6: o icone do farol (src\Alexandria.Desktop\Alexandria.ico, gerado por tools\gerar-icone.ps1) e o que o instalador passou a exigir
/// dele (SetupIconFile, imagens do assistente). Le bytes e texto; so o teste de compilacao chama o ISCC real, e so se ele estiver
/// instalado (sem ISCC o teste passa sem compilar: xUnit 2 nao tem "pular" dinamico). Nunca executa o Setup gerado.
/// </summary>
public class IconeEMarcaDoInstaladorTests : IDisposable
{
    private static readonly int[] TamanhosEsperados = [16, 20, 24, 32, 40, 48, 64, 256];
    private static readonly byte[] AssinaturaPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly string _temp = Path.Combine(Path.GetTempPath(), "alexandria-tests", "icone-" + Guid.NewGuid().ToString("N"));

    public IconeEMarcaDoInstaladorTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        try { Directory.Delete(_temp, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string Raiz() => LocalizadorDaAmostra.RaizDoRepositorio();

    private static string CaminhoDoIco() => Path.Combine(Raiz(), "src", "Alexandria.Desktop", "Alexandria.ico");

    private static string PastaDosPng() => Path.Combine(Raiz(), "design", "alexandria", "icone", "final", "png");

    private static (int Largura, int Altura, byte Profundidade, byte TipoDeCor) LerIhdr(byte[] png)
    {
        Assert.True(png.Length > 33 && png.AsSpan(0, 8).SequenceEqual(AssinaturaPng), "nao e um PNG");
        return (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)), png[24], png[25]);
    }

    private sealed record Entrada(int Largura, int Altura, int Planos, int Bits, int Tamanho, int Deslocamento);

    private static List<Entrada> LerEntradas(byte[] ico)
    {
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(0, 2)));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2, 2)));
        var quantidade = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4, 2));
        var entradas = new List<Entrada>();
        for (var i = 0; i < quantidade; i++)
        {
            var e = ico.AsSpan(6 + (16 * i), 16);
            entradas.Add(new Entrada(
                e[0] == 0 ? 256 : e[0],
                e[1] == 0 ? 256 : e[1],
                BinaryPrimitives.ReadUInt16LittleEndian(e.Slice(4, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(e.Slice(6, 2)),
                BinaryPrimitives.ReadInt32LittleEndian(e.Slice(8, 4)),
                BinaryPrimitives.ReadInt32LittleEndian(e.Slice(12, 4))));
        }

        return entradas;
    }

    [Fact]
    public void Ico_tem_cabecalho_valido_e_as_oito_imagens_nos_tamanhos_do_farol()
    {
        var ico = File.ReadAllBytes(CaminhoDoIco());
        var entradas = LerEntradas(ico);

        Assert.Equal(TamanhosEsperados, entradas.Select(e => e.Largura));
        Assert.All(entradas, e =>
        {
            Assert.Equal(e.Largura, e.Altura);
            Assert.Equal(1, e.Planos);
            Assert.Equal(32, e.Bits);
        });

        // Dados contiguos, logo apos o diretorio, sem sobra no fim do arquivo.
        var esperado = 6 + (16 * entradas.Count);
        foreach (var e in entradas)
        {
            Assert.Equal(esperado, e.Deslocamento);
            esperado += e.Tamanho;
        }

        Assert.Equal(ico.Length, esperado);
    }

    [Fact]
    public void Ico_embute_o_PNG_de_256_sem_recodificar_e_usa_DIB_32bpp_com_mascara_nos_demais()
    {
        var ico = File.ReadAllBytes(CaminhoDoIco());

        foreach (var e in LerEntradas(ico))
        {
            var dados = ico.AsSpan(e.Deslocamento, e.Tamanho);
            if (e.Largura == 256)
            {
                Assert.True(dados.SequenceEqual(File.ReadAllBytes(Path.Combine(PastaDosPng(), "alexandria-icone-256.png"))), "a imagem de 256 deve ser o PNG original embutido");
                continue;
            }

            Assert.Equal(40, BinaryPrimitives.ReadInt32LittleEndian(dados[..4]));
            Assert.Equal(e.Largura, BinaryPrimitives.ReadInt32LittleEndian(dados.Slice(4, 4)));
            Assert.Equal(e.Largura * 2, BinaryPrimitives.ReadInt32LittleEndian(dados.Slice(8, 4)));
            Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(dados.Slice(12, 2)));
            Assert.Equal(32, BinaryPrimitives.ReadInt16LittleEndian(dados.Slice(14, 2)));
            Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(dados.Slice(16, 4)));
            var mascara = ((e.Largura + 31) / 32) * 4 * e.Largura;
            Assert.Equal(40 + (e.Largura * e.Largura * 4) + mascara, e.Tamanho);
        }
    }

    [Fact]
    public void Ico_versionado_e_exatamente_o_que_tools_gerar_icone_produz()
    {
        var saida = Path.Combine(_temp, "gerado.ico");

        var (codigo, texto) = RodarGerarIcone("-Saida", saida);

        Assert.True(codigo == 0, texto);
        Assert.Equal(File.ReadAllBytes(CaminhoDoIco()), File.ReadAllBytes(saida));
    }

    [Fact]
    public void Os_PNG_de_entrada_do_ico_tem_o_tamanho_exato_e_sao_RGBA_de_32_bits()
    {
        foreach (var t in TamanhosEsperados)
        {
            var (largura, altura, profundidade, tipoDeCor) = LerIhdr(File.ReadAllBytes(Path.Combine(PastaDosPng(), $"alexandria-icone-{t}.png")));

            Assert.Equal((t, t, (byte)8, (byte)6), (largura, altura, profundidade, tipoDeCor));
        }
    }

    [Fact]
    public void Imagens_do_assistente_do_Inno_existem_com_os_tamanhos_1x_e_2x()
    {
        var esperadas = new Dictionary<string, (int L, int A)>
        {
            ["inno-assistente-grande-164x314.png"] = (164, 314),
            ["inno-assistente-grande-328x628.png"] = (328, 628),
            ["inno-assistente-pequena-58.png"] = (58, 58),
            ["inno-assistente-pequena-116.png"] = (116, 116),
        };

        foreach (var (nome, tamanho) in esperadas)
        {
            var (largura, altura, _, _) = LerIhdr(File.ReadAllBytes(Path.Combine(PastaDosPng(), nome)));
            Assert.Equal(tamanho, (largura, altura));
        }
    }

    [Fact]
    public void Caminhos_do_iss_resolvem_para_arquivos_que_existem_a_partir_da_pasta_do_script()
    {
        var iss = File.ReadAllText(Path.Combine(Raiz(), "instalador", "Alexandria.iss"));
        var pastaDoIss = Path.Combine(Raiz(), "instalador");
        var pastaDaMarca = Definicao(iss, "PastaDaMarca");
        var icone = Definicao(iss, "IconeDoApp");

        var referencias = new List<string> { icone };
        foreach (var chave in new[] { "WizardImageFile", "WizardSmallImageFile" })
        {
            var linha = Regex.Match(iss, "(?m)^" + chave + @"=(.+?)\r?$").Groups[1].Value;
            referencias.AddRange(linha.Split(',').Select(p => p.Trim().Replace("{#PastaDaMarca}", pastaDaMarca, StringComparison.Ordinal)));
        }

        Assert.Equal(5, referencias.Count);
        Assert.All(referencias, r =>
        {
            Assert.False(Path.IsPathRooted(r), "caminho absoluto no .iss: " + r);
            Assert.True(File.Exists(Path.GetFullPath(Path.Combine(pastaDoIss, r))), "nao existe a partir de instalador\\: " + r);
        });
    }

    [Fact]
    public void Projeto_do_Desktop_usa_o_ico_como_icone_do_exe_e_como_recurso_para_Window_Icon()
    {
        var csproj = File.ReadAllText(Path.Combine(Raiz(), "src", "Alexandria.Desktop", "Alexandria.Desktop.csproj"));

        Assert.Contains("<ApplicationIcon>Alexandria.ico</ApplicationIcon>", csproj, StringComparison.Ordinal);
        Assert.Contains("<Resource Include=\"Alexandria.ico\" />", csproj, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplicationIcon", File.ReadAllText(Path.Combine(Raiz(), "src", "Alexandria.Extractor", "Alexandria.Extractor.csproj")), StringComparison.Ordinal);
    }

    [Fact]
    public void Mutacao_sem_o_icone_ou_sem_as_imagens_do_assistente_e_detectada()
    {
        var iss = File.ReadAllText(Path.Combine(Raiz(), "instalador", "Alexandria.iss"));
        var semIcone = iss.Replace("SetupIconFile={#IconeDoApp}", "", StringComparison.Ordinal);
        var semImagem2x = iss.Replace(",{#PastaDaMarca}inno-assistente-grande-328x628.png", "", StringComparison.Ordinal);
        var corBranca = iss.Replace("WizardImageBackColor=#0E1726", "WizardImageBackColor=#FFFFFF", StringComparison.Ordinal);
        var semGuarda = iss.Replace("#if Ver < 0x06050200", "#if Ver < 0x06030000", StringComparison.Ordinal);

        Assert.Contains(ScriptDoInstaladorTests.Violacoes(semIcone), v => v.Contains("SetupIconFile", StringComparison.Ordinal));
        Assert.Contains(ScriptDoInstaladorTests.Violacoes(semImagem2x), v => v.Contains("WizardImageFile", StringComparison.Ordinal));
        Assert.Contains(ScriptDoInstaladorTests.Violacoes(corBranca), v => v.Contains("WizardImageBackColor", StringComparison.Ordinal));
        Assert.Contains(ScriptDoInstaladorTests.Violacoes(semGuarda), v => v.Contains("6.5.2", StringComparison.Ordinal));
    }

    /// <summary>
    /// Compila o .iss de verdade com o ISCC instalado, sobre uma pasta "publicada" minuscula e falsa (so o necessario), com saida na
    /// pasta temporaria. Sem ISCC na maquina, nao compila e passa. O Setup gerado nunca e executado.
    /// </summary>
    [Fact]
    public async Task Iss_compila_no_ISCC_real_quando_ele_esta_instalado_e_o_Setup_so_leva_a_pasta_publicada()
    {
        var iscc = AcharIscc();
        if (iscc is null)
        {
            return;
        }

        var publicada = Directory.CreateDirectory(Path.Combine(_temp, "publicada")).FullName;
        File.WriteAllText(Path.Combine(publicada, "Alexandria.exe"), "falso");
        File.WriteAllText(Path.Combine(publicada, "THIRD-PARTY-NOTICES.txt"), "avisos");
        File.WriteAllText(Path.Combine(publicada, "VERSAO.txt"), "0.0.0");
        var saida = Path.Combine(_temp, "saida");

        var psi = new ProcessStartInfo(iscc)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "/Q", "/DVersao=0.0.0", "/DPastaPublicada=" + publicada, "/O" + saida, "/FTeste", Path.Combine(Raiz(), "instalador", "Alexandria.iss") })
        {
            psi.ArgumentList.Add(a);
        }

        using var p = Process.Start(psi)!;
        var texto = p.StandardOutput.ReadToEndAsync();
        var erro = p.StandardError.ReadToEndAsync();
        using var limite = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        await p.WaitForExitAsync(limite.Token);
        var saidaTexto = await texto + await erro;

        Assert.True(p.ExitCode == 0, saidaTexto);
        Assert.True(File.Exists(Path.Combine(saida, "Teste.exe")));
        Assert.DoesNotContain("Warning", saidaTexto, StringComparison.OrdinalIgnoreCase);
    }

    private static string? AcharIscc()
    {
        var candidatos = new List<string?>
        {
            Environment.GetEnvironmentVariable("ALEXANDRIA_ISCC"),
            Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? string.Empty, "Programs", "Inno Setup 6", "ISCC.exe"),
            Path.Combine(Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? string.Empty, "Inno Setup 6", "ISCC.exe"),
            Path.Combine(Environment.GetEnvironmentVariable("ProgramFiles") ?? string.Empty, "Inno Setup 6", "ISCC.exe"),
        };
        return candidatos.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c) && File.Exists(c));
    }

    private static string Definicao(string iss, string nome)
    {
        var m = Regex.Match(iss, "(?m)^#define " + nome + @" SourcePath \+ ""([^""]+)""\r?$");
        Assert.True(m.Success, "falta #define " + nome);
        return m.Groups[1].Value;
    }

    private static (int Codigo, string Saida) RodarGerarIcone(params string[] argumentos)
    {
        var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        var psi = new ProcessStartInfo(powershell)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(Raiz(), "tools", "gerar-icone.ps1") }.Concat(argumentos))
        {
            psi.ArgumentList.Add(a);
        }

        using var processo = Process.Start(psi)!;
        var saida = processo.StandardOutput.ReadToEndAsync();
        var erro = processo.StandardError.ReadToEndAsync();
        Assert.True(processo.WaitForExit(120_000), "gerar-icone.ps1 nao terminou em 2 minutos");
        Task.WaitAll(saida, erro);
        return (processo.ExitCode, saida.Result + erro.Result);
    }
}
