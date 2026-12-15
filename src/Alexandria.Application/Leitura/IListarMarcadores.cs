using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Os marcadores do livro, ordenados por pagina, e as contagens do painel (so leitura). Falhas esperadas: <c>livro_nao_encontrado</c>
/// e <c>falha_ao_ler</c>. Abrir o livro (<see cref="IAbrirLivroParaLeitura"/>) ja traz o mesmo conjunto.
/// </summary>
public interface IListarMarcadores
{
    Task<Resultado<MarcasDoLivro>> ExecutarAsync(LivroId livro, CancellationToken ct);
}
