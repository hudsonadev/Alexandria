namespace Alexandria.Infrastructure.Persistencia;

public enum MotivoFalhaMigracao
{
    /// <summary>Arquivo que nao e SQLite ou e SQLite de outro aplicativo (application_id diferente). Nada e alterado (DEC-018 D6).</summary>
    BancoAlheio,

    /// <summary>user_version maior que a ultima migracao conhecida: o app recusa abrir (DEC-018 D6).</summary>
    BancoMaisNovo,

    /// <summary>Script ja aplicado difere do registrado em schema_migration.</summary>
    ScriptAdulterado,

    /// <summary>user_version e schema_migration nao concordam.</summary>
    EstadoInconsistente,

    /// <summary>O script da <see cref="FalhaDeMigracaoException.Versao"/> falhou; a transacao foi desfeita.</summary>
    ScriptFalhou,

    /// <summary>
    /// O arquivo e do ALEXANDRIA (ou parece SQLite), mas esta danificado: SQLITE_CORRUPT ou PRAGMA quick_check com problemas.
    /// Nada e alterado; o usuario tira o arquivo da pasta e recomeca (PARTIDA.md, estado banco-danificado).
    /// </summary>
    BancoDanificado,

    /// <summary>
    /// Outro programa esta com o arquivo aberto ou travado: SQLITE_BUSY, SQLITE_LOCKED ou arquivo bloqueado ao abrir
    /// (antivirus, ferramenta de backup). Costuma passar sozinho (PARTIDA.md, estado banco-em-uso).
    /// </summary>
    BancoEmUso,

    /// <summary>
    /// A copia de seguranca anterior a migracao (DATA-MODEL 5.3) nao pode ser feita ou nao passou na verificacao (disco cheio, permissao,
    /// copia ruim). A migracao NAO foi aplicada: o banco e o user_version ficam intactos.
    /// </summary>
    CopiaPreMigracaoFalhou,
}

public sealed class FalhaDeMigracaoException : Exception
{
    public FalhaDeMigracaoException(MotivoFalhaMigracao motivo, string mensagem, int? versao = null, Exception? causa = null)
        : base(mensagem, causa)
    {
        Motivo = motivo;
        Versao = versao;
    }

    public MotivoFalhaMigracao Motivo { get; }

    public int? Versao { get; }
}
