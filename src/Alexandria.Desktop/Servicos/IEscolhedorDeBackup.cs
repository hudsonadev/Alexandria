using Microsoft.Win32;

namespace Alexandria.Desktop.Servicos;

/// <summary>
/// Os dois seletores do Windows do backup (E6-5): a pasta onde guardar e o arquivo a restaurar. Atras de interface para os testes nunca abrirem
/// um seletor de verdade (o fake devolve o que o teste manda).
/// </summary>
public interface IEscolhedorDeBackup
{
    /// <summary>Caminho da pasta escolhida, ou nulo se a pessoa cancelou. <paramref name="pastaInicial"/>: a lembrada (senao Documentos).</summary>
    string? EscolherPasta(string? pastaInicial);

    /// <summary>Caminho do arquivo de backup escolhido, ou nulo se cancelou. <paramref name="pastaInicial"/>: a pasta lembrada (senao Documentos).</summary>
    string? EscolherArquivoDeBackup(string? pastaInicial);
}

/// <summary>Os seletores reais: <see cref="OpenFolderDialog"/> e <see cref="OpenFileDialog"/> do WPF (aparencia e teclado do proprio Windows).</summary>
public sealed class EscolhedorDeBackupWpf : IEscolhedorDeBackup
{
    public string? EscolherPasta(string? pastaInicial)
    {
        var dialogo = new OpenFolderDialog
        {
            Title = Backup.TextosDeBackup.TituloDoSeletorDePasta,
            InitialDirectory = PastaInicial(pastaInicial),
            Multiselect = false,
        };
        return dialogo.ShowDialog() == true ? dialogo.FolderName : null;
    }

    public string? EscolherArquivoDeBackup(string? pastaInicial)
    {
        var dialogo = new OpenFileDialog
        {
            Title = Backup.TextosDeBackup.TituloDoSeletorDeArquivo,
            Filter = Backup.TextosDeBackup.FiltroDoSeletorDeArquivo,
            FilterIndex = 1,
            Multiselect = false,
            CheckFileExists = true,
            InitialDirectory = PastaInicial(pastaInicial),
        };
        return dialogo.ShowDialog() == true ? dialogo.FileName : null;
    }

    private static string PastaInicial(string? lembrada) =>
        !string.IsNullOrWhiteSpace(lembrada) && Directory.Exists(lembrada)
            ? lembrada
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
}
