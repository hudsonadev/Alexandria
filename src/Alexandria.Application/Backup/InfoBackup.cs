namespace Alexandria.Application.Backup;

/// <summary>Contagens de conteudo do backup (alimentam a tela de restauracao sem abrir o banco do pacote).</summary>
public sealed record ContagensDoBackup(int Livros, int Marcadores, int Destaques, int Notas);

/// <summary>
/// O que o backup contem. <see cref="Ausentes"/> lista (caminho relativo a dados\) os PDFs que o banco conhece e que nao estavam no disco
/// (ou nao puderam ser localizados com seguranca): e o aviso da decisao D3. <see cref="Divergentes"/> lista os PDFs que entraram, mas
/// cujo SHA-256 lido do disco difere do gravado no banco (DATA-MODEL 6.2).
/// <see cref="ContagensAtuais"/> e <see cref="VersaoDoEsquemaDoApp"/> so vem preenchidos pela inspecao de um backup (E6-3, tela
/// "atual x backup"); no resultado de <see cref="ICriarBackup"/> ficam nulos.
/// </summary>
public sealed record InfoBackup(
    string CaminhoDoArquivo,
    long TamanhoEmBytes,
    DateTimeOffset CriadoEm,
    int VersaoDoFormato,
    string VersaoDoApp,
    int VersaoDoEsquema,
    ContagensDoBackup Contagens,
    int PdfsNoPacote,
    IReadOnlyList<string> Ausentes,
    IReadOnlyList<string> Divergentes,
    ContagensDoBackup? ContagensAtuais = null,
    int? VersaoDoEsquemaDoApp = null)
{
    public string NomeDoArquivo => Path.GetFileName(CaminhoDoArquivo);

    /// <summary>Concluiu, mas algum PDF ficou de fora (aviso para a tela).</summary>
    public bool TemAviso => Ausentes.Count > 0 || Divergentes.Count > 0;

    /// <summary>O esquema do backup e mais antigo que o do aplicativo: a restauracao o migra, so na copia preparada (DATA-MODEL 6.4).</summary>
    public bool ExigeMigracao => VersaoDoEsquemaDoApp is { } versaoDoApp && VersaoDoEsquema < versaoDoApp;
}
