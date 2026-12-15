using Alexandria.Domain;

namespace Alexandria.Application.Backup;

/// <summary>
/// Um motivo pelo qual o pacote nao serve. <see cref="Entrada"/> e o nome da entrada do ZIP (relativo, ex.: <c>livros/ab/x.pdf</c>) ou null
/// quando o problema e do pacote inteiro; nome de entrada hostil nunca e repetido aqui (vira "#N", a posicao no ZIP). Nenhum caminho absoluto.
/// </summary>
public sealed record ProblemaDoBackup(string? Entrada, string Descricao)
{
    public override string ToString() => Entrada is null ? Descricao : $"{Entrada}: {Descricao}";
}

/// <summary>Resultado de uma verificacao que conseguiu rodar. <see cref="Integro"/> = nenhum problema.</summary>
/// <param name="Problemas">Os primeiros problemas achados (a lista e limitada).</param>
/// <param name="ProblemasOmitidos">Quantos problemas alem dos listados foram achados.</param>
/// <param name="Entradas">Quantas entradas o pacote declara (inclui o manifesto).</param>
/// <param name="BytesVerificados">Bytes de entradas relidos e conferidos (descomprimidos).</param>
public sealed record RelatorioDeVerificacao(IReadOnlyList<ProblemaDoBackup> Problemas, int ProblemasOmitidos, int Entradas, long BytesVerificados)
{
    public bool Integro => Problemas.Count == 0;
}

/// <summary>
/// Verificacao profunda de um arquivo <c>.alexandria-backup</c> (E6-2; reutilizada pela inspecao do E6-3). Reabre o ZIP, confere cada entrada
/// (nome, tamanho e SHA-256 em fluxo) contra o manifesto, confere o proprio manifesto e roda as checagens de integridade no banco extraido
/// (sempre numa pasta temporaria do aplicativo; nunca confia em nome de entrada para escolher caminho em disco).
///
/// Contrato: <see cref="Resultado{T}.Sucesso"/> significa "a verificacao rodou": o pacote pode ter problemas (ver
/// <see cref="RelatorioDeVerificacao.Integro"/>), inclusive ser vazio, truncado ou nao ser um ZIP. <see cref="Resultado.Falhou"/> so quando a
/// verificacao nao pode rodar: arquivo inacessivel, pasta temporaria indisponivel (<c>backup_verificacao_falhou</c>) ou sem espaco para
/// extrair o banco (<c>backup_sem_espaco</c>). Cancelamento lanca <see cref="OperationCanceledException"/>. Nada e gravado fora da pasta
/// temporaria do aplicativo, e ela fica limpa ao final.
/// </summary>
public interface IVerificarBackup
{
    Task<Resultado<RelatorioDeVerificacao>> ExecutarAsync(string arquivoBackup, IProgress<ProgressoBackup>? progresso, CancellationToken ct);
}
