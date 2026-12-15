using System.Windows;
using System.Windows.Controls;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Decorador do <see cref="IAtualizarNota"/> que falha quando o teste pede (o rodape "Nao salvo").</summary>
internal sealed class AtualizarNotaQueFalha(IAtualizarNota interna) : IAtualizarNota
{
    public CodigoErro? Falha { get; set; }

    public Task<Resultado<NotaDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, string corpo, CancellationToken ct) =>
        Falha is { } codigo
            ? Task.FromResult(Resultado<NotaDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo)))
            : interna.ExecutarAsync(livro, notaId, corpo, ct);
}

/// <summary>Decorador do <see cref="ICriarNota"/> que falha quando o teste pede (a faixa de erro de anotacao).</summary>
internal sealed class CriarNotaQueFalha(ICriarNota interna) : ICriarNota
{
    public CodigoErro? Falha { get; set; }

    private Task<Resultado<T>> Ou<T>(Func<Task<Resultado<T>>> real) =>
        Falha is { } codigo ? Task.FromResult(Resultado<T>.Falha(CodigosDeErro.ErroPadrao(codigo))) : real();

    public Task<Resultado<NotaDaSelecao>> DeSelecaoAsync(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, CancellationToken ct) =>
        Ou(() => interna.DeSelecaoAsync(livro, trechos, ct));

    public Task<Resultado<NotaObtida>> DePaginaAsync(LivroId livro, NumeroPagina pagina, CancellationToken ct) =>
        Ou(() => interna.DePaginaAsync(livro, pagina, ct));

    public Task<Resultado<NotaObtida>> DoDestaqueAsync(LivroId livro, Guid destaqueId, CancellationToken ct) =>
        Ou(() => interna.DoDestaqueAsync(livro, destaqueId, ct));
}

/// <summary>
/// A LeitorView numa janela de teste (fora da tela, sem WebView2) com o ViewModel ligado aos casos de uso REAIS de destaque e nota sobre um
/// SQLite REAL numa pasta temporaria (nada em %LocalAppData%). Relogio manual (autosave de 600 ms) e viewer falso. Nunca toca em livros/.
/// </summary>
internal sealed class TelaDeAnotacoes : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "alexandria-anotacoes-ui-" + Guid.NewGuid().ToString("N"));
    private readonly FabricaDeConexaoSqlite _fabrica;

    public TelaDeAnotacoes(double largura = 1280, double altura = 768, SituacaoTexto situacao = SituacaoTexto.Ok, bool comViewerDeMentira = false)
    {
        Directory.CreateDirectory(_pasta);
        _fabrica = new FabricaDeConexaoSqlite(Path.Combine(_pasta, "alexandria.db"));
        new MigradorDeBanco(_fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();
        Registro = new Registro();
        Relogio = new RelogioManual();
        Viewer = new ViewerFalso(Registro);
        Shell = new ShellFalso(Registro);
        var salvar = new SalvarEmMemoria(Registro);
        var abrir = new AbrirEmMemoria(salvar, new MarcadoresEmMemoria(Registro));
        var escrita = new FabricaDeUnidadeDeTrabalho(_fabrica);
        Atualizacao = new AtualizarNotaQueFalha(new AtualizarNota(escrita, TimeProvider.System, NullLogger<AtualizarNota>.Instance));
        Criacao = new CriarNotaQueFalha(new CriarNota(escrita, TimeProvider.System, NullLogger<CriarNota>.Instance));
        var excluir = new ExcluirDestaque(escrita, NullLogger<ExcluirDestaque>.Instance);
        Desfazer = new DesfazerExclusaoQueFalha(new DesfazerExclusaoDeDestaque(escrita, NullLogger<DesfazerExclusaoDeDestaque>.Instance));
        var colaboradores = new ColaboradoresDoLeitor
        {
            CriarDestaque = new CriarDestaque(escrita, TimeProvider.System, NullLogger<CriarDestaque>.Instance),
            ListarDestaques = new ListarDestaquesDoLivro(new ConsultasDeLivros(_fabrica), new ConsultasDeDestaques(_fabrica), NullLogger<ListarDestaquesDoLivro>.Instance),
            ExcluirDestaque = excluir,
            ExcluirDestaqueComDesfazer = excluir,
            DesfazerExclusaoDeDestaque = Desfazer,
            ConferirArquivo = Conferencia,
            DispensarAvisoDeArquivoAlterado = Dispensa,
            Area = Area,
            CriarNota = Criacao,
            AtualizarNota = Atualizacao,
            ExcluirNota = new ExcluirNota(escrita, NullLogger<ExcluirNota>.Instance),
            ListarNotas = new ListarNotasDoLivro(new ConsultasDeLivros(_fabrica), new ConsultasDeNotas(_fabrica), NullLogger<ListarNotasDoLivro>.Instance),
        };
        Vm = new LeitorViewModel(
            abrir, salvar, new MarcadoresEmMemoria(Registro), new MarcadoresEmMemoria(Registro), new JanelaFalsa(Registro, Viewer), Shell, Relogio,
            NullLoggerFactory.Instance, colaboradores: colaboradores);
        Vista = new LeitorView { DataContext = Vm, Width = largura, Height = altura };
        if (comViewerDeMentira)
        {
            // O WebView2 de mentira: algo focavel dentro da area do viewer (NoViewer = IsKeyboardFocusWithin da area).
            DentroDoViewer = new Button { Focusable = true, Name = "ViewerDeMentira" };
            Vista.PainelDoViewer.Children.Add(DentroDoViewer);
        }

        Janela = new Window
        {
            SizeToContent = SizeToContent.WidthAndHeight, Left = -20000, Top = 0, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Content = Vista,
        };
        Livro = abrir.Semear(340, situacao: situacao);
        Task.Run(async () =>
        {
            await using var trabalho = await escrita.CriarAsync(CancellationToken.None);
            await trabalho.Livros.AdicionarAsync(Livro, CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }).GetAwaiter().GetResult();
        JanelasDeTeste.Mostrar(Janela);
        Atualizar();
    }

    public Registro Registro { get; }

    public RelogioManual Relogio { get; }

    public ViewerFalso Viewer { get; }

    public ShellFalso Shell { get; }

    public AtualizarNotaQueFalha Atualizacao { get; }

    public CriarNotaQueFalha Criacao { get; }

    public DesfazerExclusaoQueFalha Desfazer { get; }

    public ConferirArquivoFalso Conferencia { get; } = new();

    public DispensarAvisoFalso Dispensa { get; } = new();

    public AreaFalsa Area { get; } = new();

    public LeitorViewModel Vm { get; }

    public LeitorView Vista { get; }

    public Window Janela { get; }

    public Livro Livro { get; }

    public Button? DentroDoViewer { get; }

    public async Task AbrirLivroAsync(int pagina = 5)
    {
        await Vm.AbrirAsync(Livro.Id);
        Viewer.Mudou(pagina);
        await AjudaDeUi.EsperarAsync(() => Vm.PaginaAtual == pagina, "o viewer nao chegou na pagina " + pagina);
        Atualizar();
    }

    public static SelecaoDoLeitor Selecao(int pagina, string citacao) =>
        new(true, [new PaginaSelecionada(pagina, [new RetanguloNormalizado(0.1, 0.2, 0.5, 0.25)], citacao)], false);

    /// <summary>Destaca e anota um trecho (a nota nasce vazia e em edicao). Devolve a nota.</summary>
    public async Task<NotaDoPainel> AnotarAsync(int pagina, string citacao = "trecho anotado", string? corpo = null)
    {
        Viewer.Selecionou(Selecao(pagina, citacao));
        await Vm.AnotarSelecaoCommand.ExecuteAsync(null);
        var nota = Vm.Notas.Single(n => n.Pagina == pagina && n.Citacao == citacao);
        if (corpo is not null)
        {
            nota.Corpo = corpo;
            await Vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        }

        Atualizar();
        return nota;
    }

    public async Task<DestaqueDoPainel> DestacarAsync(int pagina, string citacao = "trecho destacado")
    {
        Viewer.Selecionou(Selecao(pagina, citacao));
        await Vm.DestacarSelecaoCommand.ExecuteAsync(null);
        Atualizar();
        return Vm.DestaquesNoPainel.Single(d => d.Pagina == pagina && d.Citacao == citacao);
    }

    public void Atualizar()
    {
        AjudaDeUi.Bombear(Janela.Dispatcher);
        Vista.UpdateLayout();
    }

    public void Dispose()
    {
        try
        {
            Vm.EncerrarAsync().GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException)
        {
            // a janela ja foi encerrada pelo teste
        }

        Janela.Close();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_pasta, true);
        }
        catch (IOException)
        {
            // pasta temporaria: o proximo ciclo do sistema limpa
        }
    }
}
