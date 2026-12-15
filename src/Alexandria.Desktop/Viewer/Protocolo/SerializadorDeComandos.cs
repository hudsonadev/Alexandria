using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Alexandria.Desktop.Viewer.Protocolo;

/// <summary>
/// Monta a mensagem JSON do envelope <c>{ "v": 1, "tipo": ..., "id": ..., "dados": { ... } }</c> (ARCHITECTURE 3.2).
/// Comando invalido e defeito do chamador (o controlador valida antes e devolve Resultado): lanca ArgumentException.
/// </summary>
public static class SerializadorDeComandos
{
    public static string Serializar(ComandoDoViewer comando, string? id = null)
    {
        var motivo = ValidadorDeComandos.Validar(comando);
        if (motivo is not null)
        {
            throw new ArgumentException("Comando invalido para o viewer: " + motivo, nameof(comando));
        }

        if (id is not null && !ValidadorDeId.Valido(id))
        {
            throw new ArgumentException("Identificador de correlacao invalido.", nameof(id));
        }

        var buffer = new ArrayBufferWriter<byte>(256);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteNumber("v", LimitesDoProtocolo.Versao);
            w.WriteString("tipo", comando.Tipo);
            if (id is not null)
            {
                w.WriteString("id", id);
            }

            EscreverDados(w, comando);
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void EscreverDados(Utf8JsonWriter w, ComandoDoViewer comando)
    {
        switch (comando)
        {
            case ComandoAbrir a:
                w.WriteStartObject("dados");
                w.WriteString("url", a.Url);
                w.WriteNumber("paginaInicial", a.PaginaInicial);
                w.WriteNumber("fracao", a.Fracao);
                EscreverZoom(w, "zoom", a.Zoom);
                w.WriteBoolean("altoContraste", a.AltoContraste);
                if (!string.IsNullOrWhiteSpace(a.Titulo))
                {
                    w.WriteString("titulo", a.Titulo); // so para o nome acessivel da pagina ("Páginas de “T”"); opcional
                }

                w.WriteEndObject();
                break;
            case ComandoIrParaPagina i:
                w.WriteStartObject("dados");
                w.WriteNumber("pagina", i.Pagina);
                if (i.Fracao is { } f)
                {
                    w.WriteNumber("fracao", f);
                }

                w.WriteEndObject();
                break;
            case ComandoDefinirZoom z:
                w.WritePropertyName("dados");
                EscreverCorpoDoZoom(w, z.Zoom);
                break;
            case ComandoDefinirRotacao r:
                w.WriteStartObject("dados");
                w.WriteNumber("graus", r.Graus);
                w.WriteEndObject();
                break;
            case ComandoLimparSelecao:
                break; // sem dados
            case ComandoDefinirDestaques d:
                w.WriteStartObject("dados");
                w.WriteStartArray("itens");
                foreach (var item in d.Itens)
                {
                    EscreverDestaque(w, item);
                }

                w.WriteEndArray();
                w.WriteEndObject();
                break;
            case ComandoAdicionarDestaque a:
                w.WritePropertyName("dados");
                EscreverDestaque(w, a.Destaque);
                break;
            case ComandoAtualizarDestaque a:
                w.WritePropertyName("dados");
                EscreverDestaque(w, a.Destaque);
                break;
            case ComandoRemoverDestaque r:
                w.WriteStartObject("dados");
                w.WriteString("id", r.Id.ToString("D"));
                w.WriteEndObject();
                break;
            case ComandoDefinirOcorrencias o:
                w.WriteStartObject("dados");
                w.WriteStartArray("termos");
                foreach (var termo in o.Termos)
                {
                    w.WriteStringValue(termo);
                }

                w.WriteEndArray();
                w.WriteBoolean("prefixoNoUltimoTermo", o.PrefixoNoUltimoTermo);
                if (o.Atual is { } atual)
                {
                    w.WriteStartObject("atual");
                    w.WriteNumber("pagina", atual.Pagina);
                    w.WriteNumber("ordemNaPagina", atual.OrdemNaPagina);
                    w.WriteEndObject();
                }

                w.WriteEndObject();
                break;
            case ComandoLimparOcorrencias:
                break; // sem dados
            case ComandoDefinirPreferencias p:
                w.WriteStartObject("dados");
                if (p.AltoContraste is { } ac)
                {
                    w.WriteBoolean("altoContraste", ac);
                }

                if (p.ReduzirMovimento is { } rm)
                {
                    w.WriteBoolean("reduzirMovimento", rm);
                }

                w.WriteEndObject();
                break;
        }
    }

    private static void EscreverDestaque(Utf8JsonWriter w, DestaqueNoViewer item)
    {
        w.WriteStartObject();
        w.WriteString("id", item.Id.ToString("D"));
        w.WriteNumber("pagina", item.Pagina);
        w.WriteStartArray("retangulos");
        foreach (var r in item.Retangulos)
        {
            w.WriteStartArray();
            w.WriteNumberValue(r.X0);
            w.WriteNumberValue(r.Y0);
            w.WriteNumberValue(r.X1);
            w.WriteNumberValue(r.Y1);
            w.WriteEndArray();
        }

        w.WriteEndArray();
        w.WriteBoolean("temNota", item.TemNota);
        w.WriteEndObject();
    }

    private static void EscreverZoom(Utf8JsonWriter w, string nome, ZoomDoViewer zoom)
    {
        w.WritePropertyName(nome);
        EscreverCorpoDoZoom(w, zoom);
    }

    private static void EscreverCorpoDoZoom(Utf8JsonWriter w, ZoomDoViewer zoom)
    {
        w.WriteStartObject();
        w.WriteString("modo", NomesNoJson.Modo(zoom.Modo));
        if (zoom.Valor is { } v)
        {
            w.WriteNumber("valor", v);
        }

        w.WriteEndObject();
    }
}

/// <summary>Nomes dos enums no JSON (camelCase em portugues, ARCHITECTURE 3.2).</summary>
internal static class NomesNoJson
{
    public static string Modo(ModoDeZoomDoViewer modo) => modo switch
    {
        ModoDeZoomDoViewer.Ajustar => "ajustar",
        ModoDeZoomDoViewer.Pagina => "pagina",
        _ => "fator",
    };

    public static bool TentarModo(string? nome, out ModoDeZoomDoViewer modo)
    {
        switch (nome)
        {
            case "ajustar":
                modo = ModoDeZoomDoViewer.Ajustar;
                return true;
            case "pagina":
                modo = ModoDeZoomDoViewer.Pagina;
                return true;
            case "fator":
                modo = ModoDeZoomDoViewer.Fator;
                return true;
            default:
                modo = default;
                return false;
        }
    }
}

/// <summary>Identificador de correlacao: curto e restrito a letras, digitos, "_" e "-".</summary>
public static class ValidadorDeId
{
    public static bool Valido(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > LimitesDoProtocolo.TamanhoMaximoDoId)
        {
            return false;
        }

        foreach (var c in id)
        {
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }
}
