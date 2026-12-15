using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Instancia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Core;

namespace Alexandria.Desktop.Composicao;

public enum DesfechoDaPartida
{
    /// <summary>Tudo pronto: pode mostrar a janela.</summary>
    Aberto,

    /// <summary>Ja havia outra instancia; ela foi chamada e esta deve sair sem erro.</summary>
    SegundaInstancia,

    /// <summary>Alguma etapa falhou; o usuario ja foi avisado e o aplicativo deve sair.</summary>
    Falha,
}

/// <summary>
/// Resultado da sequencia de partida e dono de tudo o que ela abriu (mutex, log, conteiner de DI).
/// Dispose libera na ordem inversa e grava o ultimo evento do log antes de fechar o arquivo.
/// </summary>
public sealed class Partida : IDisposable
{
    private readonly InstanciaUnica? _instancia;
    private readonly Logger? _log;
    private ServiceProvider? _servicos;
    private bool _liberada;

    internal Partida(
        DesfechoDaPartida desfecho, EtapaDePartida? etapaQueFalhou, InstanciaUnica? instancia, Logger? log, ServiceProvider? servicos,
        ResultadoDaRecuperacao? recuperacao = null)
    {
        Desfecho = desfecho;
        Recuperacao = recuperacao ?? ResultadoDaRecuperacao.NadaAFazer;
        EtapaQueFalhou = etapaQueFalhou;
        _instancia = instancia;
        _log = log;
        _servicos = servicos;
        if (desfecho == DesfechoDaPartida.Aberto && instancia is not null)
        {
            instancia.AtivacaoSolicitada += (_, _) => AtivacaoSolicitada?.Invoke(this, EventArgs.Empty);
        }
    }

    public DesfechoDaPartida Desfecho { get; }

    public EtapaDePartida? EtapaQueFalhou { get; }

    /// <summary>O que a recuperacao da restauracao fez nesta partida (E6-4): restaurou N livros, nao restaurou (com o erro) ou nada havia a fazer.</summary>
    public ResultadoDaRecuperacao Recuperacao { get; }

    /// <summary>0 quando nao houve erro (inclusive segunda instancia); 1 em falha.</summary>
    public int CodigoDeSaida => Desfecho == DesfechoDaPartida.Falha ? 1 : 0;

    /// <summary>Pasta real dos logs (para "Abrir pasta de logs"); so existe quando <see cref="Desfecho"/> e <see cref="DesfechoDaPartida.Aberto"/>.</summary>
    public string PastaDeLogs => Servicos.GetRequiredService<Alexandria.Infrastructure.Armazenamento.PastasDoAplicativo>().Logs;

    /// <summary>Conteiner de DI; so existe quando <see cref="Desfecho"/> e <see cref="DesfechoDaPartida.Aberto"/>.</summary>
    public IServiceProvider Servicos => _servicos ?? throw new InvalidOperationException("A partida nao terminou aberta.");

    /// <summary>Outra instancia pediu para vir a frente. Dispara em thread do pool: volte ao Dispatcher.</summary>
    public event EventHandler? AtivacaoSolicitada;

    public void Dispose()
    {
        if (_liberada)
        {
            return;
        }

        _liberada = true;
        if (_servicos is not null)
        {
            _servicos.GetService<ILoggerFactory>()?.CreateLogger<Partida>().LogInformation("Aplicativo encerrando");
            // O leitor e a janela do leitor so implementam IAsyncDisposable (fecham o viewer): o conteiner e liberado pelo caminho assincrono,
            // fora do contexto da interface para nao travar quem espera aqui na thread da UI.
            var servicos = _servicos;
            _servicos = null;
            Task.Run(() => servicos.DisposeAsync().AsTask()).GetAwaiter().GetResult();
        }

        _log?.Dispose();
        _instancia?.Dispose();
    }
}
