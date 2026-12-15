using Alexandria.Domain;

namespace Alexandria.Application.Backup;

/// <summary>
/// Inspecao RAPIDA de um arquivo <c>.alexandria-backup</c> escolhido pela pessoa (ARCHITECTURE 5.5, passo 1; tela estante-restaurar).
/// Le so o diretorio central do ZIP e o manifesto (nenhum PDF, nenhum dado do banco do pacote) e devolve o que a tela precisa: versao do
/// aplicativo que gerou, data, formato, esquema, contagens do backup e as contagens ATUAIS da biblioteca, mais os avisos (ausentes e
/// divergentes). NAO confere SHA-256 nem integridade do banco: isso e o preparo (<see cref="IPrepararRestauracao"/>).
///
/// Recusas (<see cref="Resultado.Falhou"/>, codigo em <c>CodigosDeErro.Restauracao</c>, mensagem sem caminho absoluto e sem repetir nome de
/// entrada hostil): arquivo inacessivel, nao e ZIP/nao e backup, vazio, manifesto ausente ou invalido, formato desconhecido, esquema MAIS NOVO
/// que o do aplicativo, e pacote hostil (nome de entrada inseguro ou duplicado, fora do layout, link simbolico, atributos estranhos, ZIP-bomb).
/// Backup de esquema mais antigo e aceito (sera migrado no preparo). Cancelamento lanca <see cref="OperationCanceledException"/>.
/// Nunca escreve em disco.
/// </summary>
public interface IInspecionarBackup
{
    Task<Resultado<InfoBackup>> ExecutarAsync(string arquivoBackup, CancellationToken ct);
}
