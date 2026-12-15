using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Alexandria.Desktop.Backup;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Leitor;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop;

public partial class MainWindow : Janelas.JanelaAlexandria
{
    /// <summary>Area util minima do desenho (G3): 1024 x 700 px, fora a barra de titulo nativa.</summary>
    private const double LarguraUtilMinima = 1024;
    private const double AlturaUtilMinima = 700;

    /// <summary>Prazo para gravar a posicao e fechar o documento ao sair; passado isto a janela fecha de qualquer jeito.</summary>
    private static readonly TimeSpan PrazoParaEncerrar = TimeSpan.FromSeconds(5);

    private readonly EstanteViewModel _estante;
    private readonly BackupDaEstanteViewModel? _backup;
    private readonly LeitorViewModel _leitor;
    private readonly ShellDaJanela _shell;
    private readonly JanelaDoLeitor _janelaDoLeitor;
    private readonly LigacaoEstanteLeitor _ligacao;
    private readonly ILogger<MainWindow> _log;
    private bool _encerrando;
    private bool _podeFechar;
    private bool _sessaoEncerrando;

    /// <summary>Prazo da ultima tentativa de gravar notas quando o Windows encerra a sessao (sem janela; nunca segura o desligamento por mais que isto).</summary>
    internal static readonly TimeSpan PrazoDoEncerramentoDaSessao = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Pergunta ao fechar com uma nota que nao foi gravada (E7-5, A-06): por padrao a janela propria <see cref="Janelas.JanelaDeNotaNaoSalva"/> (modal a esta). Os testes de interface
    /// trocam por uma resposta pronta, sem abrir janela.
    /// </summary>
    internal Func<NotaNaoSalvaAoFechar, Janelas.DecisaoDaNotaNaoSalva>? PerguntarSobreANotaNaoSalva { get; set; }

    public MainWindow(
        TamanhoDaJanela tamanho,
        EstanteViewModel estante,
        LeitorViewModel leitor,
        ShellDaJanela shell,
        JanelaDoLeitor janelaDoLeitor,
        LigacaoEstanteLeitor ligacao,
        ILogger<MainWindow> log,
        BackupDaEstanteViewModel? backup = null)
    {
        InitializeComponent();
        _estante = estante;
        _backup = backup;
        _leitor = leitor;
        _shell = shell;
        _janelaDoLeitor = janelaDoLeitor;
        _ligacao = ligacao;
        _log = log;
        DataContext = estante;
        VisaoDoLeitor.DataContext = leitor;
        janelaDoLeitor.Anfitriao = VisaoDoLeitor.PainelDoViewer;
        shell.TelaMudou += AoMudarATela;
        Width = tamanho.Largura;
        Height = tamanho.Altura;
        Loaded += (_, _) =>
        {
            AplicarTamanhoMinimo();
            _ = _backup?.MostrarAvisoDaVoltaAsync() ?? Task.CompletedTask; // restauracao que terminou, falhou ou ficou ambigua: aviso persistente ate dispensar
        };
        Closing += AoFechar;
        if (System.Windows.Application.Current is { } aplicativo)
        {
            aplicativo.SessionEnding += AoEncerrarASessao;
        }

        Closed += (_, _) =>
        {
            if (System.Windows.Application.Current is { } app)
            {
                app.SessionEnding -= AoEncerrarASessao;
            }

            _shell.TelaMudou -= AoMudarATela;
            _ligacao.Dispose();
            _backup?.Dispose();
            _shell.Dispose();
            _estante.Dispose();
        };
    }

    /// <summary>A tela do Leitor (para os testes de interface).</summary>
    internal Views.LeitorView LeitorView => VisaoDoLeitor;

    internal Views.EstanteView EstanteView => Estante;

    private void AplicarTamanhoMinimo()
    {
        // Largura e altura da janela incluem a moldura nativa; soma o que nao e area util.
        var conteudo = (FrameworkElement)Content;
        MinWidth = LarguraUtilMinima + (ActualWidth - conteudo.ActualWidth);
        MinHeight = AlturaUtilMinima + (ActualHeight - conteudo.ActualHeight);
    }

    private void AoMudarATela(object? sender, EventArgs e)
    {
        if (_shell.Tela == TelaDaJanela.Leitor)
        {
            Estante.Visibility = Visibility.Collapsed;
            VisaoDoLeitor.Visibility = Visibility.Visible;
            return;
        }

        VisaoDoLeitor.Visibility = Visibility.Collapsed;
        Estante.Visibility = Visibility.Visible;
        // O Leitor escondido tirou o foco do teclado; a Estante o recebe de volta (a capa lida o recebe quando a lista recarrega).
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Estante.Focus());
    }

    /// <summary>
    /// O Windows esta encerrando a sessao (desligar, sair): SEM janela e sem cancelar (E7-5, A-06). Uma ultima tentativa de gravar as notas, limitada a
    /// <see cref="PrazoDoEncerramentoDaSessao"/>, e o resultado vai para o log; o desligamento nunca fica refem de uma nota.
    /// </summary>
    internal void AoEncerrarASessao(object? sender, SessionEndingCancelEventArgs e)
    {
        _sessaoEncerrando = true;
        try
        {
            if (!_leitor.TentarGravarNotasAoEncerrarASessao(PrazoDoEncerramentoDaSessao))
            {
                _log.LogWarning("Janela: o Windows esta encerrando a sessao e uma nota ficou sem gravar.");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.LogError(ex, "Janela: erro ao gravar as notas no encerramento da sessao.");
        }
    }

    /// <summary>
    /// Fechar a janela com um livro aberto: grava a posicao e fecha o documento ANTES de destruir o viewer (ARCHITECTURE 3.9), com prazo.
    /// Sem viewer nenhum fecha na hora.
    /// </summary>
    private async void AoFechar(object? sender, CancelEventArgs e)
    {
        if (_podeFechar || (!_janelaDoLeitor.TemViewer && _leitor.Estado == EstadoDoLeitor.Ocioso && _backup?.TemOperacaoCancelavel != true))
        {
            return;
        }

        e.Cancel = true;
        if (_encerrando)
        {
            return;
        }

        _encerrando = true;
        var voltouParaANota = false;
        try
        {
            // Nota com texto que nao foi gravado (E7-5, A-06): uma ultima tentativa e, se continuar sem gravar, a janela propria pergunta. Vem ANTES de cancelar o backup:
            // "Voltar a nota" nao pode deixar o app meio desmontado. No encerramento da sessao do Windows nao ha pergunta.
            if (!_sessaoEncerrando && await PerguntarSeHaNotaNaoSalvaAsync().ConfigureAwait(true))
            {
                voltouParaANota = true; // "Voltar a nota": a janela principal continua como estava (o finally abaixo nao fecha nada)
                return;
            }

            // Backup ou preparo em andamento: cancela (sem perguntar; o arquivo incompleto e apagado) e so entao fecha.
            if (_backup is not null)
            {
                await _backup.CancelarOperacaoEmAndamentoAsync(PrazoParaEncerrar).ConfigureAwait(true);
            }
            var encerramento = EncerrarOLeitorAsync();
            if (await Task.WhenAny(encerramento, Task.Delay(PrazoParaEncerrar)).ConfigureAwait(true) != encerramento)
            {
                _log.LogWarning("Janela: o leitor nao encerrou em {Segundos} s; a janela fecha mesmo assim.", PrazoParaEncerrar.TotalSeconds);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.LogError(ex, "Janela: erro ao encerrar o leitor.");
        }
        finally
        {
            if (voltouParaANota)
            {
                _encerrando = false;
            }
            else
            {
                _podeFechar = true;
                // Close() dentro do proprio Closing (quando o encerramento termina sem esperar nada) lanca InvalidOperationException: adia.
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Normal, Close);
            }
        }
    }

    /// <summary>
    /// Verdadeiro se o fechamento deve ser desfeito ("Voltar a nota"). Faz a ultima tentativa de gravar; se algo continua sem gravar, pergunta. "Copiar e fechar" copia primeiro (se a copia falhar
    /// a janela fica e nada fecha); "Fechar sem a nota" registra no log que o texto se perdeu.
    /// </summary>
    private async Task<bool> PerguntarSeHaNotaNaoSalvaAsync()
    {
        var pendente = await _leitor.UltimaTentativaDeSalvarAsync().ConfigureAwait(true);
        if (pendente is null)
        {
            return false;
        }

        Janelas.DecisaoDaNotaNaoSalva decisao;
        if (PerguntarSobreANotaNaoSalva is { } resposta)
        {
            decisao = resposta(pendente);
        }
        else
        {
            var modelo = new Janelas.JanelaDeNotaNaoSalvaViewModel(pendente.Pagina, pendente.TituloDoLivro, () => _leitor.CopiarOTextoParaFechar(pendente.Nota));
            decisao = new Janelas.JanelaDeNotaNaoSalva(modelo).Escolher(this);
        }

        switch (decisao)
        {
            case Janelas.DecisaoDaNotaNaoSalva.FecharSemANota:
                _log.LogWarning("Janela: o app fechou com o texto da nota da p. {Pagina} sem gravar (escolha da pessoa).", pendente.Pagina);
                return false;
            case Janelas.DecisaoDaNotaNaoSalva.CopiarEFechar:
                return false; // a janela so devolve isto depois de a copia dar certo
            default:
                _leitor.MostrarANotaNaoSalva(pendente.Nota);
                return true;
        }
    }

    private async Task EncerrarOLeitorAsync()
    {
        await _leitor.EncerrarAsync().ConfigureAwait(true);
        await _janelaDoLeitor.DescartarAsync().ConfigureAwait(true);
    }

    /// <summary>Traz a janela a frente quando uma segunda instancia pede (ARCHITECTURE 5.2).</summary>
    public void TrazerParaFrente()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();

        // O Windows pode so piscar o botao da barra de tarefas se este processo nao for o da frente.
        // Alternar Topmost eleva a janela sem deixa-la sempre no topo.
        Topmost = true;
        Topmost = false;
    }
}
