using Alexandria.Application.Backup;
using Alexandria.Desktop.Backup;

namespace Alexandria.Desktop.Estante;

// Bloqueio visivel durante backup e restauracao (E6-5, BACKUP-RESTAURACAO.md 4.4): importar, remover e editar ficam desligados com o motivo escrito;
// ler, marcar, destacar e anotar continuam. O estado vem do BackupDaEstanteViewModel (unica fonte: IServicoDeBackup.Estado).
public sealed partial class EstanteViewModel
{
    private EstadoDoBackup _estadoDoBackup = EstadoDoBackup.Ocioso;

    /// <summary>Backup, preparo de restauracao ou restauracao agendada em andamento: importar, remover e editar ficam indisponiveis.</summary>
    public bool BloqueadoPorBackup => _estadoDoBackup != EstadoDoBackup.Ocioso;

    /// <summary>"Indisponivel ate o backup terminar" (linha 12 tinta3 do menu do livro); nulo sem bloqueio.</summary>
    public string? MotivoDoBloqueioDosLivros => BloqueadoPorBackup ? TextosDeBackup.MotivoDoLivro(_estadoDoBackup) : null;

    /// <summary>"Remover indisponivel ate o backup terminar": o leitor de tela o anuncia quando Del e pressionado numa capa.</summary>
    public string? AnuncioDeRemocaoIndisponivel => BloqueadoPorBackup ? TextosDeBackup.RemoverIndisponivelPara(_estadoDoBackup) : null;

    /// <summary>A etiqueta do veu de arrastar recusado: "Espere o backup terminar para importar".</summary>
    public string TextoDoVeuBloqueado => TextosDeBackup.VeuDeArrastar(_estadoDoBackup);

    /// <summary>A barra de backup e o menu "..." (ligados pelo <see cref="BackupDaEstanteViewModel"/>).</summary>
    public BackupDaEstanteViewModel? Backup { get; internal set; }

    /// <summary>O estado do bloqueio mudou (para o Leitor, que tambem desliga Ctrl+O e o "Remover…" do erro A-01).</summary>
    public event EventHandler? BloqueioMudou;

    /// <summary>Chamado pelo <see cref="BackupDaEstanteViewModel"/> na thread da interface quando o estado da operacao muda.</summary>
    internal void AplicarEstadoDoBackup(EstadoDoBackup estado)
    {
        if (_estadoDoBackup == estado)
        {
            return;
        }

        _estadoDoBackup = estado;
        var motivo = MotivoDoBloqueioDosLivros;
        foreach (var item in Livros)
        {
            item.MotivoDoBloqueio = motivo;
        }

        OnPropertyChanged(nameof(BloqueadoPorBackup));
        OnPropertyChanged(nameof(MotivoDoBloqueioDosLivros));
        OnPropertyChanged(nameof(AnuncioDeRemocaoIndisponivel));
        OnPropertyChanged(nameof(TextoDoVeuBloqueado));
        ImportarCommand.NotifyCanExecuteChanged();
        BloqueioMudou?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Publica o aviso agora ou, com o Leitor aberto, quando a Estante voltar (nada aparece sobre o WebView2).</summary>
    internal void PublicarAviso(AvisoViewModel aviso) => PublicarQuandoVisivel(aviso);

    /// <summary>Executa agora ou, com o Leitor aberto, quando a Estante voltar.</summary>
    internal void ExecutarQuandoAEstanteEstiverVisivel(Action acao) => ExecutarQuandoVisivel(acao);

    /// <summary>Um backup ou uma restauracao esta em andamento: ignora pedidos de importar (arrastar, Ctrl+O, botao).</summary>
    private bool ImportacaoBloqueada => ImportacaoEmAndamento || BloqueadoPorBackup;
}
