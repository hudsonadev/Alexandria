using System.Text.Json;

namespace Alexandria.Infrastructure.Tests.Amostra;

internal sealed record EntradaDoManifesto(string Nome, long Tamanho, string Sha256);

/// <summary>Lista versionada de nome, tamanho e SHA-256 da amostra livros/. Hashes nao sao conteudo.</summary>
internal sealed record ManifestoDaAmostra(int Formato, IReadOnlyList<EntradaDoManifesto> Arquivos)
{
    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNameCaseInsensitive = true };

    public static ManifestoDaAmostra CarregarVersionado()
    {
        var caminho = Path.Combine(AppContext.BaseDirectory, "fixtures", "amostra-manifesto.json");
        return JsonSerializer.Deserialize<ManifestoDaAmostra>(File.ReadAllText(caminho), Opcoes)
            ?? throw new InvalidDataException("Manifesto da amostra vazio ou invalido.");
    }
}
