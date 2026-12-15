using System.Globalization;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Nome do arquivo de backup (ARCHITECTURE 5.4): <c>ALEXANDRIA-AAAA-MM-DD-HHmm.alexandria-backup</c>, no horario local de quem o gerou.
/// Dois backups no mesmo minuto: o segundo (e os seguintes) ganham o sufixo <c>-2</c>, <c>-3</c>... antes da extensao, de forma
/// deterministica; nunca se sobrescreve um backup existente.
/// </summary>
internal static class NomeDoBackup
{
    public const string Extensao = ".alexandria-backup";
    public const string Prefixo = "ALEXANDRIA-";

    /// <summary>Maximo de tentativas de sufixo: um backup por minuto durante um dia inteiro cabe com folga.</summary>
    public const int LimiteDeSufixo = 9999;

    /// <summary><paramref name="ordem"/> 1 e o nome puro; de 2 em diante vem o sufixo.</summary>
    public static string Compor(DateTimeOffset horaLocal, int ordem)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ordem, 1);
        var carimbo = horaLocal.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture);
        return ordem == 1 ? $"{Prefixo}{carimbo}{Extensao}" : $"{Prefixo}{carimbo}-{ordem}{Extensao}";
    }
}
