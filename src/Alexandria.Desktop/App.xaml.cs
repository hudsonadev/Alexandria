using System.Windows;
using System.Windows.Threading;
using Alexandria.Application.Extracao;
using Alexandria.Desktop.Composicao;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop;

public partial class App : System.Windows.Application
{
    private Partida? _partida;
    private ILogger<App>? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string? pastaDeLogs = null;
        var aviso = new AvisoDeInicializacaoWpf(() => pastaDeLogs);
        _partida = SequenciaDePartida.Executar(
            OpcoesDePartida.DoAmbiente(Environment.GetEnvironmentVariable), aviso, new VerificadorDeWebView2());
        if (_partida.Desfecho != DesfechoDaPartida.Aberto)
        {
            Shutdown(_partida.CodigoDeSaida);
            return;
        }

        _log = _partida.Servicos.GetRequiredService<ILogger<App>>();
        pastaDeLogs = _partida.PastaDeLogs;
        InstalarCapturaDeFalhas(aviso);

        var janela = _partida.Servicos.GetRequiredService<MainWindow>();
        _partida.AtivacaoSolicitada += (_, _) =>
        {
            if (!Dispatcher.HasShutdownStarted)
            {
                Dispatcher.BeginInvoke(janela.TrazerParaFrente);
            }
        };
        MainWindow = janela;
        janela.Show();

        // Reindexacao automatica (E5-5): so depois da janela; Iniciar() volta na hora e a fila roda em segundo plano (com atraso inicial).
        _partida.Servicos.GetRequiredService<ReindexacaoEmSegundoPlano>().Iniciar();

        // Cache de capas (1.1.0): varredura de miniaturas orfas em segundo plano, tambem so depois da janela.
        _ = _partida.Servicos.GetRequiredService<Composicao.ManutencaoDasCapasNaPartida>().Iniciar();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _partida?.Dispose();
        _partida = null;
        base.OnExit(e);
    }

    // ARCHITECTURE 6.6 e PARTIDA.md 10.4: falha geral registra (saneado) e mostra o dialogo da Desktop, sem detalhe tecnico.
    // Excecao do Dispatcher: "O ALEXANDRIA encontrou um erro" (Continuar) ou, se for fatal ou repetida, "precisa fechar".
    // Excecao do processo (AppDomain): so log, o processo ja esta caindo (decidido pelo gestor).
    private void InstalarCapturaDeFalhas(IAvisoDeInicializacao aviso)
    {
        var politica = new PoliticaDeFalhaGeral(TimeProvider.System);
        var mostrando = false;
        DispatcherUnhandledException += (_, args) =>
        {
            _log?.LogError(args.Exception, "Excecao nao tratada no Dispatcher");
            args.Handled = true;
            if (mostrando)
            {
                return; // uma falha dentro do proprio dialogo: so o log
            }

            var decisao = politica.Registrar(args.Exception);
            mostrando = true;
            try
            {
                aviso.MostrarFalhaGeral(encerra: decisao == DecisaoDeFalhaGeral.Fechar);
            }
            finally
            {
                mostrando = false;
            }

            if (decisao == DecisaoDeFalhaGeral.Fechar)
            {
                Shutdown(1);
            }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            _log?.LogCritical(args.ExceptionObject as Exception, "Excecao nao tratada no processo");
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _log?.LogError(args.Exception, "Excecao de tarefa nao observada");
            args.SetObserved();
        };
    }
}
