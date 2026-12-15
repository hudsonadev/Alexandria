using Alexandria.Application.Catalogo;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>Leituras em conexao propria por chamada (o WAL permite ler durante uma escrita), sem transacao.</summary>
public sealed class ConsultasDeLivros : IConsultasDeLivros
{
    private readonly FabricaDeConexaoSqlite _fabrica;

    public ConsultasDeLivros(FabricaDeConexaoSqlite fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        _fabrica = fabrica;
    }

    public Task<Livro?> ObterAsync(LivroId id, CancellationToken ct) => Ler(r => r.ObterAsync(id, ct));

    public Task<Livro?> ObterPorHashAsync(HashSha256 hash, CancellationToken ct) => Ler(r => r.ObterPorHashAsync(hash, ct));

    public Task<IReadOnlyList<Livro>> ListarAsync(CancellationToken ct) => Ler(r => r.ListarAsync(ct));

    public Task<int> ContarAsync(CancellationToken ct) => Ler(r => r.ContarAsync(ct));

    public Task<IReadOnlyList<LivroResumo>> ListarResumosAsync(ConsultaLivros consulta, CancellationToken ct) =>
        Ler(r => r.ListarResumosAsync(consulta, ct));

    public Task<int> ContarCorrespondentesAsync(string? texto, CancellationToken ct) => Ler(r => r.ContarCorrespondentesAsync(texto, ct));

    public Task<LivroResumo?> ObterUltimoLidoAsync(CancellationToken ct) => Ler(r => r.ObterUltimoLidoAsync(ct));

    public Task<ContagemRemocao> ContarDependentesAsync(LivroId id, CancellationToken ct) => Ler(r => r.ContarDependentesAsync(id, ct));

    private async Task<T> Ler<T>(Func<RepositorioDeLivros, Task<T>> consulta)
    {
        SqliteConnection conexao;
        try
        {
            conexao = _fabrica.Abrir();
        }
        catch (SqliteException e)
        {
            throw new FalhaDePersistenciaException($"O banco nao abriu para leitura (codigo SQLite {e.SqliteErrorCode}).", e);
        }

        using (conexao)
        {
            return await consulta(new RepositorioDeLivros(conexao)).ConfigureAwait(false);
        }
    }
}
