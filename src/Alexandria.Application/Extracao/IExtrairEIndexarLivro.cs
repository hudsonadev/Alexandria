using Alexandria.Domain;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Extrai e indexa o texto de um livro que JA esta na biblioteca (ARCHITECTURE 2.4; base da reindexacao do E5-5). Le o PDF gerenciado, extrai,
/// normaliza, classifica e troca o indice do livro numa UNICA transacao (BEGIN IMMEDIATE): cancelar ou falhar em qualquer ponto deixa o indice
/// antigo intacto. Anotacoes, marcadores e posicao nunca sao tocados.
/// <para>
/// Falha do EXTRATOR nao e falha desta operacao: o livro recebe <c>ExtracaoFalhou</c> (e pode ser reindexado depois) e o resultado e de sucesso. Excecao: se o livro
/// ja tinha texto indexado (<c>Ok</c> ou <c>Parcial</c>), um extrator que falha agora NAO apaga o indice que funciona (ARCHITECTURE 4.7: o livro mantem o
/// indice antigo); <see cref="ResultadoDaIndexacao.IndiceAnteriorMantido"/> avisa. So a FALHA do extrator preserva o indice: uma leitura que termina bem e
/// nao acha texto algum (<c>Ok</c> ou <c>Parcial</c> passando a <c>SemCamadaDeTexto</c>) e a verdade atual do PDF e SUBSTITUI o indice antigo por vazio (regra do E5-3,
/// mantida no E5-5). Falha desta operacao (resultado de falha): livro inexistente
/// (<c>livro_nao_encontrado</c>), PDF ausente ou caminho invalido (<c>arquivo_ausente</c>, <c>caminho_invalido</c>) e banco que recusou (<c>falha_ao_gravar</c>).
/// O cancelamento lanca <see cref="OperationCanceledException"/>.
/// </para>
/// </summary>
public interface IExtrairEIndexarLivro
{
    Task<Resultado<ResultadoDaIndexacao>> ExecutarAsync(LivroId id, IProgress<ProgressoExtracao>? progresso, CancellationToken ct);
}

/// <summary>
/// O que ficou gravado (ou mantido) para o livro. <see cref="Situacao"/> e a do livro depois da operacao. <see cref="Reinicios"/> diz quantas vezes
/// o extrator precisou ser reiniciado.
/// </summary>
public sealed record ResultadoDaIndexacao(
    SituacaoTexto Situacao,
    int PaginasComTexto,
    int PaginasFalhas,
    int TotalDePaginas,
    int Reinicios,
    bool IndiceAnteriorMantido);
