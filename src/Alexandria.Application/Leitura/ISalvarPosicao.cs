using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Grava a posicao de leitura do livro (upsert) e, na mesma transacao curta, atualiza <c>last_read_at</c>: cada gravacao e uma
/// "leitura" (DATA-MODEL 2.7), e e dela que a Estante tira a faixa Continuar e o "Lido hoje, 15:12". O instante vem do
/// <see cref="TimeProvider"/> e nunca fica antes da importacao do livro (se o relogio voltou, sobe ate a data de importacao).
/// Quem chama a toda hora (o viewer manda ate 4 eventos por segundo) usa <see cref="GravadorDePosicao"/>, que coalesce.
/// Falhas esperadas: <c>livro_nao_encontrado</c> (removido enquanto lia), <c>leitor_posicao_invalida</c> (pagina maior que o
/// total) e <c>falha_ao_gravar</c> (o banco recusou; nada foi gravado).
/// </summary>
public interface ISalvarPosicao
{
    Task<Resultado> ExecutarAsync(LivroId livro, PontoDeLeitura ponto, CancellationToken ct);
}
