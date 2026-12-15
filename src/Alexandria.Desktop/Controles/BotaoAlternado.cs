using System.Windows.Controls.Primitives;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// Botao com estado alternado (pressionado/nao) para o leitor de tela (FLUXO 5: marcador e painel). Quem manda no estado e o ViewModel ou
/// a tela: um clique NAO muda <see cref="ToggleButton.IsChecked"/> por conta propria, so executa o comando. Assim o estado mostrado e sempre
/// o real (a pagina esta marcada, o painel esta aberto), mesmo se a operacao falhar ou chegar depois.
/// <para>
/// O padrao Toggle da automacao (UI Automation, leitores de tela) chama <see cref="OnToggle"/> sem passar pelo clique: aqui isso tambem
/// executa o comando, uma vez, para o botao funcionar por qualquer caminho.
/// </para>
/// </summary>
public sealed class BotaoAlternado : ToggleButton
{
    private bool _emClique;

    protected override void OnClick()
    {
        _emClique = true;
        try
        {
            base.OnClick(); // chama OnToggle (nada) e depois executa o Command
        }
        finally
        {
            _emClique = false;
        }
    }

    protected override void OnToggle()
    {
        if (_emClique)
        {
            return;
        }

        if (Command is { } comando && comando.CanExecute(CommandParameter))
        {
            comando.Execute(CommandParameter);
        }
    }
}
