using System.Diagnostics;
using Microsoft.Win32;

namespace Alexandria.Desktop.Servicos;

public sealed class SeletorDeArquivosWpf : ISeletorDeArquivos
{
    public IReadOnlyList<string>? EscolherPdfs()
    {
        var dialogo = new OpenFileDialog
        {
            Title = "Importar PDF",
            Filter = "Arquivos PDF (*.pdf)|*.pdf",
            Multiselect = true,
            CheckFileExists = true,
        };
        return dialogo.ShowDialog() == true ? dialogo.FileNames : null;
    }
}

public sealed class ExploradorDeArquivosWpf : IExploradorDeArquivos
{
    public void MostrarNaPasta(string caminho)
    {
        try
        {
            if (File.Exists(caminho) || Directory.Exists(caminho))
            {
                // Argumento unico entre aspas: o Explorer aceita nomes com virgula e espaco.
                Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"/select,\"{caminho}\"", UseShellExecute = false });
            }
            else if (Path.GetDirectoryName(caminho) is { Length: > 0 } pasta && Directory.Exists(pasta))
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"\"{pasta}\"", UseShellExecute = false });
            }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            // Sem o Explorer nao ha o que fazer; o dialogo segue com o botao OK.
        }
    }

    public bool AbrirPasta(string pasta)
    {
        try
        {
            Directory.CreateDirectory(pasta);
            Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = $"\"{pasta}\"", UseShellExecute = false });
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException
            or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    public long? TamanhoDoArquivo(string caminho)
    {
        try
        {
            var info = new FileInfo(caminho);
            return info.Exists ? info.Length : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
