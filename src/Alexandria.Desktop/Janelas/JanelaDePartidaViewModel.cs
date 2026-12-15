using Alexandria.Desktop.Servicos;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Alexandria.Desktop.Janelas;

/// <summary>
/// Comportamento da janela de partida (PARTIDA.md 10.3): "Copiar endereco" vira "✓ Copiado" por 2 s e volta; "Abrir pasta de
/// logs" abre o Explorer e, se falhar, o botao some (o caminho continua escrito). Sem Dispatcher: usa as portas da Desktop.
/// </summary>
public sealed partial class JanelaDePartidaViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan DuracaoDoCopiado = TimeSpan.FromSeconds(2);

    private readonly IAreaDeTransferencia _area;
    private readonly IExploradorDeArquivos _explorador;
    private readonly IDespachanteDaUi _ui;
    private readonly TimeProvider _relogio;
    private ITimer? _temporizador;
    private bool _liberado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RotuloDoCopiar))]
    private bool _copiado;

    [ObservableProperty]
    private bool _podeAbrirLogs;

    [ObservableProperty]
    private bool _podeAbrirPastaDoAplicativo;

    public JanelaDePartidaViewModel(
        ModeloDaJanelaDePartida modelo,
        IAreaDeTransferencia area,
        IExploradorDeArquivos explorador,
        IDespachanteDaUi ui,
        TimeProvider relogio)
    {
        Modelo = modelo ?? throw new ArgumentNullException(nameof(modelo));
        _area = area ?? throw new ArgumentNullException(nameof(area));
        _explorador = explorador ?? throw new ArgumentNullException(nameof(explorador));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        PodeAbrirLogs = modelo.TemPastaDeLogs;
        PodeAbrirPastaDoAplicativo = modelo.TemPastaDoAplicativo;
    }

    public ModeloDaJanelaDePartida Modelo { get; }

    public string Titulo => Modelo.Titulo;

    /// <summary>Titulo e texto, para o leitor de tela ler ao abrir.</summary>
    public string DescricaoAcessivel => string.Join(" ", Modelo.Blocos.OfType<ParagrafoDePartida>().Select(p => p.Texto));

    public string RotuloDoCopiar => Copiado ? TextosDePartida.RotuloCopiado : TextosDePartida.RotuloCopiar;

    [RelayCommand]
    private void CopiarEndereco()
    {
        if (Modelo.Url is null || !_area.CopiarTexto(Modelo.Url))
        {
            return;
        }

        Copiado = true;
        _temporizador?.Dispose();
        _temporizador = _relogio.CreateTimer(
            _ => _ui.Postar(() =>
            {
                if (!_liberado)
                {
                    Copiado = false;
                }
            }),
            null, DuracaoDoCopiado, Timeout.InfiniteTimeSpan);
    }

    [RelayCommand]
    private void AbrirPastaDeLogs()
    {
        if (Modelo.PastaDeLogs is { } pasta && !_explorador.AbrirPasta(pasta))
        {
            PodeAbrirLogs = false;
        }
    }

    /// <summary>"Abrir a pasta do ALEXANDRIA" (restauracao irrecuperavel): abre a pasta com logs, dados.anterior e temp; se o Explorer falhar o botao some.</summary>
    [RelayCommand]
    private void AbrirPastaDoAplicativo()
    {
        if (Modelo.PastaDoAplicativo is { } pasta && !_explorador.AbrirPasta(pasta))
        {
            PodeAbrirPastaDoAplicativo = false;
        }
    }

    public void Dispose()
    {
        _liberado = true;
        _temporizador?.Dispose();
    }
}
