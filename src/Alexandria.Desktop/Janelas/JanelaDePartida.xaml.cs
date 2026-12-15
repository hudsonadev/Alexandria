using System.Windows;
using Alexandria.Desktop.Servicos;

namespace Alexandria.Desktop.Janelas;

/// <summary>
/// Janela de falha de partida e dialogo de falha geral (PARTIDA.md 10.3 e 10.4): variante pequena, fundo pedra, so Fechar na faixa.
/// Substitui o MessageBox. O conteudo vem de <see cref="ModeloDaJanelaDePartida"/>; o comportamento, de <see cref="JanelaDePartidaViewModel"/>.
/// </summary>
public partial class JanelaDePartida : JanelaAlexandria
{
    public JanelaDePartida(JanelaDePartidaViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        Width = viewModel.Modelo.Largura;
        MostrarMarca = viewModel.Modelo.MostrarMarca;
        DataContext = viewModel;
        Closed += (_, _) => viewModel.Dispose();
    }

    /// <summary>Janela de partida com os servicos reais do Windows (a partida roda antes do conteiner de DI existir).</summary>
    public static JanelaDePartida Criar(ModeloDaJanelaDePartida modelo) =>
        new(new JanelaDePartidaViewModel(modelo, new AreaDeTransferenciaWpf(), new ExploradorDeArquivosWpf(), new DespachanteWpf(), TimeProvider.System));

    private void AoClicarEmSaida(object sender, RoutedEventArgs e) => Close();
}
