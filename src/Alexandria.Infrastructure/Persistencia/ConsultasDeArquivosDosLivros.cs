using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>Cadastro de arquivos (titulo e caminho relativo de cada PDF), lido em conexao propria sem transacao (E6-5).</summary>
public sealed class ConsultasDeArquivosDosLivros : IConsultasDeArquivosDosLivros
{
    private readonly FabricaDeConexaoSqlite _fabrica;

    public ConsultasDeArquivosDosLivros(FabricaDeConexaoSqlite fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        _fabrica = fabrica;
    }

    public async Task<IReadOnlyList<ArquivoDoLivro>> ListarAsync(CancellationToken ct)
    {
        try
        {
            using var conexao = _fabrica.Abrir();
            var linhas = await conexao.QueryAsync<Linha>(new CommandDefinition(
                "SELECT b.id AS Id, b.title AS Titulo, f.rel_path AS ArquivoRelativo FROM book b JOIN book_file f ON f.book_id = b.id " +
                "ORDER BY b.title_sort, b.id", cancellationToken: ct)).ConfigureAwait(false);
            return linhas.Select(l => new ArquivoDoLivro(new LivroId(Guid.Parse(l.Id)), l.Titulo, l.ArquivoRelativo)).ToList();
        }
        catch (SqliteException e)
        {
            throw new FalhaDePersistenciaException($"O banco recusou a leitura (codigo SQLite {e.SqliteErrorCode}).", e);
        }
    }

    private sealed class Linha
    {
        public string Id { get; set; } = "";
        public string Titulo { get; set; } = "";
        public string ArquivoRelativo { get; set; } = "";
    }
}
