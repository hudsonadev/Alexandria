namespace Alexandria.Application.Capas;

/// <summary>Onde a capa aparece (CAPA-DO-LIVRO 2.1): cada lugar tem altura fixa e uma faixa de largura.</summary>
public enum LugarDaCapa
{
    /// <summary>Grade da Estante: altura 168, largura 100 a 132, desenhada 120.</summary>
    Grade,

    /// <summary>Faixa Continuar: altura 144, largura 86 a 113, desenhada 100.</summary>
    Continuar,

    /// <summary>Miniatura em Editar informacoes: altura 101, largura 60 a 79, desenhada 72.</summary>
    Edicao,
}

/// <summary>Medidas de um <see cref="LugarDaCapa"/>, em pixels independentes de dispositivo.</summary>
public readonly record struct MedidasDoLugar(int Altura, int LarguraMinima, int LarguraMaxima, int LarguraDaDesenhada);

/// <summary>
/// Largura da capa = altura do lugar x razao da pagina (largura/altura), arredondada, presa entre o minimo e o maximo do lugar (CAPA-DO-LIVRO 2.1).
/// Calculo puro: a razao vem das dimensoes da miniatura (a imagem tem a proporcao da pagina com a rotacao aplicada).
/// </summary>
public static class MedidasDaCapa
{
    public static MedidasDoLugar Do(LugarDaCapa lugar) => lugar switch
    {
        LugarDaCapa.Grade => new(168, 100, 132, 120),
        LugarDaCapa.Continuar => new(144, 86, 113, 100),
        LugarDaCapa.Edicao => new(101, 60, 79, 72),
        _ => throw new ArgumentOutOfRangeException(nameof(lugar), lugar, null),
    };

    /// <summary>
    /// A largura da capa no lugar dado. Dimensoes invalidas (zero ou negativas) valem a largura da capa desenhada. Exemplo (grade): razao 0,705 = 118; 0,773 = 130;
    /// paisagem (razao 1,29) = 132 (e a imagem inteira cabe em Uniform).
    /// </summary>
    public static int Largura(LugarDaCapa lugar, int larguraDaImagem, int alturaDaImagem)
    {
        var medidas = Do(lugar);
        if (larguraDaImagem < 1 || alturaDaImagem < 1)
        {
            return medidas.LarguraDaDesenhada;
        }

        var ideal = (int)Math.Round((double)medidas.Altura * larguraDaImagem / alturaDaImagem, MidpointRounding.AwayFromZero);
        return Math.Clamp(ideal, medidas.LarguraMinima, medidas.LarguraMaxima);
    }

    /// <summary>
    /// A pagina e mais larga ou mais estreita que a faixa do lugar: a imagem nao preenche a caixa e deve ser mostrada inteira (Uniform), apoiada embaixo
    /// e centrada, sobre o fundo. Falso para dimensoes invalidas.
    /// </summary>
    public static bool ForaDaFaixa(LugarDaCapa lugar, int larguraDaImagem, int alturaDaImagem)
    {
        if (larguraDaImagem < 1 || alturaDaImagem < 1)
        {
            return false;
        }

        var medidas = Do(lugar);
        var ideal = (int)Math.Round((double)medidas.Altura * larguraDaImagem / alturaDaImagem, MidpointRounding.AwayFromZero);
        return ideal < medidas.LarguraMinima || ideal > medidas.LarguraMaxima;
    }
}
