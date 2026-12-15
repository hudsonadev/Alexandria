using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// Importacao em lote (ARCHITECTURE 2.1 e 4.1): fila sequencial de arquivos e/ou pastas. Falha de um item nunca aborta
/// o lote. Devolve falha <c>lote_em_andamento</c> se ja ha outro lote rodando.
/// </summary>
public interface IImportarLivros
{
    EstadoDoLote Estado { get; }

    /// <param name="caminhos">Arquivos e/ou pastas (PDFs diretamente na pasta, sem recursao).</param>
    /// <param name="duplicatas">Quem decide os repetidos; null = pular (politica segura).</param>
    /// <param name="progresso">Chamado de forma sincrona, na ordem dos fatos; a UI usa <c>Progress&lt;T&gt;</c>.</param>
    /// <param name="ct">Cancelamento cooperativo: o item corrente e desfeito, os outros nao comecam e o resumo parcial volta como sucesso.</param>
    Task<Resultado<ResumoDoLote>> ExecutarAsync(
        IReadOnlyList<string> caminhos, IResolvedorDeDuplicata? duplicatas, IProgress<ProgressoDoLote>? progresso, CancellationToken ct);
}
