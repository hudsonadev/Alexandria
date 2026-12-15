using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

public sealed record ResultadoDaMigracao(int VersaoAnterior, int VersaoAtual, bool BancoCriado);

/// <summary>
/// Migrador versionado (DATA-MODEL 5, DEC-018 D6). Identidade do arquivo: application_id 0x414C4558 ("ALEX").
/// Versao: PRAGMA user_version + tabela schema_migration, gravados na mesma transacao de cada migracao.
/// Cada migracao e atomica (BEGIN IMMEDIATE ... COMMIT). Banco alheio ou mais novo que o app e recusado sem ser alterado.
/// </summary>
public sealed class MigradorDeBanco
{
    public const int ApplicationIdAlexandria = 0x414C4558;

    private const string CriarSchemaMigration =
        "CREATE TABLE IF NOT EXISTS schema_migration (" +
        "version INTEGER NOT NULL PRIMARY KEY, name TEXT NOT NULL, " +
        "script_sha256 TEXT NOT NULL CHECK (length(script_sha256) = 64), " +
        "applied_at TEXT NOT NULL CHECK (applied_at GLOB '????-??-??T??:??:??.???Z'), " +
        "app_version TEXT NOT NULL)";

    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;
    private const int SqliteCorrupt = 11;
    private const int SqliteCantOpen = 14;
    private const int SqliteNotADb = 26;

    // Erros do Windows de arquivo aberto por outro processo: ERROR_SHARING_VIOLATION (32) e ERROR_LOCK_VIOLATION (33).
    private const int ErroDeCompartilhamento = 32;
    private const int ErroDeBloqueio = 33;

    private readonly FabricaDeConexaoSqlite _fabrica;
    private readonly IReadOnlyList<ScriptDeMigracao> _scripts;
    private readonly TimeProvider _relogio;
    private readonly string _versaoDoApp;
    private readonly CopiaPreMigracao? _copiaPreMigracao;

    /// <param name="copiaPreMigracao">
    /// Copia de seguranca feita antes de migrar um banco existente com dados (DATA-MODEL 5.3). A partida real a informa; sem ela nada e copiado
    /// (a restauracao migra uma copia de trabalho dentro da area preparada, cujo original continua no pacote e em <c>dados.anterior</c>).
    /// </param>
    public MigradorDeBanco(
        FabricaDeConexaoSqlite fabrica,
        IReadOnlyList<ScriptDeMigracao> scripts,
        TimeProvider relogio,
        string versaoDoApp,
        CopiaPreMigracao? copiaPreMigracao = null)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentException.ThrowIfNullOrWhiteSpace(versaoDoApp);
        if (scripts.Count == 0 || scripts.Select((s, i) => s.Versao == i + 1).Contains(false))
        {
            throw new ArgumentException("Os scripts devem ser nao vazios, em ordem e contiguos a partir da versao 1.", nameof(scripts));
        }

        _fabrica = fabrica;
        _scripts = scripts;
        _relogio = relogio;
        _versaoDoApp = versaoDoApp;
        _copiaPreMigracao = copiaPreMigracao;
    }

    public int VersaoAlvo => _scripts[^1].Versao;

    public ResultadoDaMigracao Migrar()
    {
        var pasta = Path.GetDirectoryName(_fabrica.CaminhoDoBanco);
        if (!string.IsNullOrEmpty(pasta))
        {
            Directory.CreateDirectory(pasta);
        }

        try
        {
            using var conexao = _fabrica.Abrir();
            return Migrar(conexao);
        }
        catch (SqliteException erro) when (MotivoDoErroDoSqlite(erro, _fabrica.CaminhoDoBanco) is { } motivo)
        {
            throw new FalhaDeMigracaoException(motivo, DescricaoDoMotivo(motivo, erro), causa: erro);
        }
    }

    /// <summary>
    /// Traduz o codigo primario do SQLite no motivo de partida, ou null quando o erro nao tem motivo proprio.
    /// NOTADB: nao e SQLite; CORRUPT: danificado; BUSY e LOCKED: outro programa esta usando; CANTOPEN so conta como "em uso"
    /// quando o arquivo existe e o Windows recusa por compartilhamento (e nao por permissao ou caminho).
    /// </summary>
    internal static MotivoFalhaMigracao? MotivoDoErroDoSqlite(SqliteException erro, string? caminho) => erro.SqliteErrorCode switch
    {
        SqliteNotADb => MotivoFalhaMigracao.BancoAlheio,
        SqliteCorrupt => MotivoFalhaMigracao.BancoDanificado,
        SqliteBusy or SqliteLocked => MotivoFalhaMigracao.BancoEmUso,
        SqliteCantOpen when caminho is not null && ArquivoBloqueadoPorOutroProcesso(caminho) => MotivoFalhaMigracao.BancoEmUso,
        _ => null,
    };

    private static string DescricaoDoMotivo(MotivoFalhaMigracao motivo, SqliteException erro) => motivo switch
    {
        MotivoFalhaMigracao.BancoAlheio => "O arquivo nao e um banco SQLite.",
        MotivoFalhaMigracao.BancoDanificado => $"O banco esta danificado (SQLite {erro.SqliteErrorCode}).",
        _ => $"O banco esta em uso por outro programa (SQLite {erro.SqliteErrorCode}).",
    };

    private static bool ArquivoBloqueadoPorOutroProcesso(string caminho)
    {
        try
        {
            using var teste = new FileStream(caminho, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            return false;
        }
        catch (IOException e)
        {
            var codigoDoWindows = e.HResult & 0xFFFF;
            return codigoDoWindows is ErroDeCompartilhamento or ErroDeBloqueio;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private ResultadoDaMigracao Migrar(SqliteConnection conexao)
    {
        var applicationId = LerInteiro(conexao, "PRAGMA application_id");
        var versaoAnterior = (int)LerInteiro(conexao, "PRAGMA user_version");
        var vazio = LerInteiro(conexao, "SELECT count(*) FROM sqlite_master") == 0;
        var bancoCriado = vazio && applicationId == 0 && versaoAnterior == 0;

        if (!bancoCriado)
        {
            ValidarIdentidadeEVersao(conexao, applicationId, versaoAnterior);
        }

        var pendentes = _scripts.Where(s => s.Versao > versaoAnterior).ToList();

        // DATA-MODEL 5.3: banco existente COM dados (user_version > 0) e migracao a aplicar => copia verificada ANTES de qualquer alteracao.
        // Se a copia falha, a excecao sobe daqui e nada foi migrado nem gravado. A copia anterior permanece mesmo se a migracao falhar.
        string? copia = null;
        if (_copiaPreMigracao is not null && !bancoCriado && versaoAnterior > 0 && pendentes.Count > 0)
        {
            copia = _copiaPreMigracao.Criar(conexao, _fabrica.CaminhoDoBanco, versaoAnterior, VersaoAlvo);
        }

        // Gravado no arquivo, fora de transacao; reafirmado a cada abertura (copia de VACUUM INTO volta como "delete").
        Executar(conexao, "PRAGMA journal_mode = WAL");

        foreach (var script in pendentes)
        {
            Aplicar(conexao, script, definirIdentidade: script.Versao == 1);
        }

        // Retencao so depois do sucesso: ate aqui a copia mais recente nunca e tocada.
        if (copia is not null)
        {
            _copiaPreMigracao!.Podar(copia);
        }

        return new ResultadoDaMigracao(versaoAnterior, Math.Max(versaoAnterior, VersaoAlvo), bancoCriado);
    }

    private void ValidarIdentidadeEVersao(SqliteConnection conexao, long applicationId, int versaoDoBanco)
    {
        if (applicationId != ApplicationIdAlexandria)
        {
            throw new FalhaDeMigracaoException(
                MotivoFalhaMigracao.BancoAlheio,
                $"O arquivo e um banco SQLite de outro aplicativo (application_id {applicationId}).");
        }

        if (versaoDoBanco > VersaoAlvo)
        {
            throw new FalhaDeMigracaoException(
                MotivoFalhaMigracao.BancoMaisNovo,
                $"O banco esta na versao {versaoDoBanco}, mais nova que a versao {VersaoAlvo} que este aplicativo conhece.");
        }

        VerificarIntegridade(conexao);
        VerificarHistorico(conexao, versaoDoBanco);
    }

    /// <summary>PRAGMA quick_check na abertura (DATA-MODEL 7.6): so em banco que ja e do ALEXANDRIA. Problema = BancoDanificado.</summary>
    private static void VerificarIntegridade(SqliteConnection conexao)
    {
        if (VerificadorDeBanco.QuickCheck(conexao).Count > 0)
        {
            throw new FalhaDeMigracaoException(MotivoFalhaMigracao.BancoDanificado, "O PRAGMA quick_check encontrou problemas no banco.");
        }
    }

    private void VerificarHistorico(SqliteConnection conexao, int versaoDoBanco)
    {
        var registradas = new Dictionary<int, string>();
        try
        {
            using var comando = conexao.CreateCommand();
            comando.CommandText = "SELECT version, script_sha256 FROM schema_migration ORDER BY version";
            using var leitor = comando.ExecuteReader();
            while (leitor.Read())
            {
                registradas[leitor.GetInt32(0)] = leitor.GetString(1);
            }
        }
        catch (SqliteException erro) when (MotivoDoErroDoSqlite(erro, _fabrica.CaminhoDoBanco) is { } motivo)
        {
            throw new FalhaDeMigracaoException(motivo, DescricaoDoMotivo(motivo, erro), causa: erro);
        }
        catch (SqliteException) when (versaoDoBanco == 0)
        {
            return; // nasceu com o application_id mas a primeira migracao nunca terminou
        }
        catch (SqliteException erro)
        {
            throw new FalhaDeMigracaoException(MotivoFalhaMigracao.EstadoInconsistente, "A tabela schema_migration nao pode ser lida.", causa: erro);
        }

        if (!registradas.Keys.SequenceEqual(Enumerable.Range(1, versaoDoBanco)))
        {
            throw new FalhaDeMigracaoException(
                MotivoFalhaMigracao.EstadoInconsistente,
                $"user_version {versaoDoBanco} nao concorda com o historico de schema_migration.");
        }

        foreach (var (versao, sha256) in registradas)
        {
            if (sha256 != _scripts[versao - 1].Sha256)
            {
                throw new FalhaDeMigracaoException(
                    MotivoFalhaMigracao.ScriptAdulterado,
                    $"O script da migracao {versao} difere do que foi aplicado a este banco.",
                    versao);
            }
        }
    }

    private void Aplicar(SqliteConnection conexao, ScriptDeMigracao script, bool definirIdentidade)
    {
        try
        {
            using var transacao = conexao.IniciarEscrita();
            if (definirIdentidade)
            {
                Executar(conexao, $"PRAGMA application_id = {ApplicationIdAlexandria}");
                Executar(conexao, CriarSchemaMigration);
            }

            Executar(conexao, script.Sql);
            RegistrarAplicacao(conexao, script);
            Executar(conexao, $"PRAGMA user_version = {script.Versao}");
            transacao.Confirmar();
        }
        catch (SqliteException erro)
        {
            if (MotivoDoErroDoSqlite(erro, _fabrica.CaminhoDoBanco) is { } motivo)
            {
                throw new FalhaDeMigracaoException(motivo, DescricaoDoMotivo(motivo, erro), script.Versao, erro);
            }

            throw new FalhaDeMigracaoException(
                MotivoFalhaMigracao.ScriptFalhou,
                $"A migracao {script.Versao} ({script.Nome}) falhou e foi desfeita: {erro.Message}",
                script.Versao,
                erro);
        }
    }

    private void RegistrarAplicacao(SqliteConnection conexao, ScriptDeMigracao script)
    {
        using var comando = conexao.CreateCommand();
        comando.CommandText =
            "INSERT INTO schema_migration (version, name, script_sha256, applied_at, app_version) VALUES (@v, @n, @h, @t, @a)";
        comando.Parameters.AddWithValue("@v", script.Versao);
        comando.Parameters.AddWithValue("@n", script.Nome);
        comando.Parameters.AddWithValue("@h", script.Sha256);
        comando.Parameters.AddWithValue("@t", FormatarInstante(_relogio.GetUtcNow()));
        comando.Parameters.AddWithValue("@a", _versaoDoApp);
        comando.ExecuteNonQuery();
    }

    /// <summary>Formato fixo do DATA-MODEL 2.2: UTC, milissegundos e "Z".</summary>
    internal static string FormatarInstante(DateTimeOffset instante) =>
        instante.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static void Executar(SqliteConnection conexao, string sql)
    {
        using var comando = conexao.CreateCommand();
        comando.CommandText = sql;
        comando.ExecuteNonQuery();
    }

    private static long LerInteiro(SqliteConnection conexao, string sql)
    {
        using var comando = conexao.CreateCommand();
        comando.CommandText = sql;
        return Convert.ToInt64(comando.ExecuteScalar(), CultureInfo.InvariantCulture);
    }
}
