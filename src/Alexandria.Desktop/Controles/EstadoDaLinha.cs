using System.Windows;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// Estado so da tela, guardado na propria linha do painel: "esta linha esta perguntando se pode excluir". O destaque nao tem esse estado no
/// ViewModel (a pergunta de destaque com nota e da tela; a da nota e do ViewModel, <c>NotaDoPainel.PedindoExclusao</c>), entao a linha o
/// carrega como propriedade anexada e o modelo (template) reage a ela.
/// </summary>
public static class EstadoDaLinha
{
    public static readonly DependencyProperty ConfirmandoExclusaoProperty = DependencyProperty.RegisterAttached(
        "ConfirmandoExclusao", typeof(bool), typeof(EstadoDaLinha), new PropertyMetadata(false));

    public static bool GetConfirmandoExclusao(DependencyObject objeto) => (bool)objeto.GetValue(ConfirmandoExclusaoProperty);

    public static void SetConfirmandoExclusao(DependencyObject objeto, bool valor) => objeto.SetValue(ConfirmandoExclusaoProperty, valor);
}
