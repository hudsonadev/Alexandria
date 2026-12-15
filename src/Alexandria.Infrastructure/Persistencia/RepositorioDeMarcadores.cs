using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// <c>bookmark</c> (DATA-MODEL 2.7 e 7.4), mapeamento explicito como em <see cref="RepositorioDePosicoes"/>. A conexao pertence a
/// quem a criou. SqliteException vira <see cref="FalhaDePersistenciaException"/>; o resto e defeito.
/// </summary>
internal sealed class RepositorioDeMarcadores : IRepositorioMarcadores
{
    private readonly SqliteConnection _conexao;

    public RepositorioDeMarcadores(SqliteConnection conexao) => _conexao = conexao;

    public async Task<IReadOnlyList<Marcador>> ListarAsync(LivroId id, CancellationToken ct)
    {
        try
        {
            var linhas = await _conexao.QueryAsync<LinhaDeMarcador>(new CommandDefinition(
                "SELECT id AS Id, page AS Pagina, created_at AS CriadoEm FROM bookmark WHERE book_id = @livro ORDER BY page",
                new { livro = Texto(id) }, cancellationToken: ct)).ConfigureAwait(false);
            return linhas.Select(l => l.ParaMarcador(id)).ToList();
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<ContagensDoLivro> ContarAsync(LivroId id, CancellationToken ct)
    {
        try
        {
            var linha = await _conexao.QuerySingleAsync<LinhaDeContagem>(new CommandDefinition(
                "SELECT (SELECT count(*) FROM bookmark  WHERE book_id = @livro) AS Marcadores, " +
                "       (SELECT count(*) FROM highlight WHERE book_id = @livro) AS Destaques, " +
                "       (SELECT count(*) FROM note      WHERE book_id = @livro) AS Notas",
                new { livro = Texto(id) }, cancellationToken: ct)).ConfigureAwait(false);
            return new ContagensDoLivro(linha.Marcadores, linha.Destaques, linha.Notas);
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<Marcador?> AlternarAsync(LivroId id, NumeroPagina pagina, DateTimeOffset agora, CancellationToken ct)
    {
        try
        {
            // Dentro do BEGIN IMMEDIATE ninguem escreve entre o DELETE e o INSERT: nao ha corrida nem violacao do UNIQUE.
            var removidos = await _conexao.ExecuteAsync(new CommandDefinition(
                "DELETE FROM bookmark WHERE book_id = @livro AND page = @pagina",
                new { livro = Texto(id), pagina = pagina.Valor }, cancellationToken: ct)).ConfigureAwait(false);
            if (removidos > 0)
            {
                return null;
            }

            // O banco guarda milissegundos: o marcador devolvido ja nasce igual ao que sera lido depois.
            var marcador = Marcador.Novo(id, pagina, agora.AddTicks(-(agora.Ticks % TimeSpan.TicksPerMillisecond)));
            await _conexao.ExecuteAsync(new CommandDefinition(
                "INSERT INTO bookmark (id, book_id, page, created_at) VALUES (@id, @livro, @pagina, @em)",
                new { id = Texto(marcador.Id), livro = Texto(id), pagina = pagina.Valor, em = TempoNoBanco.Formatar(marcador.CriadoEm) },
                cancellationToken: ct)).ConfigureAwait(false);
            return marcador;
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<bool> ExcluirAsync(LivroId livro, Guid marcadorId, CancellationToken ct)
    {
        try
        {
            var removidos = await _conexao.ExecuteAsync(new CommandDefinition(
                "DELETE FROM bookmark WHERE id = @id AND book_id = @livro",
                new { id = Texto(marcadorId), livro = Texto(livro) }, cancellationToken: ct)).ConfigureAwait(false);
            return removidos > 0;
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<bool> ReinserirAsync(Marcador marcador, CancellationToken ct)
    {
        try
        {
            // OR IGNORE cobre as duas unicidades (id e livro + pagina): desfazer duas vezes, ou depois de marcar a pagina de novo, nao falha.
            var linhas = await _conexao.ExecuteAsync(new CommandDefinition(
                "INSERT OR IGNORE INTO bookmark (id, book_id, page, created_at) VALUES (@id, @livro, @pagina, @em)",
                new
                {
                    id = Texto(marcador.Id),
                    livro = Texto(marcador.LivroId),
                    pagina = marcador.Pagina.Valor,
                    em = TempoNoBanco.Formatar(marcador.CriadoEm.AddTicks(-(marcador.CriadoEm.Ticks % TimeSpan.TicksPerMillisecond))),
                },
                cancellationToken: ct)).ConfigureAwait(false);
            return linhas > 0;
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    private static string Texto(LivroId id) => id.Valor.ToString("D");

    private static string Texto(Guid id) => id.ToString("D");

    private static FalhaDePersistenciaException Falha(SqliteException e) =>
        new($"O banco recusou a operacao (codigo SQLite {e.SqliteErrorCode}).", e);

    private sealed class LinhaDeMarcador
    {
        public string Id { get; set; } = "";
        public int Pagina { get; set; }
        public string CriadoEm { get; set; } = "";

        public Marcador ParaMarcador(LivroId livro) => new(Guid.Parse(Id), livro, new NumeroPagina(Pagina), TempoNoBanco.Ler(CriadoEm));
    }

    private sealed class LinhaDeContagem
    {
        public int Marcadores { get; set; }
        public int Destaques { get; set; }
        public int Notas { get; set; }
    }
}

/// <summary>Leitura de marcadores em conexao propria por chamada (o WAL permite ler durante uma escrita).</summary>
public sealed class ConsultasDeMarcadores : IConsultasDeMarcadores
{
    private readonly FabricaDeConexaoSqlite _fabrica;

    public ConsultasDeMarcadores(FabricaDeConexaoSqlite fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        _fabrica = fabrica;
    }

    public Task<IReadOnlyList<Marcador>> ListarAsync(LivroId id, CancellationToken ct) => Ler(r => r.ListarAsync(id, ct));

    public Task<ContagensDoLivro> ContarAsync(LivroId id, CancellationToken ct) => Ler(r => r.ContarAsync(id, ct));

    private async Task<T> Ler<T>(Func<RepositorioDeMarcadores, Task<T>> consulta)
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
            return await consulta(new RepositorioDeMarcadores(conexao)).ConfigureAwait(false);
        }
    }
}
