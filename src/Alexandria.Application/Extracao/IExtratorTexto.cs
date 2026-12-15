using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Porta do extrator de PDF (ARCHITECTURE 2.4). Neste incremento so existe a inspecao; a extracao de paginas
/// entra no E5. O conteudo do PDF nunca vira excecao: PDF ruim e uma <see cref="ClasseDoPdf"/> num resultado de sucesso.
/// Falha do proprio extrator (caiu, travou, nao iniciou) volta como <see cref="Resultado"/> de falha com codigo de
/// <see cref="CodigosDeErro.Extracao"/>. O cancelamento lanca <see cref="OperationCanceledException"/>.
/// </summary>
public interface IExtratorTexto
{
    Task<Resultado<InspecaoPdf>> InspecionarAsync(string caminhoPdf, CancellationToken ct);
}
