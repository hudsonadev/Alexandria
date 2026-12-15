using Alexandria.Desktop.Servicos;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Fecha o Leitor antes de reiniciar (E6-5): <see cref="LeitorViewModel.EncerrarAsync"/> grava a posicao e fecha o documento no viewer. NAO
/// descarta o viewer (isso e do fechamento da janela): se o reinicio falhar e a pessoa cancelar a restauracao, o Leitor continua utilizavel.
/// </summary>
public sealed class FechadorDoLeitor : IFechadorDoLeitor
{
    private readonly LeitorViewModel _leitor;

    public FechadorDoLeitor(LeitorViewModel leitor) => _leitor = leitor ?? throw new ArgumentNullException(nameof(leitor));

    public Task FecharAsync() => _leitor.EncerrarAsync();
}
