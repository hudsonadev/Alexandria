using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// <c>note</c> (DATA-MODEL 2.6), mapeamento explicito como em <see cref="RepositorioDeDestaques"/>. A ligacao com o destaque (mesmo livro e
/// mesma pagina, no maximo uma nota por destaque) e imposta pelo proprio banco (gatilhos <c>trg_note_link_*</c> e o indice
/// <c>ux_note_highlight</c>): quem a viola recebe <see cref="FalhaDePersistenciaException"/>. A conexao pertence a quem a criou. O corpo
/// nunca vai para mensagem de erro nem para log.
/// </summary>
internal sealed class RepositorioDeNotas : IRepositorioNotas
{
    private const string Colunas =
        "n.id AS Id, n.page AS Pagina, n.highlight_id AS DestaqueId, n.body AS Corpo, n.created_at AS CriadoEm, n.updated_at AS AtualizadoEm, h.quote AS Citacao";

    private const string De = "FROM note n LEFT JOIN highlight h ON h.id = n.highlight_id";

    private readonly SqliteConnection _conexao;

    public RepositorioDeNotas(SqliteConnection conexao) => _conexao = conexao;

    public async Task<IReadOnlyList<NotaDoLivro>> ListarAsync(LivroId id, CancellationToken ct)
    {
        try
        {
            // Ordem estavel e total: pagina, instante, id (UUID v7 e ordenavel no tempo).
            var linhas = await _conexao.QueryAsync<LinhaDeNota>(new CommandDefinition(
                $"SELECT {Colunas} {De} WHERE n.book_id = @livro ORDER BY n.page, n.created_at, n.id",
                new { livro = Texto(id) }, cancellationToken: ct)).ConfigureAwait(false);
            var lista = new List<NotaDoLivro>();
            foreach (var linha in linhas)
            {
                if (linha.ParaNota(id) is { } nota)
                {
                    lista.Add(nota);
                }
            }

            return lista;
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task InserirAsync(Anotacao nota, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(nota);
        try
        {
            await _conexao.ExecuteAsync(new CommandDefinition(
                "INSERT INTO note (id, book_id, page, highlight_id, body, created_at, updated_at) VALUES (@id, @livro, @pagina, @destaque, @corpo, @criado, @atualizado)",
                new
                {
                    id = Texto(nota.Id),
                    livro = Texto(nota.LivroId),
                    pagina = nota.Pagina.Valor,
                    destaque = nota.DestaqueId is { } d ? Texto(d) : null,
                    corpo = nota.Texto,
                    criado = Instante(nota.CriadoEm),
                    atualizado = Instante(nota.AtualizadaEm),
                },
                cancellationToken: ct)).ConfigureAwait(false);
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<NotaDoLivro?> ObterAsync(LivroId livro, Guid notaId, CancellationToken ct) =>
        await UmaAsync("n.id = @chave AND n.book_id = @livro", livro, Texto(notaId), ct).ConfigureAwait(false);

    public async Task<NotaDoLivro?> ObterDoDestaqueAsync(LivroId livro, Guid destaqueId, CancellationToken ct) =>
        await UmaAsync("n.highlight_id = @chave AND n.book_id = @livro", livro, Texto(destaqueId), ct).ConfigureAwait(false);

    public async Task<int> ContarAsync(LivroId livro, CancellationToken ct)
    {
        try
        {
            return await _conexao.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT count(*) FROM note WHERE book_id = @livro", new { livro = Texto(livro) }, cancellationToken: ct)).ConfigureAwait(false);
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<bool> AtualizarCorpoAsync(LivroId livro, Guid notaId, string corpo, DateTimeOffset agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(corpo);
        try
        {
            // updated_at nunca fica antes de created_at (o relogio pode ter voltado); o texto ISO-8601 em UTC ordena como o instante.
            var alteradas = await _conexao.ExecuteAsync(new CommandDefinition(
                "UPDATE note SET body = @corpo, updated_at = max(@agora, created_at) WHERE id = @id AND book_id = @livro",
                new { corpo, agora = Instante(agora), id = Texto(notaId), livro = Texto(livro) }, cancellationToken: ct)).ConfigureAwait(false);
            return alteradas > 0;
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<bool> ExcluirAsync(LivroId livro, Guid notaId, CancellationToken ct)
    {
        try
        {
            var removidas = await _conexao.ExecuteAsync(new CommandDefinition(
                "DELETE FROM note WHERE id = @id AND book_id = @livro",
                new { id = Texto(notaId), livro = Texto(livro) }, cancellationToken: ct)).ConfigureAwait(false);
            return removidas > 0;
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    private async Task<NotaDoLivro?> UmaAsync(string filtro, LivroId livro, string chave, CancellationToken ct)
    {
        try
        {
            var linha = await _conexao.QuerySingleOrDefaultAsync<LinhaDeNota>(new CommandDefinition(
                $"SELECT {Colunas} {De} WHERE {filtro}", new { chave, livro = Texto(livro) }, cancellationToken: ct)).ConfigureAwait(false);
            return linha?.ParaNota(livro);
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    private static string Instante(DateTimeOffset instante) =>
        TempoNoBanco.Formatar(instante.AddTicks(-(instante.Ticks % TimeSpan.TicksPerMillisecond)));

    private static string Texto(LivroId id) => id.Valor.ToString("D");

    private static string Texto(Guid id) => id.ToString("D");

    private static FalhaDePersistenciaException Falha(SqliteException e) =>
        new($"O banco recusou a operacao (codigo SQLite {e.SqliteErrorCode}).", e);

    private sealed class LinhaDeNota
    {
        public string Id { get; set; } = "";
        public int Pagina { get; set; }
        public string? DestaqueId { get; set; }
        public string Corpo { get; set; } = "";
        public string CriadoEm { get; set; } = "";
        public string AtualizadoEm { get; set; } = "";
        public string? Citacao { get; set; }

        public NotaDoLivro? ParaNota(LivroId livro)
        {
            if (Pagina < 1)
            {
                return null;
            }

            try
            {
                var criado = TempoNoBanco.Ler(CriadoEm);
                var atualizado = TempoNoBanco.Ler(AtualizadoEm);
                var anotacao = new Anotacao(
                    Guid.Parse(Id), livro, new NumeroPagina(Pagina), DestaqueId is null ? null : Guid.Parse(DestaqueId), Corpo, criado, atualizado < criado ? criado : atualizado);
                return new NotaDoLivro(anotacao, Citacao);
            }
            catch (Exception e) when (e is FormatException or ArgumentException)
            {
                return null; // dado ruim: a linha e pulada
            }
        }
    }
}

/// <summary>Leitura de notas em conexao propria por chamada (o WAL permite ler durante uma escrita).</summary>
public sealed class ConsultasDeNotas : IConsultasDeNotas
{
    private readonly FabricaDeConexaoSqlite _fabrica;

    public ConsultasDeNotas(FabricaDeConexaoSqlite fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        _fabrica = fabrica;
    }

    public async Task<IReadOnlyList<NotaDoLivro>> ListarAsync(LivroId id, CancellationToken ct)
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
            return await new RepositorioDeNotas(conexao).ListarAsync(id, ct).ConfigureAwait(false);
        }
    }
}
