namespace Alexandria.Application.Backup;

/// <summary>PDF que o banco conhece (book_file): caminho relativo a dados\ (sempre com '/'), tamanho e SHA-256 gravados na importacao.</summary>
public sealed record ArquivoDoInventario(string CaminhoRelativo, long TamanhoEmBytes, string Sha256);

/// <summary>Inventario de um arquivo de banco (o snapshot): versao do esquema, contagens e PDFs esperados.</summary>
public sealed record InventarioDoBanco(int VersaoDoEsquema, ContagensDoBackup Contagens, IReadOnlyList<ArquivoDoInventario> Arquivos);

/// <summary>Problemas achados nas checagens de integridade; lista vazia significa que esta tudo certo.</summary>
public sealed record ResultadoDeIntegridade(IReadOnlyList<string> Problemas)
{
    public bool Integro => Problemas.Count == 0;
}

/// <summary>
/// Porta do banco para o backup (ARCHITECTURE 2.7): so o que o backup precisa. Os tres metodos que recebem um arquivo trabalham sobre a
/// COPIA, nunca sobre o banco em uso. Falhas lancam excecao (<see cref="Persistencia.FalhaDePersistenciaException"/> ou a do provedor);
/// quem orquestra as traduz no codigo <c>backup_*</c>.
/// </summary>
public interface IBancoDeDados
{
    /// <summary>Copia consistente do banco EM USO para um arquivo novo (que nao pode existir), sem -wal nem -shm. Nao bloqueia gravacoes.</summary>
    Task CriarSnapshotAsync(string arquivoDestino, CancellationToken ct);

    /// <summary>integrity_check, foreign_key_check, integrity-check do FTS5 e a identidade do arquivo (application_id).</summary>
    Task<ResultadoDeIntegridade> VerificarIntegridadeAsync(string arquivoBanco, CancellationToken ct);

    Task<InventarioDoBanco> LerInventarioAsync(string arquivoBanco, CancellationToken ct);

    /// <summary>
    /// Contagens do banco EM USO (livros, marcadores, destaques e notas), para a tela "atual x backup" (E6-3). Leitura curta numa conexao
    /// propria: nao escreve e, em WAL, nao bloqueia quem escreve.
    /// </summary>
    Task<ContagensDoBackup> ContarEmUsoAsync(CancellationToken ct);
}
