using System.Text.Json;
using System.Text.Json.Serialization;

namespace Alexandria.Application.Extracao.Protocolo;

/// <summary>Comando do app para o extrator (uma linha de stdin).</summary>
public sealed record ComandoDoExtrator(
    [property: JsonPropertyName("v")] int Versao,
    [property: JsonPropertyName("cmd")] string? Comando,
    [property: JsonPropertyName("pdf")] string? CaminhoPdf,
    [property: JsonPropertyName("de")] int? PrimeiraPagina = null,
    [property: JsonPropertyName("ignorar")] int[]? PaginasAIgnorar = null,
    [property: JsonPropertyName("pagina")] int? Pagina = null,
    [property: JsonPropertyName("altura")] int? Altura = null,
    [property: JsonPropertyName("saida")] string? Saida = null);

/// <summary>Mensagem do extrator para o app (uma linha de stdout). Campos nulos nao vao ao fio.</summary>
public sealed record MensagemDoExtrator(
    [property: JsonPropertyName("v")] int Versao,
    [property: JsonPropertyName("t")] string? Tipo,
    [property: JsonPropertyName("classe")] string? Classe = null,
    [property: JsonPropertyName("paginas")] int? Paginas = null,
    [property: JsonPropertyName("temTexto")] bool? TemTexto = null,
    [property: JsonPropertyName("meta")] MetadadosPdf? Metadados = null,
    [property: JsonPropertyName("detalhe")] string? Detalhe = null,
    [property: JsonPropertyName("codigo")] string? Codigo = null,
    [property: JsonPropertyName("motor")] string? Motor = null,
    [property: JsonPropertyName("n")] int? Numero = null,
    [property: JsonPropertyName("s")] string? SituacaoDaPagina = null,
    [property: JsonPropertyName("txt")] string? Texto = null,
    [property: JsonPropertyName("chars")] int? Caracteres = null,
    [property: JsonPropertyName("imgs")] int? Imagens = null,
    [property: JsonPropertyName("trunc")] bool? Truncada = null,
    [property: JsonPropertyName("ms")] int? Milissegundos = null,
    [property: JsonPropertyName("w")] int? Largura = null,
    [property: JsonPropertyName("h")] int? AlturaDoBitmap = null,
    [property: JsonPropertyName("nb")] long? PixelsNaoBrancos = null)
{
    public static MensagemDoExtrator DeInspecao(InspecaoPdf inspecao) => new(
        ProtocoloDoExtrator.Versao,
        ProtocoloDoExtrator.Mensagens.Inspecao,
        Classe: ProtocoloDoExtrator.NomeNoFio(inspecao.Classe),
        Paginas: inspecao.TotalPaginas,
        TemTexto: inspecao.TemTexto,
        Metadados: inspecao.Metadados is { EstaVazio: false } ? inspecao.Metadados : null,
        Detalhe: inspecao.DetalheTecnico);

    /// <summary>A inspecao que abre uma resposta de <c>extrair</c>: igual a de <c>inspecionar</c>, mais o identificador do motor.</summary>
    public static MensagemDoExtrator DeInspecao(InspecaoPdf inspecao, string motor) => DeInspecao(inspecao) with { Motor = motor };

    public static MensagemDoExtrator Fim() => new(ProtocoloDoExtrator.Versao, ProtocoloDoExtrator.Mensagens.Fim);

    /// <summary>O fim de uma resposta de <c>extrair</c>: <paramref name="paginasEntregues"/> permite ao cliente conferir que nao perdeu nenhuma.</summary>
    public static MensagemDoExtrator Fim(int paginasEntregues) => Fim() with { Paginas = paginasEntregues };

    public static MensagemDoExtrator DePagina(PaginaExtraida pagina) => new(
        ProtocoloDoExtrator.Versao,
        ProtocoloDoExtrator.Mensagens.Pagina,
        Detalhe: pagina.DetalheTecnico,
        Numero: pagina.Numero,
        SituacaoDaPagina: pagina.Situacao == SituacaoDaLeituraDaPagina.Ok
            ? ProtocoloDoExtrator.SituacoesDaPagina.Ok
            : ProtocoloDoExtrator.SituacoesDaPagina.Falhou,
        Texto: pagina.TextoBruto,
        Caracteres: pagina.Indicadores.Caracteres,
        Imagens: pagina.Indicadores.Imagens,
        Truncada: pagina.Indicadores.Truncada,
        Milissegundos: pagina.Indicadores.Milissegundos);

    /// <summary>A resposta de <c>capa</c>: o bitmap ja esta gravado em <c>saida</c>; aqui so as medidas.</summary>
    public static MensagemDoExtrator DeCapa(int largura, int altura, long pixelsNaoBrancos) => new(
        ProtocoloDoExtrator.Versao,
        ProtocoloDoExtrator.Mensagens.Capa,
        Largura: largura,
        AlturaDoBitmap: altura,
        PixelsNaoBrancos: pixelsNaoBrancos);

    public static MensagemDoExtrator DeErro(string codigo) =>
        new(ProtocoloDoExtrator.Versao, ProtocoloDoExtrator.Mensagens.Erro, Codigo: codigo);

    /// <summary>Converte uma mensagem <c>inspecao</c> em <see cref="InspecaoPdf"/>; falso se faltar campo ou a classe for desconhecida.</summary>
    public bool TentarObterInspecao(out InspecaoPdf inspecao)
    {
        inspecao = null!;
        if (Tipo != ProtocoloDoExtrator.Mensagens.Inspecao
            || !ProtocoloDoExtrator.TentarLerClasse(Classe, out var classe)
            || Paginas is null or < 0
            || TemTexto is null)
        {
            return false;
        }

        inspecao = new InspecaoPdf(classe, Paginas.Value, Metadados, TemTexto.Value, Detalhe);
        return true;
    }

    /// <summary>
    /// Converte uma mensagem <c>pagina</c> em <see cref="PaginaExtraida"/>; falso se faltar campo, houver valor fora da faixa (numero &lt; 1, contadores negativos),
    /// situacao desconhecida, texto acima de <see cref="ProtocoloDoExtrator.LimiteDeCaracteresPorPagina"/> ou, numa pagina que falhou, texto nao vazio.
    /// </summary>
    public bool TentarObterPagina(out PaginaExtraida pagina)
    {
        pagina = null!;
        if (Tipo != ProtocoloDoExtrator.Mensagens.Pagina
            || Numero is null or < 1
            || Texto is null
            || Texto.Length > ProtocoloDoExtrator.LimiteDeCaracteresPorPagina
            || Caracteres is null or < 0
            || Imagens is null or < 0
            || Truncada is null
            || Milissegundos is null or < 0
            || Detalhe is { Length: > 64 })
        {
            return false;
        }

        SituacaoDaLeituraDaPagina situacao;
        switch (SituacaoDaPagina)
        {
            case ProtocoloDoExtrator.SituacoesDaPagina.Ok:
                situacao = SituacaoDaLeituraDaPagina.Ok;
                break;
            case ProtocoloDoExtrator.SituacoesDaPagina.Falhou when Texto.Length == 0:
                situacao = SituacaoDaLeituraDaPagina.Falhou;
                break;
            default:
                return false;
        }

        pagina = new PaginaExtraida(
            Numero.Value,
            situacao,
            Texto,
            new IndicadoresDaPagina(Caracteres.Value, Imagens.Value, Truncada.Value, Milissegundos.Value),
            Detalhe);
        return true;
    }
}

/// <summary>Serializacao das linhas do protocolo. Erros de formato viram <see cref="JsonException"/>.</summary>
public static class SerializadorDoProtocolo
{
    private static readonly JsonSerializerOptions Opcoes = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serializar(ComandoDoExtrator comando) => JsonSerializer.Serialize(comando, Opcoes);

    public static string Serializar(MensagemDoExtrator mensagem) => JsonSerializer.Serialize(mensagem, Opcoes);

    public static ComandoDoExtrator LerComando(ReadOnlySpan<byte> linha) =>
        JsonSerializer.Deserialize<ComandoDoExtrator>(linha, Opcoes) ?? throw new JsonException("Linha nao e um objeto.");

    public static MensagemDoExtrator LerMensagem(ReadOnlySpan<byte> linha) =>
        JsonSerializer.Deserialize<MensagemDoExtrator>(linha, Opcoes) ?? throw new JsonException("Linha nao e um objeto.");
}
