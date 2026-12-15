namespace Alexandria.Application.Extracao;

/// <summary>
/// Limiares da classificacao de paginas e do livro. Todos configuraveis; os padroes sao propostas calibradas na amostra de 16 livros
/// (ver o relatorio do E5-1) e na PoC-2, nao verdades. Um teste confere os padroes contra a amostra.
/// <para>
/// Proporcoes sao calculadas sobre os caracteres que NAO sao espaco em branco, descontados os marcadores de hifen de quebra (U+FFFE,
/// U+FFFF, U+00AD) e os invisiveis benignos (U+200B, U+2060, U+FEFF): o PDFium emite U+FFFE em ate 1.964 pontos por livro e isso nao e lixo.
/// </para>
/// </summary>
public sealed record LimiaresDeClassificacao
{
    public static readonly LimiaresDeClassificacao Padrao = new();

    /// <summary>Menos que isto de letras e digitos (depois de normalizar) = pagina sem texto utilizavel (ARCHITECTURE 4.4; PoC-2: 5).</summary>
    public int MinimoDeLetrasEDigitos { get; init; } = 5;

    /// <summary>So paginas com pelo menos este numero de caracteres visiveis podem ser julgadas "lixo": pouca amostra nao prova nada.</summary>
    public int MinimoDeCaracteresParaJulgarLixo { get; init; } = 20;

    /// <summary>Acima desta proporcao de U+FFFD (substituicao) a pagina e lixo.</summary>
    public double MaximoDeProporcaoDeSubstituicao { get; init; } = 0.02;

    /// <summary>Acima desta proporcao de controle (C0/C1 exceto aspas U+0091 a U+0094, area privada e nao atribuidos) a pagina e lixo.</summary>
    public double MaximoDeProporcaoDeControle { get; init; } = 0.05;

    /// <summary>Abaixo desta proporcao de letras e digitos entre os caracteres visiveis a pagina e lixo (ruido de simbolos).</summary>
    public double MinimoDeProporcaoDeLetrasEDigitos { get; init; } = 0.25;

    /// <summary>
    /// Livro: MAIS que esta proporcao de paginas sem texto utilizavel (vazias, suspeitas de escaneadas e lixo) = <c>Parcial</c>
    /// (ARCHITECTURE 4.5, D5). Exatamente 50% ainda e <c>Ok</c>.
    /// </summary>
    public double ProporcaoDePaginasSemTextoParaParcial { get; init; } = 0.5;

    public void Validar()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(MinimoDeLetrasEDigitos);
        ArgumentOutOfRangeException.ThrowIfNegative(MinimoDeCaracteresParaJulgarLixo);
        Proporcao(MaximoDeProporcaoDeSubstituicao, nameof(MaximoDeProporcaoDeSubstituicao));
        Proporcao(MaximoDeProporcaoDeControle, nameof(MaximoDeProporcaoDeControle));
        Proporcao(MinimoDeProporcaoDeLetrasEDigitos, nameof(MinimoDeProporcaoDeLetrasEDigitos));
        Proporcao(ProporcaoDePaginasSemTextoParaParcial, nameof(ProporcaoDePaginasSemTextoParaParcial));
    }

    private static void Proporcao(double valor, string nome)
    {
        if (double.IsNaN(valor) || valor < 0 || valor > 1)
        {
            throw new ArgumentOutOfRangeException(nome, valor, "A proporcao deve estar entre 0 e 1.");
        }
    }
}
