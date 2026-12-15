using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>Referencia dos PDFs (caminho, tamanho, SHA-256 e a data registrada na importacao), lida em conexao propria sem transacao (E7-5).</summary>
public sealed class ConsultasDeReferenciaDosArquivos : IConsultasDeReferenciaDosArquivos
{
    private const string Colunas =
        "SELECT f.book_id AS Id, f.rel_path AS ArquivoRelativo, f.size_bytes AS TamanhoBytes, f.sha256 AS Hash, f.file_mtime_utc AS ModificadoEm FROM book_file f";

    private readonly FabricaDeConexaoSqlite _fabrica;

    public ConsultasDeReferenciaDosArquivos(FabricaDeConexaoSqlite fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        _fabrica = fabrica;
    }

    public async Task<ReferenciaDoArquivo?> ObterAsync(LivroId id, CancellationToken ct)
    {
        try
        {
            using var conexao = _fabrica.Abrir();
            var linha = await conexao.QueryFirstOrDefaultAsync<Linha>(new CommandDefinition(
                Colunas + " WHERE f.book_id = @id", new { id = id.Valor.ToString("D") }, cancellationToken: ct)).ConfigureAwait(false);
            return linha?.Converter();
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<IReadOnlyList<ReferenciaDoArquivo>> ListarAsync(CancellationToken ct)
    {
        try
        {
            using var conexao = _fabrica.Abrir();
            var linhas = await conexao.QueryAsync<Linha>(new CommandDefinition(Colunas, cancellationToken: ct)).ConfigureAwait(false);
            return linhas.Select(l => l.Converter()).ToList();
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    private static FalhaDePersistenciaException Falha(SqliteException e) =>
        new($"O banco recusou a leitura (codigo SQLite {e.SqliteErrorCode}).", e);

    private sealed class Linha
    {
        public string Id { get; set; } = "";
        public string ArquivoRelativo { get; set; } = "";
        public long TamanhoBytes { get; set; }
        public string Hash { get; set; } = "";
        public string ModificadoEm { get; set; } = "";

        public ReferenciaDoArquivo Converter() =>
            new(new LivroId(Guid.Parse(Id)), ArquivoRelativo, TamanhoBytes, new HashSha256(Hash), TempoNoBanco.Ler(ModificadoEm));
    }
}
