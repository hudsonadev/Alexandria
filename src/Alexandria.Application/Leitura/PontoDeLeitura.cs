using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Onde o leitor esta num livro: pagina fisica (a partir de 1), fracao da altura da pagina que esta no topo, em [0,1], e zoom
/// (ARCHITECTURE 3.4, regra 4). E o que o leitor sabe; o livro e o instante entram so na hora de gravar (<see cref="PosicaoLeitura"/>).
/// A rotacao do usuario nao faz parte (nao existe na UI).
/// </summary>
public readonly record struct PontoDeLeitura
{
    /// <summary>Primeira pagina, topo, ajustar: de onde um livro nunca aberto comeca.</summary>
    public static PontoDeLeitura Inicio => new(new NumeroPagina(1), 0, ModoZoom.Ajustar);

    public NumeroPagina Pagina { get; }

    public double Fracao { get; }

    public ModoZoom Zoom { get; }

    public PontoDeLeitura(NumeroPagina pagina, double fracao, ModoZoom zoom)
    {
        if (!double.IsFinite(fracao) || fracao < 0 || fracao > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(fracao), fracao, "Esperado valor em [0,1].");
        }

        Pagina = pagina;
        Fracao = fracao;
        Zoom = zoom;
    }
}
