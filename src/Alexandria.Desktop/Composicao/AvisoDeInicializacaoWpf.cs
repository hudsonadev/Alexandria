using System.Windows;
using Alexandria.Desktop.Janelas;

namespace Alexandria.Desktop.Composicao;

/// <summary>
/// Janelas de falha do ALEXANDRIA (PARTIDA.md, DEC-022): partida e falha geral. Nenhum MessageBox do sistema.
/// A falha de partida abre a janela pequena; a falha geral abre o dialogo modal sobre a janela principal, com veu.
/// </summary>
public sealed class AvisoDeInicializacaoWpf : IAvisoDeInicializacao
{
    private readonly Func<string?> _pastaDeLogs;

    /// <param name="pastaDeLogs">Pasta real dos logs, quando a partida ja a conhece (usada pelo dialogo de falha geral).</param>
    public AvisoDeInicializacaoWpf(Func<string?>? pastaDeLogs = null) => _pastaDeLogs = pastaDeLogs ?? (() => null);

    public void MostrarFalha(FalhaDePartida falha)
    {
        var janela = JanelaDePartida.Criar(TextosDePartida.Para(falha));
        janela.ShowDialog();
    }

    public void MostrarFalhaGeral(bool encerra)
    {
        var pasta = _pastaDeLogs();
        var modelo = encerra ? TextosDePartida.FalhaGeralQueFecha(pasta) : TextosDePartida.FalhaGeralQueContinua(pasta);
        var janela = JanelaDePartida.Criar(modelo);
        var dona = System.Windows.Application.Current?.MainWindow as JanelaAlexandria;
        if (dona is { IsVisible: true })
        {
            janela.Owner = dona;
            janela.ShowInTaskbar = false;
            janela.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dona.VeuAtivo = true;
        }

        try
        {
            janela.ShowDialog();
        }
        finally
        {
            if (dona is not null)
            {
                dona.VeuAtivo = false;
            }
        }
    }
}
