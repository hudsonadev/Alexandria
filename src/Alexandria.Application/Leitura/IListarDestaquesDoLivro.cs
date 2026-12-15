using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Os destaques do livro para o leitor (so leitura), em ordem estavel (pagina, criacao, id). Falhas esperadas: <c>livro_nao_encontrado</c>
/// e <c>falha_ao_ler</c>. O painel do E4-3 usa a mesma lista (citacao e pagina estao em cada <see cref="Destaque"/>).
/// </summary>
public interface IListarDestaquesDoLivro
{
    Task<Resultado<DestaquesDoLivro>> ExecutarAsync(LivroId livro, CancellationToken ct);
}
