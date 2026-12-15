namespace Alexandria.Domain;

/// <summary>Ultima posicao de leitura do livro (reading_progress).</summary>
public sealed class PosicaoLeitura
{
    public LivroId LivroId { get; }
    public NumeroPagina Pagina { get; }
    /// <summary>Fracao da altura da pagina que esta no topo da janela, em [0,1].</summary>
    public double FracaoDaPagina { get; }
    public ModoZoom Zoom { get; }
    public DateTimeOffset AtualizadaEm { get; }

    public PosicaoLeitura(LivroId livroId, NumeroPagina pagina, double fracaoDaPagina, ModoZoom zoom, DateTimeOffset atualizadaEm)
    {
        if (!double.IsFinite(fracaoDaPagina) || fracaoDaPagina < 0 || fracaoDaPagina > 1)
            throw new ArgumentOutOfRangeException(nameof(fracaoDaPagina), fracaoDaPagina, "Esperado valor em [0,1].");

        LivroId = Guarda.LivroValido(livroId, nameof(livroId));
        Pagina = Guarda.PaginaValida(pagina, nameof(pagina));
        FracaoDaPagina = fracaoDaPagina;
        Zoom = zoom;
        AtualizadaEm = atualizadaEm;
    }
}
