using Alexandria.Desktop.Viewer.Protocolo;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Selecao de texto do Leitor (E4-1). Contrato para a tela (a barra Destacar/Anotar e do E4-2/E4-3; nada e gravado aqui):
/// <list type="bullet">
/// <item><see cref="SelecaoAtual"/> e a ultima descricao que o viewer mandou (<c>selecaoMudou</c>); <see cref="TemSelecao"/>,
/// <see cref="Incompleta"/>, <see cref="Citacao"/> e <see cref="Paginas"/> a repetem como propriedades observaveis.</item>
/// <item><see cref="PodeGravarSelecao"/> e a regra que a tela usa para habilitar Destacar e Anotar: ha selecao e ela esta inteira
/// descrita. <see cref="Incompleta"/> com <see cref="TemSelecao"/> = mostrar "Selecione no maximo duas paginas por vez" (opcao A, 3.6).</item>
/// <item><see cref="LimparSelecaoCommand"/> tira a selecao (no viewer e aqui, na hora). Vale so com selecao.</item>
/// <item>A selecao zera ao voltar, fechar, abrir outro livro ou quando o viewer cai. So vale no estado Lendo.</item>
/// </list>
/// </summary>
public sealed partial class LeitorViewModel
{
    /// <summary>A selecao atual (nunca nula): <see cref="SelecaoDoLeitor.Vazia"/> quando nao ha.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemSelecao), nameof(Incompleta), nameof(Citacao), nameof(Paginas), nameof(PodeGravarSelecao))]
    [NotifyCanExecuteChangedFor(nameof(LimparSelecaoCommand))]
    private SelecaoDoLeitor _selecaoAtual = SelecaoDoLeitor.Vazia;

    public bool TemSelecao => SelecaoAtual.TemSelecao;

    /// <summary>A descricao nao cobre toda a selecao: nao grave destaque a partir dela (ver <see cref="SelecaoDoLeitor"/>).</summary>
    public bool Incompleta => SelecaoAtual.Incompleta;

    public string Citacao => SelecaoAtual.Citacao;

    public IReadOnlyList<PaginaSelecionada> Paginas => SelecaoAtual.Paginas;

    public bool PodeGravarSelecao => SelecaoAtual.PodeGravar;

    private void AoMudarSelecao(SelecaoDoLeitor selecao)
    {
        if (Estado != EstadoDoLeitor.Lendo)
        {
            return; // depois de voltar (ou antes de abrir): descartada
        }

        SelecaoAtual = selecao;
    }

    /// <summary>
    /// A selecao que um comando do host (Ctrl+H, Ctrl+J) pegou ao ser acionado ainda e a MAIS RECENTE que o viewer informou, e inteira? Os
    /// comandos esperam numa fila antes de gravar; se a selecao mudou nesse intervalo (cresceu para 3 paginas, foi limpa), nao se grava a velha.
    /// </summary>
    private bool SelecaoAindaVale(SelecaoDoLeitor pegada) => SelecaoAtual.PodeGravar && SelecaoAtual.Equals(pegada);

    private bool PodeLimparASelecao => TemSelecao;

    /// <summary>Tira a selecao. A tela nao precisa esperar o viewer: o estado local zera na hora e o viewer confirma depois.</summary>
    [RelayCommand(CanExecute = nameof(PodeLimparASelecao))]
    public async Task LimparSelecaoAsync()
    {
        SelecaoAtual = SelecaoDoLeitor.Vazia;
        if (_viewer is not { } viewer || !_documentoNoViewer)
        {
            return;
        }

        try
        {
            var enviou = await viewer.LimparSelecaoAsync().ConfigureAwait(true);
            if (enviou.Falhou)
            {
                _log.LogInformation("Leitor: o viewer nao limpou a selecao ({Codigo}).", enviou.Erro.Codigo);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            _log.LogWarning(e, "Leitor: erro ao limpar a selecao no viewer.");
        }
    }
}
