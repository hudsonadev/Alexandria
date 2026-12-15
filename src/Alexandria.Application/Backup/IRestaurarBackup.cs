using Alexandria.Domain;

namespace Alexandria.Application.Backup;

/// <summary>
/// Restauracao, parte "pedir" (ARCHITECTURE 2.6 e 5.5, passos 2 e 3): prepara e verifica a restauracao em area separada
/// (<see cref="IPrepararRestauracao"/>) e grava o DIARIO <c>temp\restauracao-&lt;guid&gt;\diario.json</c> com o estado <c>pronto-para-trocar</c>.
/// NAO troca nada: <c>dados\</c>, <c>config.json</c> e o banco aberto ficam como estao. O resultado diz "reinicie para concluir"; a troca,
/// a verificacao e a limpeza sao da rotina de recuperacao que roda no INICIO da proxima partida, antes de qualquer abertura de banco.
///
/// Falhas esperadas: <see cref="Resultado.Falhou"/> com os codigos <c>restauracao_*</c> do preparo, ou <c>restauracao_nao_agendada</c> se
/// o diario nao pode ser gravado (a area e apagada: nada fica pela metade). Cancelamento (<see cref="OperationCanceledException"/>) vale
/// ate o instante em que o diario fica gravado; depois disso a restauracao esta agendada e a chamada devolve sucesso.
/// Pedir outra restauracao antes de reiniciar SUBSTITUI a anterior (a mais nova vence; a area da anterior e apagada).
/// </summary>
public interface IRestaurarBackup
{
    Task<Resultado<RestauracaoAgendada>> ExecutarAsync(string arquivoBackup, IProgress<ProgressoDaRestauracao>? progresso, CancellationToken ct);

    /// <summary>
    /// Desiste de uma restauracao agendada e ainda nao iniciada (diario <c>pronto-para-trocar</c>): apaga a area e o diario; <c>dados\</c> nao
    /// e tocado. Idempotente: se nao ha o que desistir, devolve sucesso. Se a troca ja comecou (so acontece na partida), nao ha o que cancelar.
    /// </summary>
    Task<Resultado> CancelarAgendadaAsync(Guid id, CancellationToken ct);
}
