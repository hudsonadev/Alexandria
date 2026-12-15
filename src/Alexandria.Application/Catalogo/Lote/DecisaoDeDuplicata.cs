using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>O que fazer com um PDF cujo conteudo (hash) ja esta na biblioteca (DEC-003, tela estante-duplicata).</summary>
public enum AcaoDeDuplicata
{
    /// <summary>Nao importar (padrao do dialogo e politica segura quando ninguem decide).</summary>
    Pular,

    /// <summary>"Importar outra copia": cria um segundo livro e um segundo arquivo gerenciado.</summary>
    ImportarOutraCopia,
}

/// <summary>Resposta do usuario: a acao e se vale tambem para os outros repetidos do lote ("Fazer o mesmo com os outros").</summary>
public readonly record struct DecisaoDeDuplicata(AcaoDeDuplicata Acao, bool AplicarAosDemais = false);

/// <summary>
/// Porta implementada pelo Desktop (dialogo "ja esta na biblioteca"). O lote fica no estado
/// <see cref="EstadoDoLote.AguardandoDecisao"/> ate a resposta. Cancelar o <paramref name="ct"/> encerra o lote.
/// </summary>
public interface IResolvedorDeDuplicata
{
    /// <param name="existente">O livro que ja esta na biblioteca com o mesmo conteudo.</param>
    /// <param name="novoCaminho">O arquivo que o usuario quer importar.</param>
    /// <param name="restantesNoLote">Quantos arquivos ainda faltam depois deste (nem todos serao repetidos).</param>
    Task<DecisaoDeDuplicata> ResolverAsync(Livro existente, string novoCaminho, int restantesNoLote, CancellationToken ct);
}
