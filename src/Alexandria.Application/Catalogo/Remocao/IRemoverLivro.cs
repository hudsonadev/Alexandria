using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// Remove um livro da biblioteca (RF-026). Ordem segura: primeiro o banco (uma transacao, cascata), so depois o arquivo.
/// <list type="bullet">
/// <item>Livro inexistente (ou ja removido): falha <c>livro_nao_encontrado</c>, sem tocar em nada (idempotente).</item>
/// <item>Banco falhou: <c>falha_ao_remover</c>; o livro e o arquivo ficam como estavam.</item>
/// <item>Cancelamento antes do commit: <see cref="OperationCanceledException"/> e nada muda. Depois do commit o livro ja saiu e o
/// passo da Lixeira termina mesmo com cancelamento, para o resultado refletir o que de fato aconteceu.</item>
/// <item>Lixeira falhou: sucesso com <see cref="RelatorioRemocao.Pdf"/> = NaoFoiParaALixeira e o aviso tipado; o PDF fica na pasta.</item>
/// </list>
/// </summary>
public interface IRemoverLivro
{
    Task<Resultado<RelatorioRemocao>> ExecutarAsync(LivroId id, ModoRemocao modo, CancellationToken ct);
}

/// <summary>Titulo e contagens para o dialogo "Remover" ("3 destaques e 1 nota"), antes de o gestor confirmar. Nao altera nada.</summary>
public interface IPrevisaoRemocao
{
    Task<Resultado<PrevisaoDeRemocao>> ExecutarAsync(LivroId id, CancellationToken ct);
}
