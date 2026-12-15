using Alexandria.Domain;

namespace Alexandria.Application.Persistencia;

/// <summary>
/// O que o banco registrou do PDF de um livro na importacao (<c>book_file</c>): caminho relativo, tamanho, SHA-256 e a data
/// <c>file_mtime_utc</c>. ATENCAO: a importacao grava em <c>file_mtime_utc</c> o INSTANTE DA IMPORTACAO (nao a data de modificacao do
/// arquivo, que e a da copia e vem antes, e que um backup restaurado pode trocar). Por isso a data so serve como "marca" para decidir se vale
/// calcular o hash (ver <c>ConferirArquivoDoLivro</c>), nunca como prova de que o arquivo mudou.
/// </summary>
public sealed record ReferenciaDoArquivo(LivroId Id, string ArquivoRelativo, long TamanhoBytes, HashSha256 Hash, DateTimeOffset ModificadoEmUtc);

/// <summary>Leitura da referencia dos arquivos (E7-5). Conexao propria de leitura (WAL); falha esperada lanca <see cref="FalhaDePersistenciaException"/>.</summary>
public interface IConsultasDeReferenciaDosArquivos
{
    /// <summary>A referencia do livro ou nulo se ele nao existe.</summary>
    Task<ReferenciaDoArquivo?> ObterAsync(LivroId id, CancellationToken ct);

    /// <summary>A referencia de todos os livros (a Estante e a limpeza de entradas orfas usam o conjunto completo).</summary>
    Task<IReadOnlyList<ReferenciaDoArquivo>> ListarAsync(CancellationToken ct);
}
