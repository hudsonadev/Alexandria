using System.Text.Json.Serialization;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Campos do dicionario Info do PDF (ARCHITECTURE 4.2), lidos como estao: sem heuristica de titulo (E2-5).
/// Texto limpo de caracteres de controle e limitado pelo Extractor. <c>DataCriacao</c> e o texto bruto do PDF ("D:AAAAMMDD...").
/// </summary>
public sealed record MetadadosPdf(
    [property: JsonPropertyName("titulo")] string? Titulo,
    [property: JsonPropertyName("autor")] string? Autor,
    [property: JsonPropertyName("assunto")] string? Assunto,
    [property: JsonPropertyName("palavras")] string? Palavras,
    [property: JsonPropertyName("criador")] string? Criador,
    [property: JsonPropertyName("produtor")] string? Produtor,
    [property: JsonPropertyName("dataCriacao")] string? DataCriacao)
{
    public bool EstaVazio =>
        Titulo is null && Autor is null && Assunto is null && Palavras is null
        && Criador is null && Produtor is null && DataCriacao is null;
}
