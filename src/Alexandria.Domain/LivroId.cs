using System.Diagnostics.CodeAnalysis;

namespace Alexandria.Domain;

/// <summary>Identificador estavel do livro (UUID v7). Texto canonico: 36 caracteres minusculos.</summary>
public readonly record struct LivroId
{
    public Guid Valor { get; }

    public LivroId(Guid valor) => Valor = Guarda.IdNaoVazio(valor, nameof(valor));

    public static LivroId Novo() => new(IdentificadoresV7.Novo());

    public static LivroId Novo(DateTimeOffset instante) => new(IdentificadoresV7.Novo(instante));

    public static bool TentarConverter(string? texto, out LivroId id)
    {
        if (Guid.TryParse(texto, out var guid) && guid != Guid.Empty)
        {
            id = new LivroId(guid);
            return true;
        }
        id = default;
        return false;
    }

    public override string ToString() => Valor.ToString("D");
}
