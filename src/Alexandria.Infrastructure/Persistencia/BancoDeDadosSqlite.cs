using System.Globalization;
using Alexandria.Application.Backup;
using Alexandria.Application.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// <see cref="IBancoDeDados"/> sobre o SQLite real. O snapshot e um <c>VACUUM INTO</c> (ARCHITECTURE 5.4, escolha de Newt): uma unica
/// transacao de leitura sobre o banco em uso, que em WAL nao bloqueia quem escreve nem e bloqueada por ele; o arquivo gerado nao tem -wal/-shm.
///
/// Tratamento de ocupado (decisao do E6-1): a conexao vem da <see cref="FabricaDeConexaoSqlite"/> (espera de 5 s por bloqueio, a mesma de todo
/// o app). Se ainda assim o SQLite devolver BUSY/LOCKED, o snapshot e refeito do zero ate <see cref="TentativasDoSnapshot"/> vezes, com pausa
/// crescente; esgotadas, a falha sobe. NAO ha prazo total: um VACUUM INTO longo (banco grande) nao e interrompido por tempo, so o bloqueio e.
///
/// Cancelamento (E6-2): o token interrompe a instrucao em andamento com <c>sqlite3_interrupt</c> (VACUUM INTO, integrity_check...); o SQLite
/// responde SQLITE_INTERRUPT, o arquivo parcial e apagado e sobe <see cref="OperationCanceledException"/>. O gancho e desligado antes de a
/// conexao ser fechada (nunca se interrompe uma conexao ja liberada).
/// </summary>
public sealed class BancoDeDadosSqlite : IBancoDeDados
{
    public const int TentativasDoSnapshot = 3;

    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;
    private const int SqliteInterrupt = 9;

    private readonly FabricaDeConexaoSqlite _fabrica;
    private readonly TimeSpan _pausaEntreTentativas;

    public BancoDeDadosSqlite(FabricaDeConexaoSqlite fabrica, TimeSpan? pausaEntreTentativas = null)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        _fabrica = fabrica;
        _pausaEntreTentativas = pausaEntreTentativas ?? TimeSpan.FromMilliseconds(250);
    }

    public Task CriarSnapshotAsync(string arquivoDestino, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(arquivoDestino);
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => CriarSnapshot(Path.GetFullPath(arquivoDestino), ct), CancellationToken.None);
    }

    public Task<ResultadoDeIntegridade> VerificarIntegridadeAsync(string arquivoBanco, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => Verificar(Path.GetFullPath(arquivoBanco), ct), CancellationToken.None);
    }

    public Task<InventarioDoBanco> LerInventarioAsync(string arquivoBanco, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => Ler(Path.GetFullPath(arquivoBanco), ct), CancellationToken.None);
    }

    public Task<ContagensDoBackup> ContarEmUsoAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => ContarEmUso(ct), CancellationToken.None);
    }

    private ContagensDoBackup ContarEmUso(CancellationToken ct)
    {
        try
        {
            // Conexao do app (leitura e escrita, como todas): uma conexao SOMENTE LEITURA num banco em WAL pode deixar -wal/-shm para tras ao
            // fechar; esta, ao fechar, deixa a pasta como encontrou.
            using var conexao = _fabrica.Abrir();
            using var gancho = InterromperAoCancelar(conexao, ct);
            var contagens = new ContagensDoBackup(
                Contar(conexao, "book"), Contar(conexao, "bookmark"), Contar(conexao, "highlight"), Contar(conexao, "note"));
            ct.ThrowIfCancellationRequested();
            return contagens;
        }
        catch (SqliteException e) when (e.SqliteErrorCode == SqliteInterrupt)
        {
            throw new OperationCanceledException(ct);
        }
        catch (SqliteException e)
        {
            throw new FalhaDePersistenciaException($"A contagem do banco em uso falhou (codigo SQLite {e.SqliteErrorCode}).", e);
        }
    }

    private void CriarSnapshot(string destino, CancellationToken ct)
    {
        if (File.Exists(destino))
        {
            // Nunca escreve (nem apaga, na limpeza de falha) um arquivo que este metodo nao criou.
            throw new FalhaDePersistenciaException("O destino do snapshot ja existe.");
        }

        for (var tentativa = 1; ; tentativa++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var conexao = _fabrica.Abrir();
                using var comando = conexao.CreateCommand();
                // Parametro (e nao texto concatenado): o caminho pode ter aspas, acento e espaco.
                comando.CommandText = "VACUUM INTO $destino";
                comando.Parameters.AddWithValue("$destino", destino);
                using (InterromperAoCancelar(conexao, ct))
                {
                    comando.ExecuteNonQuery();
                }

                // Cancelado depois de o VACUUM terminar (ou antes de o gancho pegar): nada mais e feito e o arquivo sai.
                ct.ThrowIfCancellationRequested();
                return;
            }
            catch (SqliteException e) when (e.SqliteErrorCode == SqliteInterrupt)
            {
                ApagarParcial(destino);
                throw new OperationCanceledException(ct);
            }
            catch (OperationCanceledException)
            {
                ApagarParcial(destino);
                throw;
            }
            catch (SqliteException e) when ((e.SqliteErrorCode is SqliteBusy or SqliteLocked) && tentativa < TentativasDoSnapshot)
            {
                ApagarParcial(destino);
                Thread.Sleep(_pausaEntreTentativas * tentativa);
            }
            catch (SqliteException e)
            {
                ApagarParcial(destino);
                throw new FalhaDePersistenciaException($"O snapshot do banco falhou (codigo SQLite {e.SqliteErrorCode}).", e);
            }
        }
    }

    private static void ApagarParcial(string destino)
    {
        try
        {
            File.Delete(destino);
        }
        catch (IOException)
        {
            // O dono do arquivo (o backup) apaga a pasta inteira ao final.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static ResultadoDeIntegridade Verificar(string arquivo, CancellationToken ct)
    {
        var problemas = new List<string>();
        try
        {
            // Leitura e escrita (nao so leitura): o integrity-check do FTS5 e um INSERT especial. O arquivo e a copia, nunca o banco em uso.
            using var conexao = AbrirArquivo(arquivo, SqliteOpenMode.ReadWrite);
            using var gancho = InterromperAoCancelar(conexao, ct);
            var identidade = Convert.ToInt64(Escalar(conexao, "PRAGMA application_id"), CultureInfo.InvariantCulture);
            if (identidade != MigradorDeBanco.ApplicationIdAlexandria)
            {
                problemas.Add("application_id: o arquivo nao e um banco do ALEXANDRIA");
                return new ResultadoDeIntegridade(problemas);
            }

            problemas.AddRange(VerificadorDeBanco.IntegridadeCompleta(conexao).Select(p => $"integrity_check: {p}"));
            problemas.AddRange(VerificadorDeBanco.ChavesEstrangeiras(conexao).Select(p => $"foreign_key_check: {p}"));
            if (Convert.ToInt64(Escalar(conexao, "SELECT count(*) FROM sqlite_master WHERE name = 'document_page_fts'"), CultureInfo.InvariantCulture) > 0)
            {
                problemas.AddRange(VerificadorDeBanco.IndiceFts(conexao).Select(p => $"fts5: {p}"));
            }
        }
        catch (SqliteException e) when (e.SqliteErrorCode == SqliteInterrupt)
        {
            throw new OperationCanceledException(ct);
        }
        catch (SqliteException e)
        {
            problemas.Add($"o SQLite recusou a verificacao (codigo {e.SqliteErrorCode})");
        }

        ct.ThrowIfCancellationRequested();
        return new ResultadoDeIntegridade(problemas);
    }

    private static InventarioDoBanco Ler(string arquivo, CancellationToken ct)
    {
        try
        {
            using var conexao = AbrirArquivo(arquivo, SqliteOpenMode.ReadOnly);
            using var gancho = InterromperAoCancelar(conexao, ct);
            var versao = Convert.ToInt32(Escalar(conexao, "PRAGMA user_version"), CultureInfo.InvariantCulture);
            var contagens = new ContagensDoBackup(
                Contar(conexao, "book"), Contar(conexao, "bookmark"), Contar(conexao, "highlight"), Contar(conexao, "note"));

            var arquivos = new List<ArquivoDoInventario>();
            using var comando = conexao.CreateCommand();
            comando.CommandText = "SELECT rel_path, size_bytes, sha256 FROM book_file ORDER BY rel_path";
            using var leitor = comando.ExecuteReader();
            while (leitor.Read())
            {
                arquivos.Add(new ArquivoDoInventario(leitor.GetString(0), leitor.GetInt64(1), leitor.GetString(2)));
            }

            ct.ThrowIfCancellationRequested();
            return new InventarioDoBanco(versao, contagens, arquivos);
        }
        catch (SqliteException e) when (e.SqliteErrorCode == SqliteInterrupt)
        {
            throw new OperationCanceledException(ct);
        }
        catch (SqliteException e)
        {
            throw new FalhaDePersistenciaException($"A leitura do inventario do snapshot falhou (codigo SQLite {e.SqliteErrorCode}).", e);
        }
    }

    /// <summary>
    /// Liga o token ao <c>sqlite3_interrupt</c> da conexao. Descartar o retorno (ANTES de fechar a conexao) espera um gancho em andamento
    /// terminar e garante que nenhum gancho roda depois.
    /// </summary>
    private static CancellationTokenRegistration InterromperAoCancelar(SqliteConnection conexao, CancellationToken ct)
    {
        var handle = conexao.Handle;
        return !ct.CanBeCanceled || handle is null
            ? default
            : ct.Register(static estado => SQLitePCL.raw.sqlite3_interrupt((SQLitePCL.sqlite3)estado!), handle);
    }

    private static int Contar(SqliteConnection conexao, string tabela) =>
        Convert.ToInt32(Escalar(conexao, $"SELECT count(*) FROM {tabela}"), CultureInfo.InvariantCulture);

    private static SqliteConnection AbrirArquivo(string arquivo, SqliteOpenMode modo)
    {
        var conexao = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = arquivo,
            Mode = modo,
            Pooling = false,
        }.ToString());
        try
        {
            conexao.Open();
            return conexao;
        }
        catch
        {
            conexao.Dispose();
            throw;
        }
    }

    private static object? Escalar(SqliteConnection conexao, string sql)
    {
        using var comando = conexao.CreateCommand();
        comando.CommandText = sql;
        return comando.ExecuteScalar();
    }
}
