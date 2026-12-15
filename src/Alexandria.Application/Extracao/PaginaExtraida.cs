namespace Alexandria.Application.Extracao;

/// <summary>Como terminou a leitura de UMA pagina pelo extrator (nao e a classe do texto: essa e <see cref="ClasseDaPagina"/>).</summary>
public enum SituacaoDaLeituraDaPagina
{
    /// <summary>O PDFium abriu a pagina e devolveu o texto (que pode ser vazio).</summary>
    Ok,

    /// <summary>O PDFium nao abriu a pagina ou a leitura lancou excecao. O texto vem vazio; o detalhe tecnico e um codigo curto.</summary>
    Falhou,
}

/// <summary>
/// Indicadores baratos que o extrator mede junto com o texto (ARCHITECTURE 4.4). Nao e a classificacao: a classe da pagina
/// e decidida no app, em <see cref="ClassificadorDeTexto"/>, a partir do texto e destes indicadores.
/// </summary>
/// <param name="Caracteres">Quantos caracteres o PDFium contou na pagina (antes do corte por limite, se houve).</param>
/// <param name="Imagens">Quantos objetos de imagem a pagina tem no nivel superior (indicio de pagina digitalizada). Nao conta imagens dentro de formularios.</param>
/// <param name="Truncada">O texto passou de <see cref="Protocolo.ProtocoloDoExtrator.LimiteDeCaracteresPorPagina"/> e foi cortado no limite (nunca em silencio: este indicador sobe).</param>
/// <param name="Milissegundos">Tempo que o extrator gastou nesta pagina.</param>
public sealed record IndicadoresDaPagina(int Caracteres, int Imagens, bool Truncada, int Milissegundos);

/// <summary>Uma pagina como o extrator a entrega: texto BRUTO (sem normalizar), numero fisico (1 a N) e indicadores.</summary>
public sealed record PaginaExtraida(
    int Numero,
    SituacaoDaLeituraDaPagina Situacao,
    string TextoBruto,
    IndicadoresDaPagina Indicadores,
    string? DetalheTecnico = null);
