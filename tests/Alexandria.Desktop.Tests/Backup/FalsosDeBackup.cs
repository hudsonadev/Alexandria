using Alexandria.Application.Backup;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Backup;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Servicos;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Backup;

/// <summary>
/// O <see cref="IServicoDeBackup"/> de teste: cada operacao devolve o que o teste mandar e, se o teste quiser, fica parada numa
/// <see cref="TaskCompletionSource"/> ate ser solta (para observar o estado "em andamento" da tela). Nada toca disco.
/// </summary>
internal sealed class ServicoDeBackupFalso : IServicoDeBackup
{
    private EstadoDoBackup _estado = EstadoDoBackup.Ocioso;

    public EstadoDoBackup Estado => _estado;

    public bool OperacaoEmAndamento => _estado != EstadoDoBackup.Ocioso;

    public string? MotivoDoBloqueio => OperacaoEmAndamento ? "bloqueado" : null;

    public bool ImportacaoEmAndamento { get; set; }

    public string? MotivoDeBackupIndisponivel => OperacaoEmAndamento || ImportacaoEmAndamento ? "indisponivel" : null;

    public event EventHandler<MudancaDeEstadoDoBackup>? EstadoMudou;

    public string? PastaLembrada { get; set; }

    public UltimoBackup? UltimoBackup { get; set; }

    public RestauracaoAgendada? RestauracaoAgendadaAtual { get; set; }

    public AvisoDaRestauracao? Aviso { get; set; }

    public int Dispensados { get; private set; }

    public LivrosSemPdf LivrosSemPdf { get; set; } = new(0, []);

    /// <summary>Resposta do backup; nulo = fica esperando <see cref="LiberarBackup"/>.</summary>
    public Resultado<InfoBackup>? RespostaDoBackup { get; set; }

    public Resultado<InfoBackup> RespostaDaInspecao { get; set; } = Resultado<InfoBackup>.Ok(InfoDeTeste());

    public Resultado<RestauracaoAgendada>? RespostaDaRestauracao { get; set; }

    public Resultado RespostaDoCancelamento { get; set; } = Resultado.Ok();

    public TaskCompletionSource<bool> Liberar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool EsperarNaRestauracao { get; set; }

    public bool EsperarNaInspecao { get; set; }

    /// <summary>O servico ja gravou o diario: ignora o cancelamento e termina com sucesso (a tela precisa desfazer o agendamento).</summary>
    public bool IgnorarOCancelamento { get; set; }

    public List<string> PastasDoBackup { get; } = [];

    public List<string> ArquivosInspecionados { get; } = [];

    public List<string> ArquivosRestaurados { get; } = [];

    public List<Guid> Cancelados { get; } = [];

    public List<ProgressoDaOperacao> ProgressoParaEmitir { get; } = [];

    public static InfoBackup InfoDeTeste(
        int livros = 11, int marcadores = 4, int destaques = 6, int notas = 7, IReadOnlyList<string>? ausentes = null,
        IReadOnlyList<string>? divergentes = null, ContagensDoBackup? atuais = null, int esquema = 3, int? esquemaDoApp = 3,
        string caminho = @"D:\Backups\ALEXANDRIA-2026-12-05-0930.alexandria-backup") =>
        new(
            caminho, 1_288_490_189L, new DateTimeOffset(2026, 12, 5, 9, 30, 0, TimeSpan.Zero), 1, "1.0.0", esquema,
            new ContagensDoBackup(livros, marcadores, destaques, notas), livros - (ausentes?.Count ?? 0), ausentes ?? [], divergentes ?? [],
            atuais ?? new ContagensDoBackup(12, 5, 8, 9), esquemaDoApp);

    public void MudarEstado(EstadoDoBackup novo)
    {
        var anterior = _estado;
        _estado = novo;
        EstadoMudou?.Invoke(this, new MudancaDeEstadoDoBackup(anterior, novo, MotivoDaMudancaDeEstado.Iniciada, null));
    }

    public void LiberarBackup() => Liberar.TrySetResult(true);

    public async Task<Resultado<InfoBackup>> FazerBackupAsync(string pastaDestino, IProgress<ProgressoDaOperacao>? progresso, CancellationToken ct)
    {
        PastasDoBackup.Add(pastaDestino);
        MudarEstado(EstadoDoBackup.FazendoBackup);
        try
        {
            foreach (var p in ProgressoParaEmitir)
            {
                progresso?.Report(p);
            }

            if (RespostaDoBackup is null)
            {
                await Liberar.Task.WaitAsync(ct).ConfigureAwait(false);
                return Resultado<InfoBackup>.Ok(InfoDeTeste());
            }

            ct.ThrowIfCancellationRequested();
            return RespostaDoBackup;
        }
        finally
        {
            MudarEstado(EstadoDoBackup.Ocioso);
        }
    }

    public async Task<Resultado<InfoBackup>> InspecionarAsync(string arquivoBackup, CancellationToken ct)
    {
        ArquivosInspecionados.Add(arquivoBackup);
        if (EsperarNaInspecao)
        {
            await Liberar.Task.WaitAsync(ct).ConfigureAwait(false);
        }

        return RespostaDaInspecao;
    }

    public async Task<Resultado<RestauracaoAgendada>> RestaurarAsync(string arquivoBackup, IProgress<ProgressoDaOperacao>? progresso, CancellationToken ct)
    {
        ArquivosRestaurados.Add(arquivoBackup);
        MudarEstado(EstadoDoBackup.PreparandoRestauracao);
        try
        {
            foreach (var p in ProgressoParaEmitir)
            {
                progresso?.Report(p);
            }

            if (EsperarNaRestauracao)
            {
                if (IgnorarOCancelamento)
                {
                    await Liberar.Task.ConfigureAwait(false);
                }
                else
                {
                    await Liberar.Task.WaitAsync(ct).ConfigureAwait(false);
                }
            }

            var resposta = RespostaDaRestauracao ?? Resultado<RestauracaoAgendada>.Ok(Agendada());
            MudarEstado(resposta.Sucesso ? EstadoDoBackup.AguardandoReinicio : EstadoDoBackup.Ocioso);
            return resposta;
        }
        catch
        {
            MudarEstado(EstadoDoBackup.Ocioso);
            throw;
        }
    }

    public static RestauracaoAgendada Agendada() =>
        new(Guid.NewGuid(), "ALEXANDRIA-2026-12-05-0930.alexandria-backup", new ContagensDoBackup(11, 4, 6, 7), new ContagensDoBackup(12, 5, 8, 9), false, [], DateTimeOffset.UtcNow);

    public Task<Resultado> CancelarRestauracaoAgendadaAsync(Guid id, CancellationToken ct)
    {
        Cancelados.Add(id);
        if (RespostaDoCancelamento.Sucesso)
        {
            MudarEstado(EstadoDoBackup.Ocioso);
        }

        return Task.FromResult(RespostaDoCancelamento);
    }

    public AvisoDaRestauracao? ObterAvisoDaRestauracao() => Aviso;

    public void DispensarAvisoDaRestauracao()
    {
        Dispensados++;
        Aviso = null;
    }

    public Task<Resultado<LivrosSemPdf>> ConsultarLivrosSemPdfAsync(CancellationToken ct) => Task.FromResult(Resultado<LivrosSemPdf>.Ok(LivrosSemPdf));
}

internal sealed class EscolhedorFalso : IEscolhedorDeBackup
{
    public string? Pasta { get; set; }

    public string? Arquivo { get; set; }

    public Queue<string?> Arquivos { get; } = new();

    public List<string?> PastasIniciais { get; } = [];

    public int Pedidos { get; private set; }

    public int PedidosDeArquivo { get; private set; }

    public string? EscolherPasta(string? pastaInicial)
    {
        Pedidos++;
        PastasIniciais.Add(pastaInicial);
        return Pasta;
    }

    public string? EscolherArquivoDeBackup(string? pastaInicial)
    {
        PedidosDeArquivo++;
        return Arquivos.Count > 0 ? Arquivos.Dequeue() : Arquivo;
    }
}

/// <summary>Registra a ORDEM das chamadas do fluxo de reinicio: fechar o Leitor, reiniciar, encerrar o aplicativo.</summary>
internal sealed class RegistroDeOrdem
{
    public List<string> Passos { get; } = [];

    public void Anotar(string passo)
    {
        lock (Passos)
        {
            Passos.Add(passo);
        }
    }
}

internal sealed class ReiniciadorFalso(RegistroDeOrdem ordem) : IReiniciadorDoApp
{
    public bool Falha { get; set; }

    public int Chamadas { get; private set; }

    public Resultado Reiniciar()
    {
        Chamadas++;
        ordem.Anotar("reiniciar");
        return Falha ? Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.ReinicioFalhou)) : Resultado.Ok();
    }
}

internal sealed class EncerradorFalso(RegistroDeOrdem ordem) : IEncerradorDoApp
{
    public int Chamadas { get; private set; }

    public void Encerrar()
    {
        Chamadas++;
        ordem.Anotar("encerrar");
    }
}

internal sealed class FechadorFalso(RegistroDeOrdem ordem) : IFechadorDoLeitor
{
    public Task FecharAsync()
    {
        ordem.Anotar("fechar-leitor");
        return Task.CompletedTask;
    }
}

internal sealed class LocaisFalsos : ILocaisDoAplicativo
{
    public string PastaDosLivros => @"C:\ALEXANDRIA-teste\dados\livros";

    public string PastaDeLogs => @"C:\ALEXANDRIA-teste\logs";

    public string PastaDadosAnterior => @"C:\ALEXANDRIA-teste\dados.anterior";

    public string DiscoDosDados => "C:";
}

/// <summary>A Estante de sempre (fakes dos casos de uso) com o <see cref="BackupDaEstanteViewModel"/> ligado a um servico de backup falso.</summary>
internal sealed class CenarioDeBackup : IDisposable
{
    /// <param name="noDispatcher">Testes de tela: o servico responde em thread do pool e quem toca a interface volta ao Dispatcher (como no app).</param>
    public CenarioDeBackup(bool noDispatcher = false)
    {
        Estante = Base.Estante;
        Backup = new BackupDaEstanteViewModel(
            Servico, Estante, Escolhedor, Base.Explorador, Reiniciador, Fechador, Encerrador, Locais,
            noDispatcher ? new Alexandria.Desktop.Servicos.DespachanteWpf() : new DespachanteImediato(), Base.Relogio,
            NullLogger<BackupDaEstanteViewModel>.Instance, "1.0.0");
    }

    public Cenario Base { get; } = new();

    public EstanteViewModel Estante { get; }

    public BackupDaEstanteViewModel Backup { get; }

    public ServicoDeBackupFalso Servico { get; } = new();

    public EscolhedorFalso Escolhedor { get; } = new();

    public RegistroDeOrdem Ordem { get; } = new();

    public ReiniciadorFalso Reiniciador => _reiniciador ??= new(Ordem);

    public EncerradorFalso Encerrador => _encerrador ??= new(Ordem);

    public FechadorFalso Fechador => _fechador ??= new(Ordem);

    public LocaisFalsos Locais { get; } = new();

    public ExploradorFalso Explorador => Base.Explorador;

    public RelogioManual Relogio => Base.Relogio;

    private ReiniciadorFalso? _reiniciador;
    private EncerradorFalso? _encerrador;
    private FechadorFalso? _fechador;

    public IReadOnlyList<AvisoViewModel> Avisos => Estante.Avisos.Ativos;

    public async Task CarregarLivrosAsync(params LivroResumo[] livros) => await Base.CarregarCom(Dados.Estado(livros));

    public static Task EsperarAsync(Func<bool> condicao, string descricao) => Cenario.AguardarAsync(condicao, descricao);

    /// <summary>Espera o dialogo atual ser de um tipo e o devolve.</summary>
    public async Task<T> EsperarDialogoAsync<T>() where T : class
    {
        await EsperarAsync(() => Estante.Dialogos.Atual is T, "dialogo " + typeof(T).Name);
        return (T)(object)Estante.Dialogos.Atual!;
    }

    public void Dispose()
    {
        Backup.Dispose();
        Base.Dispose();
    }
}
