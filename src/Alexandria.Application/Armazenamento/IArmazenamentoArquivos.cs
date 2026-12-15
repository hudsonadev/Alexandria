using Alexandria.Domain;

namespace Alexandria.Application.Armazenamento;

/// <summary>
/// Arquivo copiado para a area de staging (fora de dados\livros) e ja com o SHA-256 calculado.
/// O caminho nao e exposto: o armazenamento o deriva do identificador. Valores forjados sao recusados.
/// </summary>
public sealed record ArquivoEmStaging(Guid Identificador, HashSha256 Hash, long TamanhoBytes);

/// <summary>
/// Toda operacao em arquivo da biblioteca passa por aqui (ARCHITECTURE 2.7 e 6.5). Falhas esperadas voltam
/// como <see cref="Resultado"/> com codigo tipado e mensagem sem caminho absoluto. O cancelamento e
/// sinalizado por <see cref="OperationCanceledException"/> depois de limpar o staging.
/// </summary>
public interface IArmazenamentoArquivos
{
    /// <summary>
    /// Passo 1 da importacao (ARCHITECTURE 4.1): a origem existe e e legivel, termina em .pdf, tem mais de 0 byte e a
    /// assinatura <c>%PDF-</c> aparece nos primeiros 1.024 bytes. Nao copia nada. Falhas: origem_* (ver o catalogo),
    /// extensao_invalida, arquivo_vazio e nao_e_pdf.
    /// </summary>
    Task<Resultado> ValidarOrigemPdfAsync(string origem, CancellationToken ct);

    /// <summary>Copia a origem para o staging lendo uma vez so e calculando o SHA-256 na mesma passada.</summary>
    Task<Resultado<ArquivoEmStaging>> CopiarParaStagingAsync(string origem, IProgress<long>? bytes, CancellationToken ct);

    /// <summary>Move o staging, atomicamente, para livros/&lt;id&gt;/&lt;nome-saneado&gt;.pdf e devolve o caminho relativo.</summary>
    Task<Resultado<string>> ConfirmarAsync(ArquivoEmStaging staging, LivroId id, string nomeOriginal, CancellationToken ct);

    /// <summary>
    /// Caminho absoluto do staging, para o extrator ler (somente leitura). So vale para um staging criado por este
    /// armazenamento e ainda existente; valor forjado ou ja descartado falha com staging_inexistente.
    /// </summary>
    Resultado<string> ResolverCaminhoDoStaging(ArquivoEmStaging staging);

    /// <summary>Apaga o staging. Idempotente.</summary>
    Task DescartarStagingAsync(ArquivoEmStaging staging);

    /// <summary>Apaga os .part de staging que nao pertencem a uma copia em andamento neste processo. Devolve quantos.</summary>
    Task<int> LimparStagingOrfaoAsync(CancellationToken ct);

    /// <summary>Valida o caminho relativo (6.5) e devolve o absoluto. Nunca segue ponto de reanalise.</summary>
    Resultado<string> ResolverCaminho(string caminhoRelativo);

    bool Existe(string caminhoRelativo);

    /// <summary>Envia o PDF para a Lixeira do Windows. Nunca apaga em definitivo como alternativa.</summary>
    Task<Resultado> EnviarParaLixeiraAsync(string caminhoRelativo, CancellationToken ct);

    /// <summary>Apagamento definitivo (ex.: desfazer uma importacao cujo banco falhou). Idempotente.</summary>
    Task<Resultado> ApagarDefinitivamenteAsync(string caminhoRelativo, CancellationToken ct);

    long EspacoLivreBytes();
}
