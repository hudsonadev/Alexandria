using Alexandria.Domain;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Porta da extracao de texto por pagina (ARCHITECTURE 2.4, E5-1). Fica separada de <see cref="IExtratorTexto"/> (so inspecao) para que o
/// E5-1 nao quebre os fakes do E2; as duas sao implementadas pelo mesmo cliente do <c>Alexandria.Extractor</c>.
/// <para>
/// Forma: as paginas chegam por retorno de chamada, uma a uma, na ordem, enquanto o extrator le (nada fica acumulado). O resultado final diz se
/// terminou. O conteudo do PDF nunca vira excecao: pagina ruim chega como <see cref="SituacaoDaLeituraDaPagina.Falhou"/>, PDF que nao abre chega como
/// <see cref="InspecaoPdf"/> com classe diferente de Ok e zero paginas. Falha do proprio extrator (caiu, travou, saiu do protocolo) volta como
/// falha de <see cref="Resultado"/> com codigo de <c>CodigosDeErro.Extracao</c>; se ja houve paginas entregues, o <c>Detalhe</c> do erro e uma
/// <see cref="InterrupcaoDaExtracao"/> (insumo da recuperacao do E5-2). O cancelamento lanca <see cref="OperationCanceledException"/>.
/// </para>
/// </summary>
public interface IExtratorDePaginas
{
    /// <summary>Quem extraiu, para a versao do indice (ARCHITECTURE 4.7), ex.: <see cref="MotoresDeExtracao.Pdfium"/>.</summary>
    string Identificador { get; }

    Task<Resultado<ResumoDaExtracao>> ExtrairAsync(
        string caminhoPdf,
        OpcoesDeExtracao opcoes,
        Func<PaginaExtraida, CancellationToken, ValueTask> aoReceberPagina,
        CancellationToken ct);
}

/// <summary>
/// <paramref name="PrimeiraPagina"/> (1 a N) e <paramref name="PaginasAIgnorar"/> servem ao reinicio depois de uma queda (ARCHITECTURE 4.3):
/// o extrator nao entrega as paginas ignoradas nem as anteriores a primeira.
/// </summary>
public sealed record OpcoesDeExtracao(int PrimeiraPagina = 1, IReadOnlySet<int>? PaginasAIgnorar = null);

/// <summary>Extracao completa: a inspecao do documento, quantas paginas foram entregues e quem extraiu.</summary>
public sealed record ResumoDaExtracao(InspecaoPdf Inspecao, int PaginasEntregues, string Motor);

/// <summary>Detalhe de um erro de extracao que parou no meio (nunca carrega caminho nem texto de livro).</summary>
public sealed record InterrupcaoDaExtracao(int TotalPaginas, int PaginasEntregues, int UltimaPaginaEntregue);

/// <summary>Identificadores dos motores de extracao. O do PDFium acompanha a versao EXATA de PDFiumCore em Directory.Packages.props (um teste confere).</summary>
public static class MotoresDeExtracao
{
    public const string Pdfium = "pdfium-157.0.8100";
}
