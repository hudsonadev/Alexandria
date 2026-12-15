using System.Text.Json;
using Alexandria.Application.Armazenamento;
using Alexandria.Desktop.Viewer;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>Ponte falsa: guarda o que o host mandou e deixa o teste simular o viewer.</summary>
internal sealed class PonteFalsa : IPonteDoViewer
{
    private readonly List<string> _enviadas = [];

    public event Action<string>? MensagemRecebida;

    public event Action<string>? ProcessoFalhou;

    public Func<Task<Resultado>> AoIniciar { get; set; } = () => Task.FromResult(Resultado.Ok());

    /// <summary>Roda quando o host envia um comando (para o teste responder como o viewer).</summary>
    public Action<string, JsonElement>? AoEnviar { get; set; }

    public bool Descartada { get; private set; }

    public IReadOnlyList<string> Enviadas
    {
        get
        {
            lock (_enviadas)
            {
                return [.. _enviadas];
            }
        }
    }

    public IReadOnlyList<string> Tipos => [.. Enviadas.Select(Tipo)];

    public static string Tipo(string json)
    {
        using var d = JsonDocument.Parse(json);
        return d.RootElement.GetProperty("tipo").GetString()!;
    }

    public static string? Id(string json)
    {
        using var d = JsonDocument.Parse(json);
        return d.RootElement.TryGetProperty("id", out var id) ? id.GetString() : null;
    }

    public Task<Resultado> IniciarAsync(CancellationToken ct) => AoIniciar();

    public Task EnviarAsync(string json)
    {
        lock (_enviadas)
        {
            _enviadas.Add(json);
        }

        using var doc = JsonDocument.Parse(json);
        AoEnviar?.Invoke(json, doc.RootElement.Clone());
        return Task.CompletedTask;
    }

    public void Receber(string json) => MensagemRecebida?.Invoke(json);

    public void Falhar(string tipo) => ProcessoFalhou?.Invoke(tipo);

    public ValueTask DisposeAsync()
    {
        Descartada = true;
        return ValueTask.CompletedTask;
    }

    public static string Pronto(int protocolo = 1) =>
        "{\"v\":1,\"tipo\":\"pronto\",\"dados\":{\"protocolo\":" + protocolo + ",\"versaoPdfjs\":\"6.5.438\"}}";

    public static string Aberto(string? id, int paginas) =>
        "{\"v\":1,\"tipo\":\"documentoAberto\"" + (id is null ? "" : ",\"id\":\"" + id + "\"") + ",\"dados\":{\"totalPaginas\":" + paginas + "}}";

    public static string Fechado(string? id) =>
        "{\"v\":1,\"tipo\":\"fechado\"" + (id is null ? "" : ",\"id\":\"" + id + "\"") + "}";

    public static string Erro(string? id, string classe) =>
        "{\"v\":1,\"tipo\":\"erroDocumento\"" + (id is null ? "" : ",\"id\":\"" + id + "\"") + ",\"dados\":{\"classe\":\"" + classe + "\",\"mensagemTecnica\":\"falha tecnica\"}}";
}

/// <summary>Armazenamento falso so com Existe e ResolverCaminho; o resto nao deve ser chamado pelo leitor.</summary>
internal sealed class ArmazenamentoFalsoDoLeitor : IArmazenamentoArquivos
{
    private readonly Dictionary<string, string> _arquivos = new(StringComparer.Ordinal);

    public void Adicionar(string relativo, string absoluto) => _arquivos[relativo] = absoluto;

    public bool Existe(string caminhoRelativo) => _arquivos.TryGetValue(caminhoRelativo, out var a) && File.Exists(a);

    public Resultado<string> ResolverCaminho(string caminhoRelativo) =>
        _arquivos.TryGetValue(caminhoRelativo, out var a)
            ? Resultado<string>.Ok(a)
            : Resultado<string>.Falha(Alexandria.Application.Erros.CodigosDeErro.ErroPadrao(Alexandria.Application.Erros.CodigosDeErro.Armazenamento.CaminhoInvalido));

    public Task<Resultado> ValidarOrigemPdfAsync(string origem, CancellationToken ct) => throw new NotSupportedException();

    public Task<Resultado<ArquivoEmStaging>> CopiarParaStagingAsync(string origem, IProgress<long>? bytes, CancellationToken ct) => throw new NotSupportedException();

    public Task<Resultado<string>> ConfirmarAsync(ArquivoEmStaging staging, LivroId id, string nomeOriginal, CancellationToken ct) => throw new NotSupportedException();

    public Resultado<string> ResolverCaminhoDoStaging(ArquivoEmStaging staging) => throw new NotSupportedException();

    public Task DescartarStagingAsync(ArquivoEmStaging staging) => throw new NotSupportedException();

    public Task<int> LimparStagingOrfaoAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<Resultado> EnviarParaLixeiraAsync(string caminhoRelativo, CancellationToken ct) => throw new NotSupportedException();

    public Task<Resultado> ApagarDefinitivamenteAsync(string caminhoRelativo, CancellationToken ct) => throw new NotSupportedException();

    public long EspacoLivreBytes() => throw new NotSupportedException();
}

/// <summary>Captura as mensagens de log formatadas (para provar que nada sensivel vai para o log).</summary>
internal sealed class LogCapturado<T> : ILogger<T>
{
    public List<string> Mensagens { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (Mensagens)
        {
            Mensagens.Add(logLevel + ": " + formatter(state, exception) + (exception is null ? "" : " [" + exception.GetType().Name + "]"));
        }
    }
}
