using System.Runtime.InteropServices;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Armazenamento;

/// <summary>
/// Lixeira via SHFileOperationW (shell32, sem pacote). FOF_ALLOWUNDO manda para a Lixeira; FOF_WANTNUKEWARNING
/// faz o Windows perguntar quando nao puder reciclar (em vez de apagar em silencio). Caminho acima de MAX_PATH e
/// recusado antes da chamada porque, nesse caso, o shell pode apagar em definitivo.
/// </summary>
public sealed class LixeiraDoWindows : ILixeira
{
    private const int MaxPath = 260;
    private const uint FoDelete = 0x3;
    private const ushort FofSilent = 0x4;
    private const ushort FofNoConfirmation = 0x10;
    private const ushort FofAllowUndo = 0x40;
    private const ushort FofNoErrorUi = 0x400;
    private const ushort FofWantNukeWarning = 0x4000;

    public Resultado EnviarParaLixeira(string caminhoAbsoluto)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoAbsoluto);
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
        {
            return Indisponivel("A Lixeira do Windows nao esta disponivel neste ambiente.");
        }

        if (caminhoAbsoluto.Length >= MaxPath || caminhoAbsoluto.Contains('\0'))
        {
            return Indisponivel("O caminho do arquivo e longo demais para a Lixeira do Windows.");
        }

        var origem = Marshal.StringToHGlobalUni(caminhoAbsoluto + "\0\0");
        try
        {
            var operacao = new ShFileOpStruct
            {
                wFunc = FoDelete,
                pFrom = origem,
                fFlags = FofAllowUndo | FofSilent | FofNoConfirmation | FofNoErrorUi | FofWantNukeWarning,
            };
            var codigo = SHFileOperationW(ref operacao);
            return codigo == 0 && operacao.fAnyOperationsAborted == 0
                ? Resultado.Ok()
                : Indisponivel("O Windows nao enviou o arquivo para a Lixeira.");
        }
        finally
        {
            Marshal.FreeHGlobal(origem);
        }
    }

    private static Resultado Indisponivel(string mensagem) =>
        Resultado.Falha(new Erro(CodigosDeErro.Armazenamento.LixeiraIndisponivel, mensagem));

    // Layout de 64 bits (alinhamento natural); por isso so roda em processo x64.
    [StructLayout(LayoutKind.Sequential)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        public IntPtr pFrom;
        public IntPtr pTo;
        public ushort fFlags;
        public int fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public IntPtr lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHFileOperationW(ref ShFileOpStruct operacao);
}
