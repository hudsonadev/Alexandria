using Alexandria.Application.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// Conexao de escrita unica e serializada (ARCHITECTURE 2.7): o semaforo so e liberado depois do descarte, que desfaz
/// o que nao foi confirmado e fecha a conexao. A transacao e BEGIN IMMEDIATE (<see cref="TransacaoDeEscrita"/>).
/// </summary>
public sealed class FabricaDeUnidadeDeTrabalho : IFabricaDeUnidadeDeTrabalho
{
    private readonly FabricaDeConexaoSqlite _fabrica;
    private readonly SemaphoreSlim _escritaUnica = new(1, 1);

    public FabricaDeUnidadeDeTrabalho(FabricaDeConexaoSqlite fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        _fabrica = fabrica;
    }

    public async Task<IUnidadeDeTrabalho> CriarAsync(CancellationToken ct)
    {
        await _escritaUnica.WaitAsync(ct).ConfigureAwait(false);
        SqliteConnection? conexao = null;
        try
        {
            conexao = _fabrica.Abrir();
            var transacao = conexao.IniciarEscrita();
            return new UnidadeDeTrabalho(conexao, transacao, _escritaUnica);
        }
        catch (SqliteException e)
        {
            conexao?.Dispose();
            _escritaUnica.Release();
            throw new FalhaDePersistenciaException($"O banco nao abriu para escrita (codigo SQLite {e.SqliteErrorCode}).", e);
        }
        catch
        {
            conexao?.Dispose();
            _escritaUnica.Release();
            throw;
        }
    }
}

internal sealed class UnidadeDeTrabalho : IUnidadeDeTrabalho
{
    private readonly SqliteConnection _conexao;
    private readonly TransacaoDeEscrita _transacao;
    private readonly SemaphoreSlim _escritaUnica;
    private bool _confirmada;
    private bool _descartada;

    public UnidadeDeTrabalho(SqliteConnection conexao, TransacaoDeEscrita transacao, SemaphoreSlim escritaUnica)
    {
        _conexao = conexao;
        _transacao = transacao;
        _escritaUnica = escritaUnica;
        Livros = new RepositorioDeLivros(conexao);
        Posicoes = new RepositorioDePosicoes(conexao);
        Marcadores = new RepositorioDeMarcadores(conexao);
        Destaques = new RepositorioDeDestaques(conexao);
        Notas = new RepositorioDeNotas(conexao);
        Indice = new IndiceDeTexto(conexao);
    }

    public IRepositorioLivros Livros { get; }

    public IRepositorioPosicoes Posicoes { get; }

    public IRepositorioMarcadores Marcadores { get; }

    public IRepositorioDestaques Destaques { get; }

    public IRepositorioNotas Notas { get; }

    public IIndiceTexto Indice { get; }

    public Task ConfirmarAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_confirmada || _descartada)
        {
            throw new InvalidOperationException("A unidade de trabalho ja foi confirmada ou descartada.");
        }

        try
        {
            _transacao.Confirmar();
            _confirmada = true;
            return Task.CompletedTask;
        }
        catch (SqliteException e)
        {
            throw new FalhaDePersistenciaException($"O banco recusou a confirmacao (codigo SQLite {e.SqliteErrorCode}).", e);
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_descartada)
        {
            return ValueTask.CompletedTask;
        }

        _descartada = true;
        try
        {
            _transacao.Dispose(); // sem Confirmar, desfaz
        }
        finally
        {
            _conexao.Dispose();
            _escritaUnica.Release();
        }

        return ValueTask.CompletedTask;
    }
}
