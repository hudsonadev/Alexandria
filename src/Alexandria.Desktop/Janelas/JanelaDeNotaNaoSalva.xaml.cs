using System.Windows;

namespace Alexandria.Desktop.Janelas;

/// <summary>
/// Pergunta ao fechar o app com uma nota que não foi gravada (E7-5, A-06): "Fechar sem a nota" · "Copiar e fechar" · "Voltar à nota" (foco, Enter, Esc e o X). Variante pequena, pedra, com a
/// marca na faixa. O comportamento é do <see cref="JanelaDeNotaNaoSalvaViewModel"/>; <see cref="Escolher"/> mostra a janela e devolve a decisão.
/// </summary>
public partial class JanelaDeNotaNaoSalva : JanelaAlexandria
{
    private readonly JanelaDeNotaNaoSalvaViewModel _modelo;

    public JanelaDeNotaNaoSalva(JanelaDeNotaNaoSalvaViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        _modelo = viewModel;
        Width = 480;
        MostrarMarca = true;
        DataContext = viewModel;
        viewModel.PedirParaFechar += (_, _) => Close();
    }

    internal System.Windows.Controls.Button BotaoFecharSemANotaDaJanela => BotaoFecharSemANota;

    internal System.Windows.Controls.Button BotaoCopiarEFecharDaJanela => BotaoCopiarEFechar;

    internal System.Windows.Controls.Button BotaoVoltarANotaDaJanela => BotaoVoltarANota;

    /// <summary>Mostra a janela (modal ao <paramref name="dona"/> quando ela está visível) e devolve a decisão; fechar de qualquer outro jeito (X, Esc) é voltar à nota.</summary>
    public DecisaoDaNotaNaoSalva Escolher(Window? dona)
    {
        if (dona is { IsVisible: true })
        {
            Owner = dona;
        }

        ShowDialog();
        return _modelo.Decisao;
    }

    private void AoFecharSemANota(object sender, RoutedEventArgs e) => _modelo.FecharSemANota();

    private void AoCopiarEFechar(object sender, RoutedEventArgs e) => _modelo.CopiarEFechar();

    private void AoVoltarANota(object sender, RoutedEventArgs e) => _modelo.VoltarANota();
}
