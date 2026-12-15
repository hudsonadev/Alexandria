using Alexandria.Domain;

namespace Alexandria.Desktop.Estante;

/// <summary>Cores de uma capa gerada (nao ha imagem externa: a capa e tipografica, como no prototipo).</summary>
public sealed record PaletaDeCapa(string Fundo, string Texto, bool Digitalizado)
{
    /// <summary>As 12 paletas do prototipo (design/alexandria/prototipo.html), pares fundo e texto.</summary>
    private static readonly (string Fundo, string Texto)[] Paletas =
    [
        ("#3d4a3a", "#e8e1cc"),
        ("#7a2e22", "#f0e2c8"),
        ("#c9b98f", "#2c2a24"),
        ("#1f3d5c", "#e9e4d4"),
        ("#d8cfb8", "#3a2d1c"),
        ("#4b3a5a", "#eee5d3"),
        ("#111111", "#d8c28a"),
        ("#e9e5dc", "#8c2b20"),
        ("#2e4b3f", "#efe7d2"),
        ("#5c4630", "#f1e6cf"),
        ("#9b2f24", "#f5ecd8"),
        ("#6b5a3a", "#f1e6cf"),
    ];

    public const int QuantidadeDePaletas = 12;

    /// <summary>Papel cinza e letra de maquina do PDF digitalizado (capa.scan do prototipo).</summary>
    public static PaletaDeCapa DeDigitalizado { get; } = new("#d9d4c7", "#5a564d", true);

    /// <summary>A mesma pessoa e o mesmo livro sempre recebem a mesma cor: a escolha vem dos bytes aleatorios do id.</summary>
    public static PaletaDeCapa Para(LivroId id) => PorIndice(IndiceDe(id.Valor.ToByteArray()));

    private static int IndiceDe(byte[] bytes)
    {
        // UUID v7: os primeiros bytes sao o relogio (quase iguais entre livros importados juntos); os ultimos sao aleatorios.
        var soma = 0u;
        for (var i = 10; i < bytes.Length; i++)
        {
            soma = soma * 31 + bytes[i];
        }

        return (int)(soma % QuantidadeDePaletas);
    }

    private static PaletaDeCapa PorIndice(int indice)
    {
        var (fundo, texto) = Paletas[indice];
        return new PaletaDeCapa(fundo, texto, false);
    }
}
