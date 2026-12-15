namespace Alexandria.Domain;

/// <summary>
/// Zoom do leitor: "ajustar" (sem fator; NULL no banco) ou fator de 0,5 a 4,0 (50% a 400%, FLUXO 5).
/// O valor default e Ajustar.
/// </summary>
public readonly record struct ModoZoom
{
    public const double FatorMinimo = 0.5;
    public const double FatorMaximo = 4.0;

    public double? Fator { get; }

    private ModoZoom(double fator) => Fator = fator;

    public static ModoZoom Ajustar => default;

    public bool EhAjustar => Fator is null;

    public static ModoZoom ComFator(double fator)
    {
        if (!double.IsFinite(fator) || fator < FatorMinimo || fator > FatorMaximo)
            throw new ArgumentOutOfRangeException(nameof(fator), fator, "Esperado fator entre 0,5 e 4,0.");
        return new ModoZoom(fator);
    }
}
