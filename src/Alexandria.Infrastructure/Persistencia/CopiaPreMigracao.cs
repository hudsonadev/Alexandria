using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>Pontos de variacao da copia pre-migracao. Producao usa os padroes; os testes trocam so o que precisam (disco cheio, copia ruim).</summary>
public sealed class OpcoesDaCopiaPreMigracao
{
    /// <summary>Quantas copias ficam depois de uma migracao bem-sucedida (DATA-MODEL 5.3: as 3 ultimas).</summary>
    public int Manter { get; init; } = 3;

    /// <summary>Folga somada ao tamanho do banco na checagem de espaco livre (a mesma margem do backup).</summary>
    public long MargemDeEspacoEmBytes { get; init; } = 16L * 1024 * 1024;

    /// <summary>Espaco livre do volume da pasta de copias; null = nao foi possivel saber (nao recusa).</summary>
    public Func<string, long?> ConsultarEspacoLivre { get; init; } = ConsultarEspacoLivreReal;

    /// <summary>Gancho de teste: roda com o <c>.partial</c> pronto, antes da verificacao (permite simular uma copia ruim).</summary>
    internal Action<string>? AposCopiar { get; init; }

    private static long? ConsultarEspacoLivreReal(string pasta)
    {
        try
        {
            var raiz = Path.GetPathRoot(pasta);
            return string.IsNullOrEmpty(raiz) ? null : new DriveInfo(raiz).AvailableFreeSpace;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>
/// Copia de seguranca do banco ANTES de aplicar migracoes pendentes (DATA-MODEL 5.3). Quem chama so a pede para banco existente com dados
/// (<c>user_version &gt; 0</c> e migracao a aplicar); banco novo nunca passa por aqui.
///
/// Sequencia: espaco livre (tamanho do banco e do -wal, mais margem) -&gt; <c>VACUUM INTO</c> para <c>&lt;nome&gt;.partial</c> na pasta de copias
/// (snapshot unico e consistente, na mesma conexao que vai migrar) -&gt; verificacao da copia (<c>application_id</c>, <c>user_version</c> igual ao de
/// antes e <c>quick_check</c>) -&gt; renomeacao atomica para o nome final, sem sobrescrever. Qualquer falha apaga o <c>.partial</c> e lanca
/// <see cref="FalhaDeMigracaoException"/> com <see cref="MotivoFalhaMigracao.CopiaPreMigracaoFalhou"/>: o chamador NAO migra. Erros do SQLite que ja
/// tem motivo de partida (banco em uso, corrompido...) sobem como estao.
///
/// Nome: <c>pre-migration-v&lt;de&gt;-to-v&lt;para&gt;-&lt;AAAAMMDD&gt;T&lt;HHMMSS&gt;Z.db</c> (UTC; <c>-2</c>, <c>-3</c>... no mesmo segundo).
/// Retencao: <see cref="Podar"/> so e chamada DEPOIS de a migracao concluir; mantem as <see cref="OpcoesDaCopiaPreMigracao.Manter"/> mais recentes e nunca
/// apaga a copia desta migracao. Nada fora do padrao do nome e tocado. <c>.partial</c> orfao (execucao morta) e removido ao iniciar uma nova copia.
/// </summary>
public sealed partial class CopiaPreMigracao
{
    private const string SufixoDoParcial = ".partial";

    private readonly string _pasta;
    private readonly TimeProvider _relogio;
    private readonly OpcoesDaCopiaPreMigracao _opcoes;
    private readonly ILogger _log;

    public CopiaPreMigracao(string pastaDasCopias, TimeProvider relogio, OpcoesDaCopiaPreMigracao? opcoes = null, ILogger? log = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaDasCopias);
        ArgumentNullException.ThrowIfNull(relogio);
        _opcoes = opcoes ?? new OpcoesDaCopiaPreMigracao();
        ArgumentOutOfRangeException.ThrowIfLessThan(_opcoes.Manter, 1);
        _pasta = Path.GetFullPath(pastaDasCopias);
        _relogio = relogio;
        _log = log ?? NullLogger.Instance;
    }

    [GeneratedRegex(@"^pre-migration-v(?<de>\d+)-to-v(?<para>\d+)-(?<quando>\d{8}T\d{6}Z)(?:-(?<ordem>\d+))?\.db$")]
    private static partial Regex PadraoDaCopia();

    [GeneratedRegex(@"^pre-migration-v\d+-to-v\d+-\d{8}T\d{6}Z(?:-\d+)?\.db\.partial$")]
    private static partial Regex PadraoDoParcial();

    /// <summary>
    /// Faz e verifica a copia do banco que <paramref name="conexao"/> tem aberto (versao <paramref name="de"/>, a migrar para
    /// <paramref name="para"/>). Devolve o caminho da copia final.
    /// </summary>
    public string Criar(SqliteConnection conexao, string caminhoDoBanco, int de, int para)
    {
        ArgumentNullException.ThrowIfNull(conexao);
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoDoBanco);

        string? parcial = null;
        try
        {
            Directory.CreateDirectory(_pasta);
            LimparParciaisOrfaos();
            ConferirEspaco(caminhoDoBanco);

            string final;
            (final, parcial) = ReservarNome(de, para);
            using (var comando = conexao.CreateCommand())
            {
                // Parametro (e nao texto concatenado): o caminho pode ter aspas, acento e espaco.
                comando.CommandText = "VACUUM INTO $destino";
                comando.Parameters.AddWithValue("$destino", parcial);
                comando.ExecuteNonQuery();
            }

            _opcoes.AposCopiar?.Invoke(parcial);
            Verificar(parcial, de);
            File.Move(parcial, final, overwrite: false);
            parcial = null; // virou o final
            _log.LogInformation("Copia anterior a migracao feita e verificada: v{De} para v{Para}", de, para);
            return final;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException
                                      or SqliteException { SqliteErrorCode: not (5 or 6 or 11 or 26) })
        {
            // BUSY, LOCKED, CORRUPT e NOTADB nao entram: tem motivo proprio de partida e sobem como estao.
            var codigo = e is SqliteException s ? $" (SQLite {s.SqliteErrorCode})" : string.Empty;
            throw new FalhaDeMigracaoException(
                MotivoFalhaMigracao.CopiaPreMigracaoFalhou,
                $"A copia de seguranca anterior a migracao nao pode ser feita: {e.GetType().Name}{codigo}.",
                causa: e);
        }
        finally
        {
            if (parcial is not null)
            {
                ApagarSilenciosamente(parcial);
            }
        }
    }

    /// <summary>
    /// Retencao, so depois de a migracao concluir: mantem a copia desta migracao e as mais recentes ate o total de
    /// <see cref="OpcoesDaCopiaPreMigracao.Manter"/>; apaga as mais antigas. Melhor esforco: nunca lanca (a migracao ja deu certo).
    /// </summary>
    public void Podar(string copiaDestaMigracao)
    {
        try
        {
            var preservar = Path.GetFullPath(copiaDestaMigracao);
            var outras = ListarCopias()
                .Where(c => !string.Equals(c.Caminho, preservar, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(c => c.Quando, StringComparer.Ordinal)
                .ThenByDescending(c => c.Ordem)
                .ToList();

            foreach (var antiga in outras.Skip(_opcoes.Manter - 1))
            {
                try
                {
                    File.Delete(antiga.Caminho);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    _log.LogWarning("Uma copia antiga anterior a migracao nao pode ser apagada ({Tipo}); fica para a proxima vez", e.GetType().Name);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _log.LogWarning("A limpeza das copias antigas anteriores a migracao nao foi feita ({Tipo})", e.GetType().Name);
        }
    }

    private sealed record CopiaExistente(string Caminho, string Quando, int Ordem);

    private List<CopiaExistente> ListarCopias()
    {
        var copias = new List<CopiaExistente>();
        if (!Directory.Exists(_pasta))
        {
            return copias;
        }

        foreach (var caminho in Directory.EnumerateFiles(_pasta, "pre-migration-*.db"))
        {
            var m = PadraoDaCopia().Match(Path.GetFileName(caminho));
            if (m.Success)
            {
                var ordem = m.Groups["ordem"].Success ? int.Parse(m.Groups["ordem"].Value, CultureInfo.InvariantCulture) : 1;
                copias.Add(new CopiaExistente(Path.GetFullPath(caminho), m.Groups["quando"].Value, ordem));
            }
        }

        return copias;
    }

    private void ConferirEspaco(string caminhoDoBanco)
    {
        var necessario = TamanhoDe(caminhoDoBanco) + TamanhoDe(caminhoDoBanco + "-wal") + _opcoes.MargemDeEspacoEmBytes;
        if (_opcoes.ConsultarEspacoLivre(_pasta) is { } livre && livre < necessario)
        {
            throw new IOException("Nao ha espaco livre suficiente para a copia anterior a migracao.");
        }
    }

    private static long TamanhoDe(string arquivo) => File.Exists(arquivo) ? new FileInfo(arquivo).Length : 0;

    /// <summary>Escolhe o nome (ordem 1 e o nome puro; depois -2, -3...) pulando o que ja existe, final ou .partial.</summary>
    private (string Final, string Parcial) ReservarNome(int de, int para)
    {
        var quando = _relogio.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        for (var ordem = 1; ; ordem++)
        {
            var sufixo = ordem == 1 ? string.Empty : "-" + ordem.ToString(CultureInfo.InvariantCulture);
            var final = Path.Combine(_pasta, $"pre-migration-v{de}-to-v{para}-{quando}{sufixo}.db");
            var parcial = final + SufixoDoParcial;
            if (!File.Exists(final) && !File.Exists(parcial))
            {
                return (final, parcial);
            }
        }
    }

    /// <summary>A copia precisa ser um banco do ALEXANDRIA, na versao de antes da migracao e sem problemas no quick_check.</summary>
    private static void Verificar(string copia, int versaoEsperada)
    {
        try
        {
            VerificarArquivo(copia, versaoEsperada);
        }
        catch (SqliteException e)
        {
            // Qualquer erro do SQLite AQUI e da copia (corrompida, truncada), nunca do banco em uso: nao herda o motivo "banco danificado".
            throw new FalhaDeMigracaoException(
                MotivoFalhaMigracao.CopiaPreMigracaoFalhou,
                $"A copia de seguranca anterior a migracao nao pode ser lida (SQLite {e.SqliteErrorCode}).",
                causa: e);
        }
    }

    private static void VerificarArquivo(string copia, int versaoEsperada)
    {
        using var conexao = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = copia,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        conexao.Open();
        var identidade = Escalar(conexao, "PRAGMA application_id");
        var versao = Escalar(conexao, "PRAGMA user_version");
        if (identidade != MigradorDeBanco.ApplicationIdAlexandria || versao != versaoEsperada)
        {
            throw new FalhaDeMigracaoException(
                MotivoFalhaMigracao.CopiaPreMigracaoFalhou,
                "A copia de seguranca anterior a migracao nao tem a identidade ou a versao esperadas.");
        }

        if (VerificadorDeBanco.QuickCheck(conexao).Count > 0)
        {
            throw new FalhaDeMigracaoException(
                MotivoFalhaMigracao.CopiaPreMigracaoFalhou,
                "A copia de seguranca anterior a migracao nao passou no quick_check.");
        }
    }

    private static long Escalar(SqliteConnection conexao, string sql)
    {
        using var comando = conexao.CreateCommand();
        comando.CommandText = sql;
        return Convert.ToInt64(comando.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Execucao morta no meio de uma copia deixa um <c>.partial</c> do proprio padrao. Quem chama esta sob a instancia unica, entao nenhum
    /// outro processo do app esta copiando: todos os que seguem o padrao sao lixo. Melhor esforco.
    /// </summary>
    private void LimparParciaisOrfaos()
    {
        foreach (var caminho in Directory.EnumerateFiles(_pasta, "pre-migration-*" + SufixoDoParcial))
        {
            if (PadraoDoParcial().IsMatch(Path.GetFileName(caminho)))
            {
                ApagarSilenciosamente(caminho);
            }
        }
    }

    private static void ApagarSilenciosamente(string caminho)
    {
        try
        {
            File.Delete(caminho);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nao esconde a falha original; o proximo inicio de copia o varre.
        }
    }
}
