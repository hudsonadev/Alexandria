using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Alexandria.Desktop.Views;

/// <summary>A faixa de arquivo alterado (E7-5, Q-10 a; DEC-049): layout estreito, anuncio, foco depois do X. As acoes em si sao comandos do ViewModel.</summary>
public partial class LeitorView
{
    /// <summary>Abaixo desta largura (da faixa) as acoes descem para a segunda linha, sob o texto.</summary>
    internal const double LarguraMinimaDaFaixaEmUmaLinha = 760;

    private bool _acoesDaFaixaEmbaixo;

    /// <summary>As acoes da faixa estao na segunda linha (largura abaixo de 760). Para os testes.</summary>
    internal bool AcoesDaFaixaDeArquivoEmbaixo => _acoesDaFaixaEmbaixo;

    internal Border FaixaDeArquivo => FaixaDeArquivoAlterado;

    internal Button BotaoDispensarDaFaixa => BotaoDispensarArquivoAlterado;

    internal Button BotaoRestaurarDeUmBackup => BotaoRestaurarDaFaixa;

    internal Button BotaoAbrirAPastaDaFaixa => BotaoPastaDaFaixa;

    private void AoMudarOTamanhoDaFaixaDeArquivo(object sender, SizeChangedEventArgs e)
    {
        var estreita = e.NewSize.Width < LarguraMinimaDaFaixaEmUmaLinha;
        if (estreita == _acoesDaFaixaEmbaixo)
        {
            return;
        }

        _acoesDaFaixaEmbaixo = estreita;
        if (estreita)
        {
            Grid.SetRow(AcoesDaFaixaDeArquivo, 1);
            Grid.SetColumn(AcoesDaFaixaDeArquivo, 1);
            Grid.SetColumnSpan(AcoesDaFaixaDeArquivo, 2);
            AcoesDaFaixaDeArquivo.HorizontalAlignment = HorizontalAlignment.Left;
            AcoesDaFaixaDeArquivo.Margin = new Thickness(-12, 2, 0, 0); // o texto dos botoes fantasmas alinha com o texto acima (padding 12)
        }
        else
        {
            Grid.SetRow(AcoesDaFaixaDeArquivo, 0);
            Grid.SetColumn(AcoesDaFaixaDeArquivo, 2);
            Grid.SetColumnSpan(AcoesDaFaixaDeArquivo, 1);
            AcoesDaFaixaDeArquivo.HorizontalAlignment = HorizontalAlignment.Right;
            AcoesDaFaixaDeArquivo.Margin = new Thickness(0);
        }
    }

    /// <summary>O X da faixa: o foco vai para a pagina (a faixa some e o foco nao pode se perder). O comando grava a dispensa; este Click so move o foco.</summary>
    private void AoDispensarOAvisoDeArquivoAlterado(object sender, RoutedEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => FocarOViewer());

    /// <summary>Anuncio Polite das duas linhas, uma vez, quando a faixa aparece (nada ao sumir).</summary>
    private void AnunciarOArquivoAlterado()
    {
        if (_vm?.AvisoDeArquivoAlterado is not { } aviso)
        {
            AnuncioDeArquivoBloco.Text = string.Empty;
            return;
        }

        AnuncioDeArquivoBloco.Text = aviso.Completo;
        AutomationProperties.SetName(AnuncioDeArquivoBloco, aviso.Completo);
        if (UIElementAutomationPeer.CreatePeerForElement(AnuncioDeArquivoBloco) is { } par)
        {
            par.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    /// <summary>Anuncio Assertive do primeiro "Nao salvo" de uma nota (E7-5, A-06).</summary>
    private void AnunciarONaoSalvo()
    {
        var texto = _vm?.AnuncioUrgenteDaNota ?? string.Empty;
        AnuncioUrgenteDaNotaBloco.Text = texto;
        AutomationProperties.SetName(AnuncioUrgenteDaNotaBloco, texto);
        if (UIElementAutomationPeer.CreatePeerForElement(AnuncioUrgenteDaNotaBloco) is { } par)
        {
            par.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    internal string TextoDoAnuncioDeArquivo => AnuncioDeArquivoBloco.Text;

    internal string TextoDoAnuncioUrgenteDaNota => AnuncioUrgenteDaNotaBloco.Text;
}
