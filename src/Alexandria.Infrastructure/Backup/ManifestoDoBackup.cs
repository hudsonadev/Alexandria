using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Alexandria.Application.Backup;

namespace Alexandria.Infrastructure.Backup;

/// <summary>Uma entrada do pacote que o manifesto descreve: caminho dentro do ZIP, tamanho e SHA-256 do conteudo gravado.</summary>
internal sealed record EntradaDoManifesto(
    [property: JsonPropertyName("caminho")] string Caminho,
    [property: JsonPropertyName("tamanho")] long Tamanho,
    [property: JsonPropertyName("sha256")] string Sha256);

internal sealed record ContagensDoManifesto(
    [property: JsonPropertyName("livros")] int Livros,
    [property: JsonPropertyName("marcadores")] int Marcadores,
    [property: JsonPropertyName("destaques")] int Destaques,
    [property: JsonPropertyName("notas")] int Notas);

/// <summary>
/// manifesto.json (DATA-MODEL 6.2, formato 1). Descreve TUDO que esta no ZIP, exceto ele mesmo. O SHA-256 do banco e o da entrada
/// <c>alexandria.db</c> em <see cref="Arquivos"/>. <see cref="Ausentes"/>: PDFs que o banco conhecia e nao estavam no disco (D3).
/// <see cref="Divergentes"/>: PDFs que entraram, mas com SHA-256 diferente do gravado no banco.
/// </summary>
internal sealed record ManifestoDoBackup(
    [property: JsonPropertyName("formato")] int Formato,
    [property: JsonPropertyName("versaoApp")] string VersaoApp,
    [property: JsonPropertyName("versaoEsquema")] int VersaoEsquema,
    [property: JsonPropertyName("criadoEm")] string CriadoEm,
    [property: JsonPropertyName("contagens")] ContagensDoManifesto Contagens,
    [property: JsonPropertyName("arquivos")] IReadOnlyList<EntradaDoManifesto> Arquivos,
    [property: JsonPropertyName("ausentes")] IReadOnlyList<string> Ausentes,
    [property: JsonPropertyName("divergentes")] IReadOnlyList<string> Divergentes)
{
    public const string NomeDaEntrada = "manifesto.json";
    public const string NomeDoBanco = "alexandria.db";

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        WriteIndented = true,
        // Acentos legiveis no manifesto (o arquivo e UTF-8 sem BOM); o escape padrao viraria ç.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string FormatarInstante(DateTimeOffset instante) =>
        instante.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static ManifestoDoBackup Criar(
        DateTimeOffset criadoEm, string versaoDoApp, int versaoDoEsquema, ContagensDoBackup contagens,
        IReadOnlyList<EntradaDoManifesto> arquivos, IReadOnlyList<string> ausentes, IReadOnlyList<string> divergentes) =>
        new(CriarBackup.VersaoDoFormato, versaoDoApp, versaoDoEsquema, FormatarInstante(criadoEm),
            new ContagensDoManifesto(contagens.Livros, contagens.Marcadores, contagens.Destaques, contagens.Notas),
            arquivos, ausentes, divergentes);

    public byte[] ParaBytes() => JsonSerializer.SerializeToUtf8Bytes(this, Opcoes);

    public static ManifestoDoBackup? Ler(Stream conteudo)
    {
        try
        {
            return JsonSerializer.Deserialize<ManifestoDoBackup>(conteudo, Opcoes);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
