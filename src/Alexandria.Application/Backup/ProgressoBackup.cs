namespace Alexandria.Application.Backup;

public enum EtapaDoBackup
{
    /// <summary>Copia consistente do banco (VACUUM INTO) e checagens da copia.</summary>
    Snapshot,

    /// <summary>Gravando o banco e os PDFs no pacote: <see cref="ProgressoBackup.Atual"/> de <see cref="ProgressoBackup.Total"/> arquivos.</summary>
    Empacotando,

    /// <summary>
    /// Verificacao profunda do pacote ja gravado (E6-2): cada entrada e relida e conferida contra o manifesto (<see cref="ProgressoBackup.Atual"/>
    /// de <see cref="ProgressoBackup.Total"/> entradas; bytes lidos do pacote) e o banco extraido passa pelas checagens de integridade.
    /// </summary>
    Verificando,

    /// <summary>Nome definitivo (renomeacao atomica do .partial). Depois dela o backup existe e nao se cancela mais.</summary>
    Concluindo,
}

/// <summary>
/// Andamento do backup. Monotonico: a etapa nunca volta (Snapshot, Empacotando, Verificando, Concluindo), <see cref="Atual"/> e os bytes
/// nunca diminuem dentro da etapa; cada etapa conta seus proprios bytes a partir de zero.
/// Nas etapas Snapshot e Concluindo, Atual/Total valem 0 de 1 e 1 de 1.
/// </summary>
public sealed record ProgressoBackup(EtapaDoBackup Etapa, int Atual, int Total, long BytesProcessados, long BytesTotais);
