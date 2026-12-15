using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// Correcao manual de titulo e autor (RF-003, DEC-006). O titulo nao pode ficar vazio; o autor vazio vira "sem autor".
/// Depois da edicao a fonte do livro e <see cref="FonteDosMetadados.Manual"/> e nenhuma leitura automatica a sobrescreve.
/// Falha esperada volta como <see cref="Resultado"/> (CodigosDeErro.Metadados, Catalogo e Persistencia); o livro devolvido e o gravado.
/// </summary>
public interface IEditarMetadados
{
    Task<Resultado<Livro>> ExecutarAsync(LivroId id, MetadadosEditaveis novos, CancellationToken ct);
}

/// <summary>O que o gestor pode corrigir no E2-5. Editora, ano e descricao entram quando a tela de edicao (E2-6) os pedir.</summary>
public sealed record MetadadosEditaveis(string? Titulo, string? Autor);
