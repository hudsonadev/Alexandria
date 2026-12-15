namespace Alexandria.Domain;

/// <summary>Indice FISICO da pagina no PDF, a partir de 1 (nao e o rotulo impresso).</summary>
public readonly record struct NumeroPagina : IComparable<NumeroPagina>
{
    public int Valor { get; }

    public NumeroPagina(int valor)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(valor, 1);
        Valor = valor;
    }

    public int CompareTo(NumeroPagina outro) => Valor.CompareTo(outro.Valor);

    public override string ToString() => Valor.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
