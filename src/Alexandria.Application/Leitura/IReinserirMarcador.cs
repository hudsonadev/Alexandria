using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Desfazer a exclusao de um marcador (janela de 5 s do painel, LEITOR-ERROS 13.2): grava de volta o marcador com o MESMO id, a mesma
/// pagina e a data de criacao que ele tinha. Sem mudanca de esquema: a exclusao ja tinha sido gravada. Idempotente: se o marcador (ou
/// outro, na mesma pagina) ja esta no banco, e sucesso e nada muda. Nao confere se a pagina cabe no livro (um marcador "fora do livro"
/// tambem pode voltar). Devolve o conjunto ja atualizado. Falhas esperadas: <c>livro_nao_encontrado</c> e <c>falha_ao_gravar</c>.
/// </summary>
public interface IReinserirMarcador
{
    Task<Resultado<MarcasDoLivro>> ExecutarAsync(LivroId livro, Guid marcadorId, NumeroPagina pagina, DateTimeOffset criadoEm, CancellationToken ct);
}
