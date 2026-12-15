namespace Alexandria.Domain;

/// <summary>SHA-256 em hexadecimal minusculo, 64 caracteres.</summary>
public readonly record struct HashSha256
{
    public const int TamanhoHex = 64;

    public string Hex { get; }

    public HashSha256(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        if (hex.Length != TamanhoHex || !hex.All(EhHexMinusculo))
            throw new ArgumentException("Esperado SHA-256 com 64 caracteres hexadecimais minusculos.", nameof(hex));
        Hex = hex;
    }

    public override string ToString() => Hex;

    private static bool EhHexMinusculo(char c) => c is (>= '0' and <= '9') or (>= 'a' and <= 'f');
}
