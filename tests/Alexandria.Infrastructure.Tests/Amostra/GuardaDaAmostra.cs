using System.Security.Cryptography;

namespace Alexandria.Infrastructure.Tests.Amostra;

internal enum TipoDeDivergencia { Ausente, TamanhoDiferente, HashDiferente }

internal sealed record Divergencia(string Nome, TipoDeDivergencia Tipo);

/// <summary>Confere a pasta da amostra contra o manifesto. So abre arquivos para leitura.</summary>
internal static class GuardaDaAmostra
{
    public static IReadOnlyList<Divergencia> Conferir(string pasta, ManifestoDaAmostra manifesto)
    {
        var divergencias = new List<Divergencia>();
        foreach (var entrada in manifesto.Arquivos)
        {
            var caminho = Path.Combine(pasta, entrada.Nome);
            if (!File.Exists(caminho))
                divergencias.Add(new Divergencia(entrada.Nome, TipoDeDivergencia.Ausente));
            else if (new FileInfo(caminho).Length != entrada.Tamanho)
                divergencias.Add(new Divergencia(entrada.Nome, TipoDeDivergencia.TamanhoDiferente));
            else if (CalcularSha256(caminho) != entrada.Sha256)
                divergencias.Add(new Divergencia(entrada.Nome, TipoDeDivergencia.HashDiferente));
        }
        return divergencias;
    }

    public static string CalcularSha256(string caminho)
    {
        using var fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(SHA256.HashData(fluxo));
    }
}
