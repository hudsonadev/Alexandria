using Alexandria.Desktop.Estante;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Liga "abrir livro" da Estante (clique na capa, Enter, faixa Continuar) ao <see cref="LeitorViewModel"/>. Fica fora das duas telas
/// para nenhuma conhecer a outra (ARCHITECTURE 1.2). Uma falha inesperada vai para o log; as esperadas ja viram o estado de erro do Leitor.
/// </summary>
public sealed class LigacaoEstanteLeitor : IDisposable
{
    private readonly EstanteViewModel _estante;
    private readonly LeitorViewModel _leitor;
    private readonly ILogger<LigacaoEstanteLeitor> _log;

    public LigacaoEstanteLeitor(EstanteViewModel estante, LeitorViewModel leitor, ILogger<LigacaoEstanteLeitor> log)
    {
        _estante = estante ?? throw new ArgumentNullException(nameof(estante));
        _leitor = leitor ?? throw new ArgumentNullException(nameof(leitor));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _estante.AbrirLivroSolicitado += AoPedirAbertura;
    }

    /// <summary>A abertura mais recente, para testes esperarem o fim.</summary>
    public Task UltimaAbertura { get; private set; } = Task.CompletedTask;

    public void Dispose() => _estante.AbrirLivroSolicitado -= AoPedirAbertura;

    private void AoPedirAbertura(object? remetente, LivroId id) => UltimaAbertura = AbrirComSegurancaAsync(id);

    private async Task AbrirComSegurancaAsync(LivroId id)
    {
        try
        {
            await _leitor.AbrirAsync(id).ConfigureAwait(true);
        }
        catch (ObjectDisposedException)
        {
            // A janela esta fechando: o leitor ja foi descartado.
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao abrir o livro.");
        }
    }
}
