namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Pastas que a tela de erro abre no Explorer. O caminho absoluto nunca sobe para o ViewModel nem para a tela: o ViewModel pede "a pasta do
/// livro" pelo caminho relativo da biblioteca e o Explorer (<c>IExploradorDeArquivos.AbrirPasta</c>) recebe o resultado.
/// </summary>
public interface IPastasDoLeitor
{
    /// <summary>
    /// A pasta do livro (<c>dados\livros\&lt;id&gt;\</c>) se ela existe; senão a pasta <c>dados\livros\</c>; nulo se o caminho relativo é inválido.
    /// </summary>
    string? PastaParaAbrirDoLivro(string caminhoRelativo);

    /// <summary><c>%LOCALAPPDATA%\ALEXANDRIA\logs</c> (já criada pela partida).</summary>
    string PastaDeLogs { get; }
}
