using System.Text.Json;
using System.Text.Json.Serialization;
using Alexandria.Infrastructure.Tests.Amostra;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>Uma consulta do golden: o que o usuario digita e as paginas (FATO, nunca trecho de livro) onde o termo existe.</summary>
public sealed class ConsultaGolden
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("categoria")] public string Categoria { get; set; } = "";
    [JsonPropertyName("variante")] public string Variante { get; set; } = "";
    [JsonPropertyName("digitado")] public string Digitado { get; set; } = "";
    [JsonPropertyName("paginas")] public List<int> Paginas { get; set; } = [];
    [JsonPropertyName("origemDasPaginas")] public string Origem { get; set; } = "";
    [JsonPropertyName("pdfpig")] public string PdfPig { get; set; } = "";
    [JsonPropertyName("soNoGolden")] public List<int> SoNoGolden { get; set; } = [];
    [JsonPropertyName("soNoPdfPig")] public List<int> SoNoPdfPig { get; set; } = [];
}

public sealed class GoldenDoLivro
{
    [JsonPropertyName("formato")] public int Formato { get; set; } = 1;
    [JsonPropertyName("livro")] public string Livro { get; set; } = "";
    [JsonPropertyName("totalPaginas")] public int TotalPaginas { get; set; }
    [JsonPropertyName("fonte")] public string Fonte { get; set; } = "";
    [JsonPropertyName("consultas")] public List<ConsultaGolden> Consultas { get; set; } = [];

    public static string Pasta => Path.Combine(LocalizadorDaAmostra.RaizDoRepositorio(), "tests", "fixtures", "esperado");

    public static readonly JsonSerializerOptions Opcoes = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static List<GoldenDoLivro> Carregar() =>
        [.. Directory.EnumerateFiles(Pasta, "*.json").Order(StringComparer.Ordinal).Select(f => JsonSerializer.Deserialize<GoldenDoLivro>(File.ReadAllText(f), Opcoes)!)];
}
