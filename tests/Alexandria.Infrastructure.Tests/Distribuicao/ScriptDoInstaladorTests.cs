using System.Text.RegularExpressions;
using Alexandria.Infrastructure.Tests.Amostra;

namespace Alexandria.Infrastructure.Tests.Distribuicao;

/// <summary>
/// E7-4 parte B: invariantes do instalador (instalador\Alexandria.iss) conferidas lendo o arquivo como texto. Nao ha Inno Setup
/// nesta maquina, entao NADA aqui compila o script: o que o compilador aceita fica para o primeiro ISCC do gestor (ver
/// comentarios "VERIFICAR NO ISCC" no proprio .iss). As mutacoes provam que as regras pegam violacoes de verdade.
/// </summary>
public class ScriptDoInstaladorTests
{
    private static string Iss() => File.ReadAllText(Path.Combine(LocalizadorDaAmostra.RaizDoRepositorio(), "instalador", "Alexandria.iss"));

    [Fact]
    public void Script_atual_nao_viola_nenhum_invariante()
    {
        Assert.Empty(Violacoes(Iss()));
    }

    [Fact]
    public void Mutacao_privilegio_de_administrador_e_detectada()
    {
        var mutado = Iss().Replace("PrivilegesRequired=lowest", "PrivilegesRequired=admin", StringComparison.Ordinal);

        Assert.NotEqual(Iss(), mutado);
        Assert.Contains(Violacoes(mutado), v => v.Contains("PrivilegesRequired=lowest", StringComparison.Ordinal));
    }

    [Fact]
    public void Mutacao_desinstalador_que_apaga_dados_sem_perguntar_e_detectada()
    {
        // Remove a condicao "= IDYES then": a chamada que apaga passa a rodar sempre.
        var mutado = Regex.Replace(Iss(), @"=\s*IDYES\s+then", "<> 0 then");

        Assert.NotEqual(Iss(), mutado);
        Assert.Contains(Violacoes(mutado), v => v.Contains("depois de IDYES", StringComparison.Ordinal));
    }

    [Fact]
    public void Mutacao_padrao_da_pergunta_sim_e_detectada()
    {
        var mutado = Iss().Replace("MB_YESNO or MB_DEFBUTTON2, IDNO", "MB_YESNO or MB_DEFBUTTON1, IDYES", StringComparison.Ordinal);

        Assert.NotEqual(Iss(), mutado);
        Assert.Contains(Violacoes(mutado), v => v.Contains("padrao Nao", StringComparison.Ordinal));
    }

    [Fact]
    public void Mutacao_instalacao_em_program_files_e_gravacao_em_hklm_sao_detectadas()
    {
        var emProgramFiles = Iss().Replace("{localappdata}\\Programs\\ALEXANDRIA", "{pf}\\ALEXANDRIA", StringComparison.Ordinal);
        var comHklm = Iss() + "\n[Registry]\nRoot: HKLM; Subkey: \"Software\\ALEXANDRIA\"; ValueType: string; ValueName: \"x\"; ValueData: \"y\"\n";
        var comBaixa = Iss().Replace("[Run]", "[Run]\nFilename: \"x\"; Flags: dummy ; DownloadTemporaryFile\n", StringComparison.Ordinal);

        Assert.Contains(Violacoes(emProgramFiles), v => v.Contains("DefaultDirName", StringComparison.Ordinal));
        Assert.Contains(Violacoes(emProgramFiles), v => v.Contains("{pf}", StringComparison.Ordinal));
        Assert.Contains(Violacoes(comHklm), v => v.Contains("HKLM", StringComparison.Ordinal));
        Assert.Contains(Violacoes(comBaixa), v => v.Contains("download", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Mutacao_versao_fixa_e_caminho_absoluto_sao_detectados()
    {
        var versaoFixa = Iss().Replace("AppVersion={#Versao}", "AppVersion=0.1.0", StringComparison.Ordinal);
        var caminho = Iss().Replace("{#PastaPublicada}\\*", "C:\\Users\\Fulano\\publicado\\*", StringComparison.Ordinal);

        Assert.Contains(Violacoes(versaoFixa), v => v.Contains("versao", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(Violacoes(caminho), v => v.Contains("caminho absoluto", StringComparison.Ordinal));
    }

    [Fact]
    public void Mutacao_webview2_executando_bootstrapper_e_detectada()
    {
        var mutado = Iss() + "\nprocedure Instalar;\nbegin\n  ShellExec('open', 'MicrosoftEdgeWebview2Setup.exe', '', '', SW_SHOW, ewNoWait, C);\nend;\n";

        Assert.Contains(Violacoes(mutado), v => v.Contains("executa", StringComparison.Ordinal));
    }

    [Fact]
    public void Versao_e_pasta_vem_de_parametro_do_compilador_e_o_AppId_e_um_guid_fixo()
    {
        var iss = Iss();

        Assert.Contains("#ifndef Versao", iss, StringComparison.Ordinal);
        Assert.Contains("#ifndef PastaPublicada", iss, StringComparison.Ordinal);
        Assert.Matches(@"(?m)^AppId=\{\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}\r?$", iss);
        Assert.Contains("99F5BE89-CFD4-4499-8D28-99176C256636", iss, StringComparison.Ordinal);
    }

    /// <summary>Todas as regras; devolve uma frase por violacao (vazio = tudo certo).</summary>
    internal static List<string> Violacoes(string iss)
    {
        var v = new List<string>();
        var semComentarios = SemComentarios(iss);

        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^PrivilegesRequired=lowest\s*$"), "faltou PrivilegesRequired=lowest (instalacao por usuario)");
        Exigir(v, !Regex.IsMatch(semComentarios, @"(?im)^PrivilegesRequiredOverridesAllowed\s*="), "PrivilegesRequiredOverridesAllowed permitiria elevar para administrador");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^DefaultDirName=\{localappdata\}\\Programs\\ALEXANDRIA\s*$"), "DefaultDirName deve ser {localappdata}\\Programs\\ALEXANDRIA");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^DisableProgramGroupPage=yes\s*$"), "faltou DisableProgramGroupPage=yes");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^ArchitecturesAllowed=x64compatible\s*$"), "faltou ArchitecturesAllowed=x64compatible");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^AppName=ALEXANDRIA\s*$"), "AppName deve ser ALEXANDRIA");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^AppId=\{\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}\s*$"), "faltou AppId fixo (GUID)");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^UninstallDisplayIcon=\{app\}\\Alexandria\.exe\s*$"), "faltou UninstallDisplayIcon");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^CloseApplications=yes\s*$"), "faltou CloseApplications=yes");

        // Marca do farol (G6): icone do Setup, imagens do assistente (1x e 2x) e fundo noite; PNG exige Inno 6.5.2 ou mais novo.
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^SetupIconFile=\{#IconeDoApp\}\s*$"), "faltou SetupIconFile={#IconeDoApp}");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^#define IconeDoApp SourcePath \+ ""\.\.\\src\\Alexandria\.Desktop\\Alexandria\.ico""\s*$"), "IconeDoApp deve apontar, a partir do .iss, para src\\Alexandria.Desktop\\Alexandria.ico");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^WizardImageFile=\{#PastaDaMarca\}inno-assistente-grande-164x314\.png,\{#PastaDaMarca\}inno-assistente-grande-328x628\.png\s*$"), "faltou WizardImageFile com 164x314 e 328x628");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^WizardSmallImageFile=\{#PastaDaMarca\}inno-assistente-pequena-58\.png,\{#PastaDaMarca\}inno-assistente-pequena-116\.png\s*$"), "faltou WizardSmallImageFile com 58 e 116");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^WizardImageBackColor=#0E1726\s*$"), "faltou WizardImageBackColor=#0E1726 (azul-noite)");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^#if Ver < 0x06050200\s*$"), "faltou a guarda de Inno Setup 6.5.2 ou mais novo (PNG no assistente)");

        // Versao e pasta: sempre por /D, nunca fixas.
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^AppVersion=\{#Versao\}\s*$"), "a versao deve vir de /DVersao (AppVersion={#Versao}), sem valor fixo");
        Exigir(v, !Regex.IsMatch(semComentarios, @"(?m)^(AppVersion|VersionInfo\w*|OutputBaseFilename)=.*\d+\.\d+\.\d+"), "ha numero de versao fixo no script (a versao vem de /DVersao)");
        Exigir(v, semComentarios.Contains("{#PastaPublicada}", StringComparison.Ordinal), "a origem dos arquivos deve vir de /DPastaPublicada");

        // Nada de caminho absoluto da maquina.
        Exigir(v, !Regex.IsMatch(semComentarios, @"(?i)\b[A-Z]:\\"), "caminho absoluto (letra de unidade) no script");
        Exigir(v, !Regex.IsMatch(semComentarios, @"(?i)\\Users\\|\\Documents\\|\\Dev\\Projetos"), "caminho absoluto da maquina no script");

        // Nada de escrita em area de maquina.
        foreach (var proibido in new[] { "{pf}", "{pf32}", "{pf64}", "{commonpf", "{autopf", "{commonappdata}", "{commondesktop}", "{commonprograms}", "{commonstartmenu}", "{cf}", "{cf32}", "{cf64}", "{sys}", "{win}", "{syswow64}" })
        {
            Exigir(v, !semComentarios.Contains(proibido, StringComparison.OrdinalIgnoreCase), $"usa {proibido}, area de maquina (so por usuario)");
        }

        Exigir(v, !Regex.IsMatch(semComentarios, @"(?im)^\s*Root:\s*HKLM"), "[Registry] escrevendo em HKLM");
        Exigir(v, !Regex.IsMatch(semComentarios, @"(?i)RegWriteStringValue\s*\(\s*HKLM|RegWriteDWordValue\s*\(\s*HKLM|RegDeleteKeyIncludingSubkeys\s*\(\s*HKLM|RegDeleteValue\s*\(\s*HKLM"), "codigo escrevendo em HKLM");

        // Atalhos: Menu Iniciar por usuario; Area de Trabalho opcional e desmarcada.
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^Name:\s*""\{userprograms\}\\ALEXANDRIA"";\s*Filename:\s*""\{app\}\\Alexandria\.exe"""), "faltou o atalho do Menu Iniciar por usuario");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^Name:\s*""atalhodesktop"".*Flags:\s*unchecked"), "a tarefa do atalho de Area de Trabalho deve ser unchecked");
        Exigir(v, Regex.IsMatch(semComentarios, @"(?m)^Name:\s*""\{userdesktop\}\\ALEXANDRIA"".*Tasks:\s*atalhodesktop"), "o atalho de Area de Trabalho deve depender da tarefa opcional");

        // Avisos de terceiros no pacote e limpeza so dentro de {app}.
        Exigir(v, Regex.IsMatch(semComentarios, @"Source:\s*""\{#PastaPublicada\}\\THIRD-PARTY-NOTICES\.txt"""), "THIRD-PARTY-NOTICES.txt nao esta no instalador");
        foreach (Match m in Regex.Matches(semComentarios, @"(?m)^Type:\s*\w+;\s*Name:\s*""([^""]+)"""))
        {
            Exigir(v, m.Groups[1].Value.StartsWith("{app}\\", StringComparison.Ordinal), $"[InstallDelete] fora de {{app}}: {m.Groups[1].Value}");
        }

        // Sem download e sem execucao de nada da internet.
        Exigir(v, !Regex.IsMatch(semComentarios, @"(?i)DownloadTemporaryFile|CreateDownloadPage|TDownloadWizardPage|DownloadFile|ITD_|\bidp\w*|InetGet|URLDownload|WinHttp|MSXML2"), "o script faz download (o instalador nao baixa nada)");
        Exigir(v, !Regex.IsMatch(semComentarios, @"(?i)\b(Exec|ExecAsOriginalUser|ShellExec|ShellExecuteAs)\s*\("), "o codigo executa programas (o instalador nao executa bootstrapper nem nada externo)");
        var enderecos = Regex.Matches(semComentarios, @"https?://[^\s'""]+").Select(m => m.Value).Distinct().ToList();
        Exigir(v, enderecos.All(e => e == "https://developer.microsoft.com/microsoft-edge/webview2/"), "endereco inesperado no script: " + string.Join(", ", enderecos.Where(e => e != "https://developer.microsoft.com/microsoft-edge/webview2/")));
        Exigir(v, enderecos.Count == 1, "falta o endereco oficial do WebView2 na mensagem de pre-requisito");

        // WebView2: deteccao por pv em HKLM (WOW6432Node) e HKCU, 0.0.0.0 = ausente, so informa.
        Exigir(v, semComentarios.Contains("{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}", StringComparison.Ordinal), "faltou o GUID do WebView2 Runtime");
        Exigir(v, semComentarios.Contains(@"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\", StringComparison.Ordinal), "faltou a chave HKLM\\...\\WOW6432Node\\...\\EdgeUpdate\\Clients");
        Exigir(v, semComentarios.Contains(@"Software\Microsoft\EdgeUpdate\Clients\", StringComparison.Ordinal) && Regex.IsMatch(semComentarios, @"RegQueryStringValue\s*\(\s*HKCU"), "faltou a deteccao no HKCU");
        Exigir(v, semComentarios.Contains("'pv'", StringComparison.Ordinal) && semComentarios.Contains("'0.0.0.0'", StringComparison.Ordinal), "faltou tratar pv ausente/0.0.0.0");
        Exigir(v, Regex.IsMatch(semComentarios, @"function\s+InitializeSetup[\s\S]*?WebView2Instalado\(\)[\s\S]*?MB_OK"), "InitializeSetup deve so informar (MB_OK) quando o WebView2 falta");

        // Desinstalacao: dados so se apagam depois de um Sim explicito; o padrao e Nao; silencioso nunca apaga.
        var apagadas = Regex.Matches(semComentarios, @"\bDelTree\s*\(").Count;
        Exigir(v, apagadas == 1, $"esperava exatamente 1 DelTree (em ApagarDadosDoUsuario), achei {apagadas}");
        var chamadas = Regex.Matches(semComentarios, @"\bApagarDadosDoUsuario\s*\(\s*PastaDeDados");
        Exigir(v, chamadas.Count == 1, "ApagarDadosDoUsuario deve ser chamado uma unica vez");
        Exigir(v, Regex.IsMatch(semComentarios, @"=\s*IDYES\s+then\s+ApagarDadosDoUsuario\s*\("), "os dados so podem ser apagados depois de IDYES (a chamada deve estar sob '= IDYES then')");
        Exigir(v, !Regex.IsMatch(semComentarios, @"(?i)\bDelTree\s*\([^;]*\{app\}"), "DelTree nao deve tocar na pasta do programa fora do desinstalador do Inno");
        Exigir(v, Regex.IsMatch(semComentarios, @"MB_YESNO\s+or\s+MB_DEFBUTTON2\s*,\s*IDNO\s*\)"), "a pergunta de apagar dados deve ter padrao Nao (MB_YESNO or MB_DEFBUTTON2, IDNO)");
        Exigir(v, Regex.IsMatch(semComentarios, @"not\s+UninstallSilent\(\)"), "desinstalacao silenciosa nunca deve apagar dados");
        Exigir(v, semComentarios.Contains("NÃO pode ser desfeito", StringComparison.Ordinal) && semComentarios.Contains("PastaDeDados + #13#10", StringComparison.Ordinal), "a pergunta deve dizer que e irreversivel e mostrar o caminho");
        Exigir(v, Regex.IsMatch(semComentarios, @"ExpandConstant\('\{localappdata\}\\ALEXANDRIA'\)"), "a pasta de dados deve ser {localappdata}\\ALEXANDRIA");
        return v;
    }

    private static void Exigir(List<string> violacoes, bool condicao, string mensagem)
    {
        if (!condicao)
        {
            violacoes.Add(mensagem);
        }
    }

    /// <summary>Tira linhas de comentario do .iss (';' no inicio e '//' no inicio, inclusive no codigo) e o BOM.</summary>
    private static string SemComentarios(string iss) =>
        string.Join("\n", iss.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Where(l => !l.TrimStart().StartsWith(';') && !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
}
