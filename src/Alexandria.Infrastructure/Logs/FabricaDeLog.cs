using System.Text;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace Alexandria.Infrastructure.Logs;

/// <summary>
/// Cria o logger do aplicativo (ARCHITECTURE 6.6): arquivo diario logs\alexandria-AAAAMMDD.log, nivel Information
/// (Debug so quando <c>config.json</c> pedir), 14 arquivos de retencao, 10 MB por arquivo, e SEMPRE com o
/// <see cref="SaneadorDeEventosDeLog"/> na frente. A ligacao com ILogger&lt;T&gt; e a captura de excecoes nao
/// tratadas ficam para a composicao (E1-5); <see cref="ComoFabricaDeLoggers"/> faz a ponte.
/// </summary>
public static class FabricaDeLog
{
    public const int RetencaoEmArquivos = 14;
    public const long LimiteDeBytesPorArquivo = 10L * 1024 * 1024;

    private const string ModeloDeSaida = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:l}{NewLine}{Exception}";

    public static Logger Criar(string pastaDeLogs, bool depuracao = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaDeLogs);
        var nivel = depuracao ? LogEventLevel.Debug : LogEventLevel.Information;

        var arquivo = new LoggerConfiguration()
            .MinimumLevel.Is(nivel)
            .WriteTo.File(
                Path.Combine(pastaDeLogs, "alexandria-.log"),
                outputTemplate: ModeloDeSaida,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: RetencaoEmArquivos,
                fileSizeLimitBytes: LimiteDeBytesPorArquivo,
                rollOnFileSizeLimit: true,
                encoding: new UTF8Encoding(false))
            .CreateLogger();

        return new LoggerConfiguration()
            .MinimumLevel.Is(nivel)
            .WriteTo.Sink(new SaneadorDeEventosDeLog(arquivo))
            .CreateLogger();
    }

    /// <summary>
    /// Liga o logger do Serilog ao <c>ILogger&lt;T&gt;</c> sem que as outras camadas conhecam o Serilog. A fabrica NAO
    /// fecha o logger: quem o criou (a composicao) o libera, para o ultimo evento ser gravado antes de sair.
    /// </summary>
    public static ILoggerFactory ComoFabricaDeLoggers(Logger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        return new SerilogLoggerFactory(logger, dispose: false);
    }
}
