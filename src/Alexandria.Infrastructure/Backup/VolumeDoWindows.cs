using System.Runtime.InteropServices;
using System.Text;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Identifica o VOLUME de um caminho (ARCHITECTURE 5.5: a area de restauracao tem de estar no mesmo volume de <c>dados\</c> para a troca
/// ser uma renomeacao). Usa o nome de volume do Windows (<c>\\?\Volume{guid}\</c>), que distingue ate uma pasta montada de outro disco
/// dentro da mesma letra; se o Windows nao responder, cai para a raiz do caminho. Funciona para caminho que ainda nao existe (sobe ate
/// o primeiro ancestral existente). Nunca grava nada.
/// </summary>
internal static class VolumeDoWindows
{
    public static string? Identificar(string caminho)
    {
        string cheio;
        try
        {
            cheio = Path.GetFullPath(caminho);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException or IOException)
        {
            return null;
        }

        string? existente = cheio;
        while (existente is not null && !Directory.Exists(existente) && !File.Exists(existente))
        {
            existente = Path.GetDirectoryName(existente);
        }

        var raiz = Path.GetPathRoot(cheio)?.ToUpperInvariant();
        if (existente is null || !OperatingSystem.IsWindows())
        {
            return raiz;
        }

        try
        {
            var pontoDeMontagem = new StringBuilder(1024);
            if (!GetVolumePathNameW(existente, pontoDeMontagem, pontoDeMontagem.Capacity))
            {
                return raiz;
            }

            var nomeDoVolume = new StringBuilder(128);
            return GetVolumeNameForVolumeMountPointW(pontoDeMontagem.ToString(), nomeDoVolume, nomeDoVolume.Capacity)
                ? nomeDoVolume.ToString().ToUpperInvariant()
                : pontoDeMontagem.ToString().ToUpperInvariant();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return raiz;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumePathNameW(string nomeDoArquivo, StringBuilder pontoDeMontagem, int tamanho);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeNameForVolumeMountPointW(string pontoDeMontagem, StringBuilder nomeDoVolume, int tamanho);
}
