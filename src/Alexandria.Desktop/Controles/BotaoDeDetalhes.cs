using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls.Primitives;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// "Detalhes" da tela de erro do Leitor (LEITOR-ERROS 2.2): um <see cref="ToggleButton"/> que, para o leitor de tela, também é recolhível
/// (padrões Toggle e ExpandCollapse: "Detalhes do erro, recolhido/expandido").
/// </summary>
public sealed class BotaoDeDetalhes : ToggleButton
{
    protected override AutomationPeer OnCreateAutomationPeer() => new Par(this);

    protected override void OnToggle()
    {
        var antes = IsChecked == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
        base.OnToggle();
        var depois = IsChecked == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
        if (antes != depois && UIElementAutomationPeer.FromElement(this) is Par par)
        {
            par.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, antes, depois);
        }
    }

    private sealed class Par(BotaoDeDetalhes dono) : ToggleButtonAutomationPeer(dono), IExpandCollapseProvider
    {
        public ExpandCollapseState ExpandCollapseState => dono.IsChecked == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public override object? GetPattern(PatternInterface padrao) =>
            padrao == PatternInterface.ExpandCollapse ? this : base.GetPattern(padrao);

        public void Expand() => dono.Dispatcher.Invoke(() => dono.IsChecked = true);

        public void Collapse() => dono.Dispatcher.Invoke(() => dono.IsChecked = false);
    }
}
