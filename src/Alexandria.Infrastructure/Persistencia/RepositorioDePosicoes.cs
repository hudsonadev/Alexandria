using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// <c>reading_progress</c> (DATA-MODEL 2.7): uma linha por livro, mapeamento explicito como em <see cref="RepositorioDeLivros"/>.
/// A conexao pertence a quem a criou. SqliteException vira <see cref="FalhaDePersistenciaException"/>; o resto e defeito.
/// </summary>
internal sealed class RepositorioDePosicoes : IRepositorioPosicoes
{
    private readonly SqliteConnection _conexao;

    public RepositorioDePosicoes(SqliteConnection conexao) => _conexao = conexao;

    public async Task<PosicaoLeitura?> ObterAsync(LivroId id, CancellationToken ct)
    {
        try
        {
            var linha = await _conexao.QuerySingleOrDefaultAsync<LinhaDePosicao>(new CommandDefinition(
                "SELECT page AS Pagina, page_fraction AS Fracao, zoom AS Zoom, last_read_at AS LidoEm FROM reading_progress WHERE book_id = @id",
                new { id = id.Valor.ToString("D") }, cancellationToken: ct)).ConfigureAwait(false);
            return linha?.ParaPosicao(id);
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task SalvarAsync(PosicaoLeitura posicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(posicao);
        try
        {
            await _conexao.ExecuteAsync(new CommandDefinition(
                "INSERT INTO reading_progress (book_id, page, page_fraction, zoom, last_read_at) VALUES (@id, @pagina, @fracao, @zoom, @em) " +
                "ON CONFLICT (book_id) DO UPDATE SET page = excluded.page, page_fraction = excluded.page_fraction, " +
                "zoom = excluded.zoom, last_read_at = excluded.last_read_at",
                new
                {
                    id = posicao.LivroId.Valor.ToString("D"),
                    pagina = posicao.Pagina.Valor,
                    fracao = posicao.FracaoDaPagina,
                    zoom = posicao.Zoom.Fator, // NULL = "ajustar"
                    em = TempoNoBanco.Formatar(posicao.AtualizadaEm),
                },
                cancellationToken: ct)).ConfigureAwait(false);
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    private static FalhaDePersistenciaException Falha(SqliteException e) =>
        new($"O banco recusou a operacao (codigo SQLite {e.SqliteErrorCode}).", e);

    private sealed class LinhaDePosicao
    {
        public int Pagina { get; set; }
        public double Fracao { get; set; }
        public double? Zoom { get; set; }
        public string LidoEm { get; set; } = "";

        public PosicaoLeitura ParaPosicao(LivroId id) => new(
            id, new NumeroPagina(Pagina), Fracao, Zoom is { } fator ? ModoZoom.ComFator(fator) : ModoZoom.Ajustar, TempoNoBanco.Ler(LidoEm));
    }
}

/// <summary>Leitura da posicao em conexao propria por chamada (o WAL permite ler durante uma escrita).</summary>
public sealed class ConsultasDePosicoes : IConsultasDePosicoes
{
    private readonly FabricaDeConexaoSqlite _fabrica;

    public ConsultasDePosicoes(FabricaDeConexaoSqlite fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        _fabrica = fabrica;
    }

    public async Task<PosicaoLeitura?> ObterAsync(LivroId id, CancellationToken ct)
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
            return await new RepositorioDePosicoes(conexao).ObterAsync(id, ct).ConfigureAwait(false);
        }
    }
}
