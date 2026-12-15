using Alexandria.Desktop.Estante;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

public enum TelaDaJanela
{
    Estante,
    Leitor,
}

/// <summary>
/// <see cref="IShell"/> da janela principal, sem tipos WPF: guarda qual tela esta a vista e avisa a janela (<see cref="TelaMudou"/>)
/// para ela trocar as visoes. Ao voltar para a Estante recarrega a lista (o Continuar passa a mostrar "Lido hoje, HH:mm" e o
/// progresso novo) e devolve o foco a capa do livro que acabou de ser lido. Tudo na thread da interface.
/// </summary>
public sealed class ShellDaJanela : IShell, IDisposable
{
    private readonly EstanteViewModel _estante;
    private readonly ILogger<ShellDaJanela> _log;
    private LivroId? _ultimoAberto;

    public ShellDaJanela(EstanteViewModel estante, ILogger<ShellDaJanela> log)
    {
        _estante = estante ?? throw new ArgumentNullException(nameof(estante));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _estante.AbrirLivroSolicitado += AoPedirAbertura;
    }

    public TelaDaJanela Tela { get; private set; } = TelaDaJanela.Estante;

    /// <summary>A tela a vista mudou (ou foi reafirmada). A janela troca as visoes e cuida do foco.</summary>
    public event EventHandler? TelaMudou;

    /// <summary>Quando a ultima recarga da Estante (depois de voltar) terminou; para testes e para a janela saber que o Continuar esta fresco.</summary>
    public Task RecargaDaEstante { get; private set; } = Task.CompletedTask;

    public void MostrarLeitor()
    {
        if (Tela == TelaDaJanela.Leitor)
        {
            return;
        }

        Tela = TelaDaJanela.Leitor;
        _estante.DefinirVisivel(false); // importacao em andamento: duplicata espera, avisos e erros ficam guardados
        TelaMudou?.Invoke(this, EventArgs.Empty);
    }

    public void MostrarEstante()
    {
        Tela = TelaDaJanela.Estante;
        TelaMudou?.Invoke(this, EventArgs.Empty);
        _estante.DefinirVisivel(true); // libera, na ordem, o que a importacao guardou enquanto o Leitor estava aberto
        // A Estante ja esta a vista (Esc nao espera o banco); a lista se atualiza em seguida.
        RecargaDaEstante = RecarregarEFocarAsync(_ultimoAberto);
    }

    public void Dispose() => _estante.AbrirLivroSolicitado -= AoPedirAbertura;

    private void AoPedirAbertura(object? remetente, LivroId id) => _ultimoAberto = id;

    private async Task RecarregarEFocarAsync(LivroId? livro)
    {
        try
        {
            await _estante.RecarregarAsync().ConfigureAwait(true);
            if (livro is { } id && Tela == TelaDaJanela.Estante)
            {
                _estante.FocarLivro(id);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Shell: a Estante nao foi recarregada ao voltar do Leitor.");
        }
    }
}
