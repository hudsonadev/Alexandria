namespace Alexandria.Application.Backup;

/// <summary>Etapa unificada do backup e da restauracao, na ordem em que acontecem (a etapa nunca volta). Cada tipo usa as suas quatro.</summary>
public enum EtapaDaOperacao
{
    // Backup
    Snapshot,
    Empacotando,
    Verificando,
    Concluindo,

    // Restauracao (preparo)
    Inspecionando,
    VerificandoBanco,
    Extraindo,
    Conferindo,
}

/// <summary>
/// Andamento para a tela (E6-5): o mesmo formato para backup e restauracao. <see cref="Atual"/> de <see cref="Total"/> conta arquivos
/// (ou 0 de 1 e 1 de 1 nas etapas sem contagem); <see cref="BytesProcessados"/> de <see cref="BytesTotais"/> conta bytes DA ETAPA (cada
/// etapa recomeca do zero). A etapa nunca volta e os numeros nao diminuem dentro da etapa.
/// </summary>
public sealed record ProgressoDaOperacao(
    TipoDeOperacaoDeBackup Tipo, EtapaDaOperacao Etapa, int Atual, int Total, long BytesProcessados, long BytesTotais)
{
    /// <summary>Numero da etapa (1 a <see cref="TotalDeEtapas"/>) para "etapa 2 de 4".</summary>
    public int NumeroDaEtapa => (int)Etapa % 4 + 1;

    public int TotalDeEtapas => 4;

    /// <summary>Andamento da etapa de 0 a 1: por bytes quando a etapa conhece o total, senao por arquivos.</summary>
    public double FracaoDaEtapa =>
        BytesTotais > 0 ? Math.Clamp((double)BytesProcessados / BytesTotais, 0, 1)
        : Total > 0 ? Math.Clamp((double)Atual / Total, 0, 1)
        : 0;

    public static ProgressoDaOperacao De(ProgressoBackup p) =>
        new(TipoDeOperacaoDeBackup.Backup, (EtapaDaOperacao)(int)p.Etapa, p.Atual, p.Total, p.BytesProcessados, p.BytesTotais);

    public static ProgressoDaOperacao De(ProgressoDaRestauracao p) =>
        new(TipoDeOperacaoDeBackup.Restauracao, (EtapaDaOperacao)(4 + (int)p.Etapa), p.Atual, p.Total, p.BytesProcessados, p.BytesTotais);
}
