using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Renomeacoes e gravacoes duraveis da restauracao (ARCHITECTURE 5.5). Usa <c>MoveFileExW</c> com <c>MOVEFILE_WRITE_THROUGH</c> (a chamada so
/// volta depois de a troca de nome estar no disco) e SEM <c>MOVEFILE_COPY_ALLOWED</c>: se origem e destino estiverem em volumes diferentes
/// a chamada FALHA em vez de virar copia e exclusao (que nao e atomica). Pasta nao substitui pasta existente; so o diario substitui o
/// diario. Nunca devolve mensagem com caminho: as excecoes saem com texto fixo e o HResult do Windows.
/// </summary>
internal static class MovedorAtomico
{
    private const uint ReplaceExisting = 0x1;
    private const uint WriteThrough = 0x8;

    /// <summary>Renomeia uma pasta para um nome que NAO existe.</summary>
    public static void MoverPasta(string origem, string destino)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.Move(origem, destino);
            return;
        }

        Mover(origem, destino, WriteThrough);
    }

    /// <summary>Renomeia um arquivo por cima de outro (o diario novo substitui o antigo de uma vez).</summary>
    public static void SubstituirArquivo(string origem, string destino)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.Move(origem, destino, overwrite: true);
            return;
        }

        Mover(origem, destino, ReplaceExisting | WriteThrough);
    }

    /// <summary>Melhor esforco: pede ao Windows para gravar no disco a pasta (o nome recem-trocado). Falha em silencio (nem todo volume deixa).</summary>
    public static void SincronizarPasta(string pasta)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            using var alca = CreateFileW(pasta, 0x40000000 /* GENERIC_WRITE */, 7 /* leitura, escrita e exclusao */, IntPtr.Zero, 3 /* OPEN_EXISTING */, 0x02000000 /* BACKUP_SEMANTICS */, IntPtr.Zero);
            if (!alca.IsInvalid)
            {
                _ = FlushFileBuffers(alca);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or IOException or UnauthorizedAccessException)
        {
            // Opcional: o rename ja foi gravado com write-through.
        }
    }

    private static void Mover(string origem, string destino, uint opcoes)
    {
        if (MoveFileExW(origem, destino, opcoes))
        {
            return;
        }

        var erro = Marshal.GetLastPInvokeError();
        var hresult = unchecked((int)(0x80070000u | (uint)erro));
        throw erro switch
        {
            5 => new UnauthorizedAccessException("O Windows negou a renomeacao.", new Win32Exception(erro)),
            2 or 3 => new DirectoryNotFoundException("A pasta a renomear nao existe."),
            _ => new IOException("Falha ao renomear.", hresult),
        };
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileExW(string origem, string destino, uint opcoes);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFileW(string nome, uint acesso, uint compartilhamento, IntPtr seguranca, uint disposicao, uint atributos, IntPtr modelo);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlushFileBuffers(SafeFileHandle alca);
}
