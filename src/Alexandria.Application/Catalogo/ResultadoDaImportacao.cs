using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

public enum DesfechoDaImportacao
{
    /// <summary>O livro entrou: arquivo gerenciado e linhas no banco.</summary>
    Importado,

    /// <summary>Ja existe livro com o mesmo conteudo (hash). Nada foi copiado nem gravado; a decisao do usuario e do E2-4.</summary>
    Duplicata,
}

/// <summary>
/// Desfecho de sucesso da importacao de um livro. Em <see cref="DesfechoDaImportacao.Importado"/>, <see cref="Livro"/>
/// e o livro novo; em <see cref="DesfechoDaImportacao.Duplicata"/>, e o livro que ja estava na biblioteca.
/// </summary>
public sealed record ResultadoDaImportacao(DesfechoDaImportacao Desfecho, Livro Livro);
