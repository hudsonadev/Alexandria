using Alexandria.Domain;

namespace Alexandria.Application.Backup;

/// <summary>
/// Reinicia o processo do aplicativo para que a restauracao agendada seja concluida na partida (ARCHITECTURE 5.5, "por que reiniciar").
/// A implementacao real e do E6-5/Desktop; a Application so conhece o contrato.
///
/// QUANDO chamar: so depois de <see cref="IRestaurarBackup.ExecutarAsync"/> devolver sucesso (o diario ja esta gravado) e depois de a interface
/// terminar o que precisa guardar (posicao de leitura pendente, nota em edicao) e fechar o leitor.
///
/// Contrato de <see cref="Reiniciar"/>: sucesso = o novo processo FOI INICIADO e este deve encerrar logo em seguida; nao deve trocar nada
/// nem tocar em <c>dados\</c>. ATENCAO ao iniciar o novo processo: ele precisa adquirir a instancia unica (ARCHITECTURE 5.2), que este
/// processo ainda segura. O novo processo deve esperar este terminar (ou este deve soltar a instancia antes de iniciar o outro); senao o
/// novo se enxerga como "segunda instancia", avisa o atual e sai, e o usuario fica sem aplicativo aberto.
///
/// Falha = nada foi iniciado: o aplicativo continua aberto, a restauracao continua AGENDADA e a interface deve dizer, com palavras do
/// usuario, "feche e abra o ALEXANDRIA para concluir a restauracao" e oferecer desistir (<see cref="IRestaurarBackup.CancelarAgendadaAsync"/>).
/// Nunca finja que reiniciou: enquanto o processo atual vive, a biblioteca mostrada ainda e a antiga.
/// </summary>
public interface IReiniciadorDoApp
{
    Resultado Reiniciar();
}
