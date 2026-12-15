using System.Globalization;
using Serilog.Core;
using Serilog.Events;

namespace Alexandria.Infrastructure.Logs;

/// <summary>
/// Sink que fica na frente do sink real e garante o ARCHITECTURE 6.6 antes de qualquer gravacao:
/// (1) propriedades de nome sensivel (titulo, autor, termo buscado, trecho, nota, nome de arquivo, segredo...)
/// perdem o valor; (2) todo texto passa por <see cref="SaneadorDeTexto"/>; (3) a mensagem e renderizada ja saneada;
/// (4) a excecao e trocada por <see cref="ExcecaoSaneada"/> (tipo preservado, mensagem e pilha sem caminho).
/// E defesa em profundidade: o codigo continua proibido de registrar esses dados.
/// </summary>
public sealed class SaneadorDeEventosDeLog : ILogEventSink, IDisposable
{
    public const string MarcadorOmitido = "<omitido>";

    private static readonly string[] FragmentosSensiveis =
    [
        "titulo", "title", "autor", "author", "termo", "busca", "consulta", "trecho", "snippet", "citacao",
        "anotacao", "conteudo", "texto", "nomearquivo", "filename", "caminho", "senha", "password", "segredo",
        "secret", "token", "apikey",
    ];

    private static readonly string[] PrefixosSensiveis = ["text", "note", "nota", "path", "query", "term", "file", "arquivo", "content"];

    private readonly ILogEventSink _destino;

    public SaneadorDeEventosDeLog(ILogEventSink destino)
    {
        ArgumentNullException.ThrowIfNull(destino);
        _destino = destino;
    }

    public static bool NomeEhSensivel(string nome) =>
        FragmentosSensiveis.Any(f => nome.Contains(f, StringComparison.OrdinalIgnoreCase))
        || PrefixosSensiveis.Any(p => nome.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    public void Emit(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);

        var propriedades = logEvent.Properties
            .Select(p => new LogEventProperty(p.Key, SanearValor(p.Key, p.Value)))
            .ToList();

        // Renderiza com as propriedades ja saneadas; o resultado ainda passa pelo saneador de texto
        // porque o proprio modelo de mensagem pode ter caminho escrito nele.
        var intermediario = new LogEvent(logEvent.Timestamp, logEvent.Level, null, logEvent.MessageTemplate, propriedades);
        var mensagem = SaneadorDeTexto.Sanear(intermediario.RenderMessage(CultureInfo.InvariantCulture));
        var modelo = new MessageTemplate(mensagem, [new Serilog.Parsing.TextToken(mensagem)]);

        var excecao = logEvent.Exception is null ? null : new ExcecaoSaneada(logEvent.Exception);
        _destino.Emit(new LogEvent(logEvent.Timestamp, logEvent.Level, excecao, modelo, propriedades));
    }

    public void Dispose()
    {
        (_destino as IDisposable)?.Dispose();
    }

    private static LogEventPropertyValue SanearValor(string? nome, LogEventPropertyValue valor)
    {
        if (nome is not null && NomeEhSensivel(nome))
        {
            return new ScalarValue(MarcadorOmitido);
        }

        return valor switch
        {
            ScalarValue escalar => SanearEscalar(escalar),
            SequenceValue sequencia => new SequenceValue(sequencia.Elements.Select(e => SanearValor(null, e))),
            StructureValue estrutura => new StructureValue(
                estrutura.Properties.Select(p => new LogEventProperty(p.Name, SanearValor(p.Name, p.Value))),
                estrutura.TypeTag),
            DictionaryValue dicionario => new DictionaryValue(
                dicionario.Elements.Select(par => new KeyValuePair<ScalarValue, LogEventPropertyValue>(
                    SanearEscalar(par.Key),
                    par.Key.Value is string chave && NomeEhSensivel(chave)
                        ? new ScalarValue(MarcadorOmitido)
                        : SanearValor(null, par.Value)))),
            _ => new ScalarValue(SaneadorDeTexto.Sanear(valor.ToString())),
        };
    }

    private static ScalarValue SanearEscalar(ScalarValue escalar) => escalar.Value switch
    {
        null => escalar,
        string texto => new ScalarValue(SaneadorDeTexto.Sanear(texto)),
        bool or char or byte or sbyte or short or ushort or int or uint or long or ulong
            or float or double or decimal or Guid or DateTime or DateTimeOffset or TimeSpan or Enum => escalar,
        var outro => new ScalarValue(SaneadorDeTexto.Sanear(outro.ToString() ?? string.Empty)),
    };
}
