namespace Alexandria.Application.Backup;

/// <summary>O ultimo backup que terminou com sucesso, guardado no config.json (fora do banco). So o NOME do arquivo, nunca o caminho.</summary>
/// <param name="Em">Quando o backup foi criado (UTC).</param>
/// <param name="NomeDoArquivo">Nome do arquivo <c>.alexandria-backup</c>.</param>
/// <param name="Livros">Quantos livros ele tinha.</param>
/// <param name="TemAviso">Concluiu com aviso (PDF ausente ou divergente).</param>
public sealed record UltimoBackup(DateTimeOffset Em, string NomeDoArquivo, int Livros, bool TemAviso);
