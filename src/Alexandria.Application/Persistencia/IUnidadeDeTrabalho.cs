namespace Alexandria.Application.Persistencia;

/// <summary>
/// Uma transacao de escrita (BEGIN IMMEDIATE). Sem <see cref="ConfirmarAsync"/>, o descarte desfaz tudo.
/// So existe uma por vez: quem pede a proxima espera a anterior terminar (ARCHITECTURE 2.7).
/// </summary>
public interface IUnidadeDeTrabalho : IAsyncDisposable
{
    IRepositorioLivros Livros { get; }

    IRepositorioPosicoes Posicoes { get; }

    IRepositorioMarcadores Marcadores { get; }

    IRepositorioDestaques Destaques { get; }

    IRepositorioNotas Notas { get; }

    /// <summary>O indice de texto (E5-2): trocar o indice de um livro entra na mesma transacao que o resto.</summary>
    IIndiceTexto Indice { get; }

    /// <summary>Confirma (COMMIT). Verifica o cancelamento ANTES do commit; depois de comecar, o commit nao e interrompido.</summary>
    Task ConfirmarAsync(CancellationToken ct);
}

public interface IFabricaDeUnidadeDeTrabalho
{
    /// <summary>Abre a conexao de escrita (serializada) e inicia a transacao.</summary>
    Task<IUnidadeDeTrabalho> CriarAsync(CancellationToken ct);
}
