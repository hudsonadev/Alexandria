using CommunityToolkit.Mvvm.ComponentModel;

namespace Alexandria.Desktop.Estante.Dialogos;

/// <summary>
/// Dialogo modal dentro da janela (veu + cartao, receitas.md). O ViewModel nao conhece janela: a Estante expoe o dialogo
/// atual e a tela o desenha. <see cref="Fechado"/> termina quando a pessoa escolhe qualquer saida, inclusive Esc.
/// </summary>
public abstract class DialogoViewModel : ObservableObject
{
    private readonly TaskCompletionSource _fechado = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Fechado => _fechado.Task;

    /// <summary>Nome do dialogo para leitor de tela (o titulo).</summary>
    public abstract string NomeAcessivel { get; }

    internal Action<DialogoViewModel>? AoFechar { get; set; }

    /// <summary>Esc: a saida segura de cada dialogo (a opcao menos destrutiva).</summary>
    public abstract void Cancelar();

    protected void Fechar()
    {
        if (_fechado.TrySetResult())
        {
            AoFechar?.Invoke(this);
        }
    }
}

/// <summary>Fila de dialogos: um por vez, na ordem em que foram pedidos (duplicata e erro de importacao podem chegar juntos).</summary>
public sealed class FilaDeDialogos : ObservableObject
{
    private readonly Queue<DialogoViewModel> _espera = new();
    private DialogoViewModel? _atual;

    public DialogoViewModel? Atual
    {
        get => _atual;
        private set
        {
            if (SetProperty(ref _atual, value))
            {
                OnPropertyChanged(nameof(TemDialogo));
            }
        }
    }

    public bool TemDialogo => Atual is not null;

    /// <summary>Mostra o dialogo (agora ou quando os anteriores fecharem). Termina quando ele fecha. So na thread da interface.</summary>
    public Task MostrarAsync(DialogoViewModel dialogo)
    {
        ArgumentNullException.ThrowIfNull(dialogo);
        if (dialogo.Fechado.IsCompleted)
        {
            return dialogo.Fechado;
        }

        dialogo.AoFechar = AoFecharDialogo;
        if (Atual is null)
        {
            Atual = dialogo;
        }
        else
        {
            _espera.Enqueue(dialogo);
        }

        return dialogo.Fechado;
    }

    private void AoFecharDialogo(DialogoViewModel fechado)
    {
        if (!ReferenceEquals(fechado, Atual))
        {
            return;
        }

        Atual = null;
        while (_espera.Count > 0)
        {
            var proximo = _espera.Dequeue();
            if (!proximo.Fechado.IsCompleted)
            {
                Atual = proximo;
                break;
            }
        }
    }
}
