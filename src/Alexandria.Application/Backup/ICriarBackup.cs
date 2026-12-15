using Alexandria.Domain;

namespace Alexandria.Application.Backup;

/// <summary>
/// Cria o pacote de backup (RF-025, ARCHITECTURE 2.6 e 5.4): um unico arquivo ZIP com o banco (snapshot consistente), os PDFs e o
/// manifesto. Falhas esperadas voltam como <see cref="Resultado"/> com um dos codigos <c>backup_*</c> (nada sobra na pasta de
/// destino); cancelamento e sinalizado por <see cref="OperationCanceledException"/> (padrao do projeto) e tambem nao deixa nada.
/// O pacote e gravado em <c>&lt;nome&gt;.partial</c>, verificado por inteiro (E6-2) e so entao renomeado, de forma atomica, para o nome
/// final: o arquivo final nunca existe pela metade. Cancelar e possivel ate o instante da renomeacao; depois dela o backup JA EXISTE e a
/// chamada devolve sucesso mesmo que o token tenha sido cancelado no meio tempo. PDF ausente no disco NAO e falha (D3): o backup
/// conclui e o aviso vem em <see cref="InfoBackup.Ausentes"/>.
/// </summary>
public interface ICriarBackup
{
    Task<Resultado<InfoBackup>> ExecutarAsync(string pastaDestino, IProgress<ProgressoBackup>? progresso, CancellationToken ct);
}
