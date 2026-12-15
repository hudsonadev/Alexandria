using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// O que a tela de erro do Leitor precisa saber do livro quando <see cref="IAbrirLivroParaLeitura"/> falha antes de entregar a sessao
/// (hoje, so <c>arquivo_ausente</c>): titulo e autor para a barra, o NOME do PDF (o fim do caminho relativo, nunca o caminho) para o texto
/// e o caminho relativo da biblioteca para "Abrir a pasta do livro". O caminho absoluto nunca sai da camada de armazenamento.
/// </summary>
/// <param name="Id">O livro.</param>
/// <param name="Titulo">Titulo do livro.</param>
/// <param name="Autor">Autor, se houver.</param>
/// <param name="NomeDoArquivo">Nome do PDF dentro da pasta da biblioteca (ex.: <c>meditacoes.pdf</c>).</param>
/// <param name="CaminhoRelativo">Caminho relativo da biblioteca (<c>livros/&lt;id&gt;/meditacoes.pdf</c>).</param>
/// <param name="TotalPaginas">Total de paginas registrado.</param>
/// <param name="PaginaGravada">A ultima pagina gravada; nulo se o livro nunca foi aberto.</param>
public sealed record IdentificacaoDoLivro(
    LivroId Id, string Titulo, string? Autor, string NomeDoArquivo, string CaminhoRelativo, int TotalPaginas, int? PaginaGravada)
{
    public static IdentificacaoDoLivro De(Livro livro, int? paginaGravada) =>
        new(livro.Id, livro.Titulo, livro.Autor, NomeDoPdf(livro.ArquivoRelativo), livro.ArquivoRelativo, livro.TotalPaginas, paginaGravada);

    /// <summary>O fim do caminho relativo (separadores / ou \).</summary>
    public static string NomeDoPdf(string caminhoRelativo)
    {
        var ultimo = caminhoRelativo.LastIndexOfAny(['/', '\\']);
        return ultimo < 0 ? caminhoRelativo : caminhoRelativo[(ultimo + 1)..];
    }
}

/// <summary>
/// Le a identificacao do livro (tela de erro do Leitor, T-1). Nao altera nada, nao confere o arquivo. Falhas esperadas:
/// <c>livro_nao_encontrado</c> e <c>falha_ao_ler</c>.
/// </summary>
public interface IIdentificarLivro
{
    Task<Resultado<IdentificacaoDoLivro>> ExecutarAsync(LivroId id, CancellationToken ct);
}
