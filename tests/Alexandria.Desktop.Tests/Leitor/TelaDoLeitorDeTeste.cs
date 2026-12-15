using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Tests.Viewer;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Ajudas de arvore visual e de espera para os testes de interface do Leitor (E3-5).</summary>
internal static class AjudaDeUi
{
    public static IEnumerable<T> Descendentes<T>(DependencyObject raiz) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            if (filho is T t)
            {
                yield return t;
            }

            foreach (var neto in Descendentes<T>(filho))
            {
                yield return neto;
            }
        }
    }

    /// <summary>O elemento de nome <paramref name="nome"/> dentro do container de um item (ou de qualquer raiz).</summary>
    public static T Nomeado<T>(DependencyObject raiz, string nome) where T : FrameworkElement =>
        Descendentes<T>(raiz).FirstOrDefault(x => x.Name == nome) ?? throw new InvalidOperationException($"Nao achei {nome} em {raiz}.");

    public static DependencyObject Linha(ItemsControl lista, object item) =>
        lista.ItemContainerGenerator.ContainerFromItem(item) ?? throw new InvalidOperationException("O item ainda nao tem container (falta Atualizar?).");

    /// <summary>Aciona o botao pelo padrao Invoke da automacao (o mesmo caminho do leitor de tela): dispara Click e o Command, sem mouse real.</summary>
    public static void Clicar(Button botao) =>
        ((IInvokeProvider)new ButtonAutomationPeer(botao).GetPattern(PatternInterface.Invoke)!).Invoke();

    public static async Task EsperarAsync(Func<bool> condicao, string motivo)
    {
        for (var i = 0; i < 400 && !condicao(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condicao(), motivo);
    }

    public static void Bombear(Dispatcher d) => d.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
}

/// <summary>A ponte da Estante de mentira que anota na linha do tempo compartilhada (para conferir a ORDEM do Ctrl+O).</summary>
internal sealed class PonteRegistrada(Registro registro) : IPonteDaEstante
{
    public bool ImportacaoEmAndamento { get; set; }

    public List<IReadOnlyList<string>> Importados { get; } = [];

    public Task ImportarAsync(IReadOnlyList<string> caminhos)
    {
        registro.Anotar("ponte:importar");
        Importados.Add(caminhos);
        return Task.CompletedTask;
    }

    public Task<bool> RemoverLivroAsync(LivroId id, string? titulo)
    {
        registro.Anotar("ponte:remover");
        return Task.FromResult(false);
    }
}

/// <summary>
/// A LeitorView numa janela de teste (fora da tela, sem WebView2) com todos os fakes do E3-5 ligados (desfazer, Ctrl+O, Detalhes, pastas,
/// area de transferencia) e o relogio manual. Nunca abre dialogo de arquivos, nunca toca disco.
/// </summary>
internal sealed class TelaDoLeitor : IDisposable
{
    public TelaDoLeitor(double largura = 1280, double altura = 768, params int[] marcados)
    {
        Registro = new Registro();
        Salvar = new SalvarEmMemoria(Registro);
        Marcadores = new MarcadoresEmMemoria(Registro);
        Abrir = new AbrirEmMemoria(Salvar, Marcadores);
        Viewer = new ViewerFalso(Registro);
        Shell = new ShellFalso(Registro);
        Relogio = new RelogioManual();
        Reinserir = new ReinserirFalso(Marcadores);
        Ponte = new PonteRegistrada(Registro);
        Seletor = new SeletorFalso();
        Explorador = new ExploradorFalso();
        Pastas = new PastasFalsas();
        Area = new AreaFalsa();
        var colaboradores = new ColaboradoresDoLeitor
        {
            Identificar = new IdentificarFalso(Salvar),
            Reinserir = Reinserir,
            Estante = Ponte,
            Seletor = Seletor,
            Explorador = Explorador,
            Pastas = Pastas,
            Area = Area,
            Busca = Busca,
            ConstrutorDeConsulta = new Alexandria.Application.Busca.ConstrutorDeConsultaFts(),
            VersaoDoAplicativo = "1.0.0",
        };
        Vm = new LeitorViewModel(
            Abrir, Salvar, Marcadores, Marcadores, new JanelaFalsa(Registro, Viewer), Shell, Relogio, NullLoggerFactory.Instance, colaboradores: colaboradores);
        Vista = new LeitorView { DataContext = Vm, Width = largura, Height = altura };
        Janela = new Window
        {
            SizeToContent = SizeToContent.WidthAndHeight, Left = -20000, Top = 0, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Content = Vista,
        };
        Livro = Abrir.Semear(340);
        foreach (var p in marcados)
        {
            Marcadores.Semear(Livro.Id, p);
        }

        JanelasDeTeste.Mostrar(Janela);
        Atualizar();
    }

    public BuscaFalsa Busca { get; } = new();

    public Registro Registro { get; }

    public SalvarEmMemoria Salvar { get; }

    public MarcadoresEmMemoria Marcadores { get; }

    public AbrirEmMemoria Abrir { get; }

    public ViewerFalso Viewer { get; }

    public ShellFalso Shell { get; }

    public RelogioManual Relogio { get; }

    public ReinserirFalso Reinserir { get; }

    public PonteRegistrada Ponte { get; }

    public SeletorFalso Seletor { get; }

    public ExploradorFalso Explorador { get; }

    public PastasFalsas Pastas { get; }

    public AreaFalsa Area { get; }

    public LeitorViewModel Vm { get; }

    public LeitorView Vista { get; }

    public Window Janela { get; }

    public Livro Livro { get; }

    public async Task AbrirLivroAsync(int pagina = 1)
    {
        await Vm.AbrirAsync(Livro.Id);
        Viewer.Mudou(pagina);
        await AjudaDeUi.EsperarAsync(() => Vm.PaginaAtual == pagina, "o viewer nao chegou na pagina " + pagina);
        Atualizar();
    }

    public void Atualizar()
    {
        AjudaDeUi.Bombear(Janela.Dispatcher);
        Vista.UpdateLayout();
    }

    public void Dispose() => Janela.Close();
}

/// <summary>
/// A MainWindow de verdade (Estante + Leitor + camada de dialogos) com a Estante REAL (casos de uso falsos) e o Leitor ligado a ela pela
/// <see cref="PonteDaEstante"/> real. Os dois lados falam pelo ShellDaJanela, como no app. Sem WebView2, sem seletor real, sem disco.
/// </summary>
internal sealed class JanelaCompleta
{
    public JanelaCompleta()
    {
        C = new Cenario();
        Registro = new Registro();
        Salvar = new SalvarEmMemoria(Registro);
        Marcadores = new MarcadoresEmMemoria(Registro);
        Abrir = new AbrirEmMemoria(Salvar, Marcadores);
        Viewer = new ViewerFalso(Registro);
        // A Estante com o despachante de VERDADE (marshal para a thread da interface, como no app): o DespachanteImediato dos outros testes levantaria
        // PropertyChanged na thread do lote e a camada de dialogos so veria a mudanca depois.
        Estante = new EstanteViewModel(
            C.Consultar, C.Previsao, C.Remover, C.Editar, C.Importar, new Alexandria.Desktop.Servicos.DespachanteWpf(), C.Seletor, C.Explorador, C.Relogio,
            NullLogger<EstanteViewModel>.Instance);
        Shell = new ShellDaJanela(Estante, NullLogger<ShellDaJanela>.Instance);
        Relogio = new RelogioManual();
        Seletor = new SeletorFalso();
        Explorador = new ExploradorFalso();
        Area = new AreaFalsa();
        var colaboradores = new ColaboradoresDoLeitor
        {
            Identificar = new IdentificarFalso(Salvar),
            Reinserir = new ReinserirFalso(Marcadores),
            Estante = new PonteDaEstante(Estante),
            Seletor = Seletor,
            Explorador = Explorador,
            Pastas = new PastasFalsas(),
            Area = Area,
            VersaoDoAplicativo = "1.0.0",
        };
        Leitor = new LeitorViewModel(
            Abrir, Salvar, Marcadores, Marcadores, new JanelaFalsa(Registro, Viewer), Shell, Relogio, NullLoggerFactory.Instance, colaboradores: colaboradores);
        var janelaReal = new JanelaDoLeitor(
            new ArmazenamentoFalsoDoLeitor(), new PastasDoAplicativo(Path.Combine(Path.GetTempPath(), "alexandria-tests", "sem-uso")), NullLoggerFactory.Instance);
        Ligacao = new LigacaoEstanteLeitor(Estante, Leitor, NullLogger<LigacaoEstanteLeitor>.Instance);
        Janela = new MainWindow(new TamanhoDaJanela(1280, 800), Estante, Leitor, Shell, janelaReal, Ligacao, NullLogger<MainWindow>.Instance)
        {
            Left = -20000,
            Top = 0,
            ShowInTaskbar = false,
        };
    }

    public Cenario C { get; }

    public EstanteViewModel Estante { get; }

    public Registro Registro { get; }

    public SalvarEmMemoria Salvar { get; }

    public MarcadoresEmMemoria Marcadores { get; }

    public AbrirEmMemoria Abrir { get; }

    public ViewerFalso Viewer { get; }

    public ShellDaJanela Shell { get; }

    public RelogioManual Relogio { get; }

    public SeletorFalso Seletor { get; }

    public ExploradorFalso Explorador { get; }

    public AreaFalsa Area { get; }

    public LeitorViewModel Leitor { get; }

    public LigacaoEstanteLeitor Ligacao { get; }

    public MainWindow Janela { get; }

    public Livro Livro { get; private set; } = null!;

    /// <summary>Semeia um livro no Leitor, mostra a Estante com ele e mostra a janela.</summary>
    public async Task IniciarAsync(int totalPaginas = 340)
    {
        Livro = Abrir.Semear(totalPaginas);
        C.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(Dados.Resumo(Livro.Titulo, Livro.Autor, id: Livro.Id)));
        await Estante.CarregarAsync();
        JanelasDeTeste.Mostrar(Janela);
        Atualizar();
    }

    /// <summary>Abre o livro pela capa da Estante (o caminho do app) e espera a abertura terminar.</summary>
    public async Task AbrirPelaEstanteAsync()
    {
        Estante.Livros[0].AbrirCommand.Execute(null);
        await Ligacao.UltimaAbertura;
        Atualizar();
    }

    public void Atualizar()
    {
        AjudaDeUi.Bombear(Janela.Dispatcher);
        Janela.UpdateLayout();
    }

    public async Task EncerrarAsync()
    {
        await Leitor.EncerrarAsync();
        Janela.Close();
        Estante.Dispose();
        C.Dispose();
    }

}
