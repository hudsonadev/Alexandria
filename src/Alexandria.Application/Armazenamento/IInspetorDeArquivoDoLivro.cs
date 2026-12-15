using Alexandria.Domain;

namespace Alexandria.Application.Armazenamento;

/// <summary>
/// O que se ve de um PDF gerenciado sem le-lo: tamanho e data da ultima gravacao (UTC, com precisao de milissegundo, a mesma do banco).
/// </summary>
public sealed record ObservacaoDoArquivo(long TamanhoBytes, DateTimeOffset ModificadoEmUtc);

/// <summary>
/// Olhar e medir o PDF de um livro (E7-5, arquivo alterado). Separado de <see cref="IArmazenamentoArquivos"/> porque so le: nunca copia,
/// move nem apaga. O caminho e sempre o RELATIVO da biblioteca (validado como em <see cref="IArmazenamentoArquivos.ResolverCaminho"/>).
/// </summary>
public interface IInspetorDeArquivoDoLivro
{
    /// <summary>
    /// Tamanho e data do arquivo, so com metadados (barato, sem abrir o conteudo). Nulo se o arquivo nao existe, o caminho e recusado ou o
    /// sistema de arquivos nao deixa olhar (nunca lanca por arquivo).
    /// </summary>
    ObservacaoDoArquivo? Observar(string caminhoRelativo);

    /// <summary>
    /// SHA-256 do conteudo, lido em blocos e CANCELAVEL entre os blocos (cancelar lanca <see cref="OperationCanceledException"/>). Nao ocupa a
    /// thread de quem chamou. Falhas de arquivo (sumiu, em uso, sem permissao, E/S) voltam como <see cref="Resultado"/> com
    /// <c>arquivo_ausente</c> ou <c>falha_de_arquivo</c>; nunca com caminho absoluto.
    /// </summary>
    Task<Resultado<HashSha256>> CalcularHashAsync(string caminhoRelativo, CancellationToken ct);
}
