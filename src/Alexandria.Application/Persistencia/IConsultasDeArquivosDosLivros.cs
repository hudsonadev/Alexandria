using Alexandria.Domain;

namespace Alexandria.Application.Persistencia;

/// <summary>Onde o PDF de um livro deve estar (caminho RELATIVO a <c>dados\</c>) e o titulo para mostrar quando ele nao esta.</summary>
public sealed record ArquivoDoLivro(LivroId Id, string Titulo, string ArquivoRelativo);

/// <summary>Leitura do cadastro de arquivos dos livros (E6-5): so para conferir se o PDF existe. Conexao propria de leitura; falha esperada lanca <see cref="FalhaDePersistenciaException"/>.</summary>
public interface IConsultasDeArquivosDosLivros
{
    /// <summary>Todos os livros, em ordem estavel (titulo, id).</summary>
    Task<IReadOnlyList<ArquivoDoLivro>> ListarAsync(CancellationToken ct);
}
