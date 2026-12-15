using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Viewer;
using Alexandria.Infrastructure.Armazenamento;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Monta a MainWindow com o Leitor de mentira (sem WebView2): o JanelaDoLeitor real e criado, mas nunca chega a abrir um viewer.</summary>
internal static class PilhaDoLeitor
{
    public static MainWindow JanelaPrincipal(EstanteViewModel estante) => Montar(estante).Janela;

    public static (MainWindow Janela, LeitorViewModel Leitor, ShellDaJanela Shell, ViewerFalso Viewer, AbrirEmMemoria Abrir) Montar(EstanteViewModel estante)
    {
        var registro = new Registro();
        var salvar = new SalvarEmMemoria(registro);
        var abrir = new AbrirEmMemoria(salvar);
        var viewer = new ViewerFalso(registro);
        var shell = new ShellDaJanela(estante, NullLogger<ShellDaJanela>.Instance);
        var leitor = new LeitorViewModel(abrir, salvar, new MarcadoresEmMemoria(), new MarcadoresEmMemoria(), new JanelaFalsa(registro, viewer), shell, new RelogioManual(), NullLoggerFactory.Instance);
        var janelaReal = new JanelaDoLeitor(new ArmazenamentoFalsoDoLeitor(), new PastasDoAplicativo(Path.Combine(Path.GetTempPath(), "alexandria-tests", "sem-uso")), NullLoggerFactory.Instance);
        var ligacao = new LigacaoEstanteLeitor(estante, leitor, NullLogger<LigacaoEstanteLeitor>.Instance);
        var janela = new MainWindow(new TamanhoDaJanela(1280, 800), estante, leitor, shell, janelaReal, ligacao, NullLogger<MainWindow>.Instance);
        return (janela, leitor, shell, viewer, abrir);
    }
}
