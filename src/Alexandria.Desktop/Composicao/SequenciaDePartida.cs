using System.Reflection;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Configuracao;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Logs;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Core;

namespace Alexandria.Desktop.Composicao;

/// <summary>
/// Sequencia de partida (ARCHITECTURE 5.2, 5.3, 5.5 e 6.6): instancia unica, recuperacao da restauracao, pastas, log,
/// configuracao, verificacao do WebView2, migracao do banco. A recuperacao (E6-4) e a primeira coisa depois da instancia unica: so a
/// primeira instancia mexe em <c>dados\</c>, e isso acontece antes de criar qualquer pasta, abrir o log ou abrir o banco. Qualquer falha libera o que ja foi aberto, avisa o usuario com texto claro (sem
/// caminho nem detalhe tecnico; o detalhe vai saneado para o log) e devolve <see cref="DesfechoDaPartida.Falha"/>.
/// Nao abre janela: quem chama so mostra a janela se o desfecho for <see cref="DesfechoDaPartida.Aberto"/>.
/// </summary>
public static class SequenciaDePartida
{
    public const string UrlDoWebView2 = "https://developer.microsoft.com/microsoft-edge/webview2/";

    private static readonly TimeSpan LimiteParaAtivarPrimeira = TimeSpan.FromSeconds(5);

    public static Partida Executar(
        OpcoesDePartida opcoes,
        IAvisoDeInicializacao aviso,
        IVerificadorDeWebView2 verificadorDeWebView2,
        Action<EtapaDePartida>? aoConcluirEtapa = null)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        ArgumentNullException.ThrowIfNull(aviso);
        ArgumentNullException.ThrowIfNull(verificadorDeWebView2);
        aoConcluirEtapa ??= static _ => { };

        InstanciaUnica? instancia = null;
        Logger? log = null;
        string? pastaDeLogs = null;
        var versaoDoEntrada = Assembly.GetEntryAssembly()?.GetName().Version;
        var versaoDoAplicativo = versaoDoEntrada?.ToString() ?? "0.0.0"; // gravada no banco e no log, como antes
        var versaoParaExibir = VersaoParaExibir(versaoDoEntrada); // "1.0.0" nos textos de PARTIDA.md
        var etapa = EtapaDePartida.InstanciaUnica;
        try
        {
            if (opcoes.AguardarProcessoAnterior is { } processoAnterior)
            {
                // Iniciado pelo reinicio de uma restauracao (E6-5): so segue quando o processo anterior terminar (ou no limite), para a
                // recuperacao nao trocar dados\ com o banco do anterior ainda aberto. Nunca lanca.
                EsperaDoReinicio.Aguardar(processoAnterior, EsperaDoReinicio.LimitePadrao);
            }

            instancia = InstanciaUnica.Adquirir(opcoes.IdentificadorDaInstancia);
            if (!instancia.EhPrimeira)
            {
                return SairComoSegundaInstancia(instancia, aviso, versaoParaExibir);
            }

            aoConcluirEtapa(etapa);

            // So valida e resolve a raiz (RaizInvalida e da etapa Pastas): nada e criado em disco ainda.
            etapa = EtapaDePartida.Pastas;
            var pastas = opcoes.RaizDosDados is null ? PastasDoAplicativo.Padrao() : new PastasDoAplicativo(opcoes.RaizDosDados);

            etapa = EtapaDePartida.RecuperacaoDaRestauracao;
            var recuperacao = new RecuperacaoDeRestauracao(pastas, TimeProvider.System).Executar(instancia);
            var falhaAoGuardarOAviso = GuardarAvisoDaRestauracao(pastas, recuperacao);
            if (!recuperacao.PodeAbrir)
            {
                // dados\ nao existe e nao pode ser refeita: NAO cria banco vazio por cima. Nada foi apagado.
                log = TentarAbrirLogDaFalha(pastas, recuperacao, out pastaDeLogs);
                var resgate = LocalizadorDaPastaDeResgate.Descobrir(pastas);
                return Falhar(
                    etapa, instancia, log, aviso, null,
                    Falha(MotivoDaFalhaDePartida.RestauracaoIrrecuperavel, pastaDeLogs, opcoes, versaoParaExibir) with { PastaDeResgate = resgate, PastaDoAplicativo = pastas.Raiz },
                    recuperacao);
            }

            aoConcluirEtapa(etapa);

            etapa = EtapaDePartida.Pastas;
            pastas.GarantirCriadas();
            aoConcluirEtapa(etapa);

            etapa = EtapaDePartida.Log;
            pastaDeLogs = pastas.Logs;
            log = FabricaDeLog.Criar(pastas.Logs);
            RegistrarRecuperacao(log, recuperacao);
            if (falhaAoGuardarOAviso is not null)
            {
                log.Warning("O aviso da restauracao nao pode ser guardado ({Tipo}); so este registro o mostra.", falhaAoGuardarOAviso);
            }

            aoConcluirEtapa(etapa);

            etapa = EtapaDePartida.Configuracao;
            var arquivoDeConfiguracao = new ArquivoDeConfiguracaoLocal(pastas.ArquivoDeConfiguracao);
            var configuracao = arquivoDeConfiguracao.Ler();
            if (configuracao.LogDeDepuracao)
            {
                // O log nasce antes da config (a config pode estar corrompida e quer log); o nivel Debug so vale depois dela.
                log.Dispose();
                log = FabricaDeLog.Criar(pastas.Logs, depuracao: true);
            }

            aoConcluirEtapa(etapa);

            etapa = EtapaDePartida.VerificacaoDoWebView2;
            var versaoDoWebView2 = verificadorDeWebView2.VersaoInstalada();
            if (versaoDoWebView2 is null)
            {
                return Falhar(etapa, instancia, log, aviso, null, Falha(MotivoDaFalhaDePartida.WebView2Ausente, pastaDeLogs, opcoes, versaoParaExibir));
            }

            aoConcluirEtapa(etapa);

            var fabricaDeLoggers = FabricaDeLog.ComoFabricaDeLoggers(log);
            var servicos = RegistroDeServicos.Criar(new ContextoDePartida(
                instancia, pastas, arquivoDeConfiguracao, configuracao, fabricaDeLoggers, aviso, verificadorDeWebView2, versaoDoAplicativo, recuperacao,
                opcoes.RaizDosDados));

            etapa = EtapaDePartida.MigracaoDoBanco;
            var registro = servicos.GetRequiredService<ILogger<Partida>>();
            try
            {
                var migracao = servicos.GetRequiredService<MigradorDeBanco>().Migrar();
                registro.LogInformation(
                    "Banco pronto: versao {VersaoAnterior} para {VersaoAtual}, criado {BancoCriado}",
                    migracao.VersaoAnterior, migracao.VersaoAtual, migracao.BancoCriado);
                RecuperarIndiceInterrompido(servicos, registro);
                LimparStagingOrfao(servicos.GetRequiredService<IArmazenamentoArquivos>(), registro);
            }
            catch
            {
                servicos.Dispose();
                throw;
            }

            aoConcluirEtapa(etapa);
            registro.LogInformation(
                "Aplicativo iniciado: versao {VersaoDoAplicativo}, WebView2 Runtime {VersaoDoWebView2}",
                versaoDoAplicativo, versaoDoWebView2);
            return new Partida(DesfechoDaPartida.Aberto, null, instancia, log, servicos, recuperacao);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Falhar(etapa, instancia, log, aviso, ex, Falha(MotivoDaFalha(etapa, ex), pastaDeLogs, opcoes, versaoParaExibir));
        }
    }

    /// <summary>
    /// Livros que ficaram com a indexacao interrompida voltam a "nao indexado" (E5-2). Melhor esforco: nao e motivo para o app nao abrir, e o livro
    /// continua legivel; so o registro mostra a falha (sem caminho).
    /// </summary>
    private static void RecuperarIndiceInterrompido(ServiceProvider servicos, ILogger registro)
    {
        try
        {
            servicos.GetRequiredService<RecuperacaoDoIndiceInterrompido>().Executar();
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            registro.LogWarning("A recuperacao do indice interrompido nao foi feita ({Tipo}).", e.GetType().Name);
        }
    }

    /// <summary>
    /// Apaga <c>temp\import-*.part</c> deixados por uma execucao morta no meio de uma importacao (ARCHITECTURE 5.2; G6-A1). Seguro aqui porque a
    /// instancia unica ja foi adquirida (so este processo importa) e nenhuma importacao comecou; a recuperacao da restauracao ja rodou e
    /// <c>temp\restauracao-*</c> nao casa com o padrao. Melhor esforco: falha so vai para o log (sem caminho) e nunca derruba a partida.
    /// </summary>
    internal static void LimparStagingOrfao(IArmazenamentoArquivos armazenamento, ILogger registro)
    {
        try
        {
            var removidos = armazenamento.LimparStagingOrfaoAsync(CancellationToken.None).GetAwaiter().GetResult();
            if (removidos > 0)
            {
                registro.LogInformation("Staging orfao removido na partida: {Quantidade} arquivo(s)", removidos);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            registro.LogWarning("A limpeza do staging orfao nao foi feita ({Tipo}).", e.GetType().Name);
        }
    }

    /// <summary>
    /// Guarda o resultado da recuperacao (Restaurado ou NaoRestaurado) em <c>avisos\restauracao.json</c>, fora de <c>dados\</c> (E6-5), ANTES de qualquer
    /// outra etapa: se o aplicativo fechar sem a interface mostra-lo, ele continua la ate a pessoa dispensar. Melhor esforco: devolve o tipo da
    /// excecao (sem caminho) quando nao deu, para o log.
    /// </summary>
    private static string? GuardarAvisoDaRestauracao(PastasDoAplicativo pastas, ResultadoDaRecuperacao recuperacao)
    {
        try
        {
            new AvisoDaRestauracaoEmArquivo(pastas.ArquivoDoAvisoDaRestauracao).Gravar(recuperacao);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return e.GetType().Name;
        }
    }

    /// <summary>O registro da recuperacao (so ids, estados e numeros, sem caminhos) vai para o log assim que ele existe.</summary>
    private static void RegistrarRecuperacao(Logger log, ResultadoDaRecuperacao recuperacao)
    {
        foreach (var evento in recuperacao.EventosOuVazio)
        {
            if (evento.Grave)
            {
                log.Warning("Recuperacao da restauracao: {Evento}", evento.Texto);
            }
            else
            {
                log.Information("Recuperacao da restauracao: {Evento}", evento.Texto);
            }
        }

        if (recuperacao.Desfecho == DesfechoDaRecuperacao.Restaurado)
        {
            log.Information("Restauracao concluida na partida: {Livros} livro(s)", recuperacao.LivrosRestaurados);
        }
        else if (recuperacao.Erro is { } erro)
        {
            log.Warning("Restauracao nao concluida: {Codigo}", erro.Codigo.Valor);
        }
    }

    /// <summary>Melhor esforco: cria so a pasta de logs (nunca <c>dados\</c>) para o motivo da falha ficar registrado.</summary>
    private static Logger? TentarAbrirLogDaFalha(PastasDoAplicativo pastas, ResultadoDaRecuperacao recuperacao, out string? pastaDeLogs)
    {
        pastaDeLogs = null;
        try
        {
            Directory.CreateDirectory(pastas.Logs);
            var log = FabricaDeLog.Criar(pastas.Logs);
            pastaDeLogs = pastas.Logs;
            RegistrarRecuperacao(log, recuperacao);
            return log;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static Partida SairComoSegundaInstancia(InstanciaUnica instancia, IAvisoDeInicializacao aviso, string versaoDoAplicativo)
    {
        using (instancia)
        {
            if (instancia.AtivarPrimeira(LimiteParaAtivarPrimeira))
            {
                return new Partida(DesfechoDaPartida.SegundaInstancia, null, null, null, null);
            }
        }

        aviso.MostrarFalha(new FalhaDePartida(MotivoDaFalhaDePartida.SegundaInstanciaSemResposta, VersaoDoAplicativo: versaoDoAplicativo));
        return new Partida(DesfechoDaPartida.Falha, EtapaDePartida.InstanciaUnica, null, null, null);
    }

    private static Partida Falhar(
        EtapaDePartida etapa,
        InstanciaUnica? instancia,
        Logger? log,
        IAvisoDeInicializacao aviso,
        Exception? excecao,
        FalhaDePartida falha,
        ResultadoDaRecuperacao? recuperacao = null)
    {
        // Registra antes de liberar: o saneador do log remove caminhos da mensagem e da pilha.
        log?.Error(excecao, "Partida interrompida na etapa {Etapa}", etapa);
        log?.Dispose();
        instancia?.Dispose();
        aviso.MostrarFalha(falha);
        return new Partida(DesfechoDaPartida.Falha, etapa, null, null, null, recuperacao);
    }

    /// <summary>Versao no formato do texto de PARTIDA.md ("1.0.0"): so maior, menor e compilacao.</summary>
    internal static string VersaoParaExibir(Version? versao) =>
        versao is null ? "0.0.0" : $"{versao.Major}.{versao.Minor}.{Math.Max(0, versao.Build)}";

    private static FalhaDePartida Falha(MotivoDaFalhaDePartida motivo, string? pastaDeLogs, OpcoesDePartida opcoes, string versao) =>
        new(motivo, pastaDeLogs, opcoes.RaizDosDados, versao);

    /// <summary>Qual janela de PARTIDA.md cada falha mostra (tabela "Mapeamento com o codigo atual").</summary>
    internal static MotivoDaFalhaDePartida MotivoDaFalha(EtapaDePartida etapa, Exception excecao) => etapa switch
    {
        EtapaDePartida.Pastas when excecao is ArgumentException => MotivoDaFalhaDePartida.RaizInvalida,
        EtapaDePartida.Pastas => MotivoDaFalhaDePartida.Pastas,
        EtapaDePartida.Log => MotivoDaFalhaDePartida.Log,
        EtapaDePartida.MigracaoDoBanco when excecao is FalhaDeMigracaoException falha => falha.Motivo switch
        {
            MotivoFalhaMigracao.BancoAlheio => MotivoDaFalhaDePartida.BancoAlheio,
            MotivoFalhaMigracao.BancoMaisNovo => MotivoDaFalhaDePartida.BancoMaisNovo,
            MotivoFalhaMigracao.BancoDanificado => MotivoDaFalhaDePartida.BancoDanificado,
            MotivoFalhaMigracao.BancoEmUso => MotivoDaFalhaDePartida.BancoEmUso,
            MotivoFalhaMigracao.CopiaPreMigracaoFalhou => MotivoDaFalhaDePartida.CopiaDeSegurancaFalhou,
            _ => MotivoDaFalhaDePartida.AtualizacaoFalhou,
        },
        EtapaDePartida.MigracaoDoBanco => MotivoDaFalhaDePartida.BancoNaoAbriu,
        _ => MotivoDaFalhaDePartida.Inesperada,
    };
}
