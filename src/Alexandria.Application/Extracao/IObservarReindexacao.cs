namespace Alexandria.Application.Extracao;

/// <summary>
/// O andamento da reindexacao em segundo plano, so para quem observa (o Leitor, E5-5/A-07). <see cref="ProgressoMudou"/> dispara NA THREAD DA FILA: quem tem
/// tela volta para a thread da interface antes de tocar nela, e desassina quando nao precisa mais (o servico vive o app inteiro).
/// </summary>
public interface IObservarReindexacao
{
    /// <summary>Cada mudanca de fase, de livro ou de pagina. Dispara na thread da fila.</summary>
    event EventHandler<ProgressoDaReindexacao>? ProgressoMudou;

    /// <summary>O ultimo relato (nulo antes de a fila comecar).</summary>
    ProgressoDaReindexacao? Ultimo { get; }
}
