using System.Globalization;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>Tempo no banco: texto ISO-8601 em UTC com milissegundos, como exigem os CHECK das tabelas (DATA-MODEL 2.2).</summary>
internal static class TempoNoBanco
{
    private const string Formato = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    public static string Formatar(DateTimeOffset instante) =>
        instante.UtcDateTime.ToString(Formato, CultureInfo.InvariantCulture);

    public static DateTimeOffset Ler(string texto) =>
        DateTimeOffset.ParseExact(texto, Formato, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
