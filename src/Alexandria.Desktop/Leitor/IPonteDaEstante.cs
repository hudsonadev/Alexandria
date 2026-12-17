using Alexandria.Desktop.Estante;
using Alexandria.Domain;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// O que o <see cref="LeitorViewModel"/> pede à Estante sem conhecê-la (ARCHITECTURE 1.2): importar os arquivos que o Ctrl+O escolheu
/// e remover o livro da tela de erro "arquivo ausente". Quem implementa liga ao <see cref="EstanteViewModel"/> (<see cref="PonteDaEstante"/>).
/// </summary>
public interface IPonteDaEstante
{
    /// <summary>Há uma importação em andamento (o Ctrl+O não abre o seletor: igual à Estante, onde Importar dá lugar ao progresso).</summary>
    bool ImportacaoEmAndamento { get; }

    /// <summary>
    /// Começa a importar os arquivos (o <c>ImportarCaminhos</c> da Estante). A tarefa termina quando a importação termina; o Leitor
    /// não a espera: a Estante já está à vista e mostra o progresso.
    /// </summary>
    Task ImportarAsync(IReadOnlyList<string> caminhos);

    /// <summary>
    /// Fluxo de remoção da Estante a partir do Leitor (diálogo com a prévia, remoção, aviso). <c>true</c> se o livro saiu da biblioteca
    /// (o Leitor então volta para a Estante); <c>false</c> se a pessoa cancelou ou falhou (continua no erro).
    /// </summary>
    Task<bool> RemoverLivroAsync(LivroId id, string? titulo);

    /// <summary>
    /// "Indisponivel ate o backup terminar" enquanto um backup ou uma restauracao esta em andamento (importar e remover ficam desligados no
    /// Leitor tambem: Ctrl+O nao abre o seletor e o "Remover…" do erro "arquivo ausente" fica desligado com este motivo); nulo sem bloqueio.
    /// Membro com implementacao padrao: pontes de teste antigas continuam validas.
    /// </summary>
    string? MotivoDoBloqueio => null;

    /// <summary>O <see cref="MotivoDoBloqueio"/> mudou (o Leitor reavalia os comandos).</summary>
    event EventHandler? BloqueioMudou
    {
        add { }
        remove { }
    }

    /// <summary>
    /// "Restaurar de um backup…" da faixa de arquivo alterado (E7-5): abre o seletor do arquivo de backup (o do menu de três pontos da Estante) e devolve o caminho, ou nulo se
    /// a pessoa cancelou ou o backup não está disponível. NÃO inicia nada. Membro com implementação padrão: pontes de teste antigas continuam válidas.
    /// </summary>
    string? EscolherArquivoDeBackup() => null;

    /// <summary>A capa do livro mudou no Leitor ("Usar esta pagina como capa"): a Estante recarrega a lista e pede a nova imagem. Membro com implementacao padrao: pontes de teste antigas continuam validas.</summary>
    void AoMudarACapa(LivroId id)
    {
    }

    /// <summary>Segue no fluxo de restauração existente (inspeção, pergunta Agora × No backup, preparo, reinício) com o arquivo escolhido. A tarefa termina com o fluxo.</summary>
    Task RestaurarDeArquivoAsync(string arquivo) => Task.CompletedTask;
}

/// <summary>Liga o Leitor à Estante singleton.</summary>
public sealed class PonteDaEstante : IPonteDaEstante
{
    private readonly EstanteViewModel _estante;

    public PonteDaEstante(EstanteViewModel estante) => _estante = estante ?? throw new ArgumentNullException(nameof(estante));

    public bool ImportacaoEmAndamento => _estante.ImportacaoEmAndamento;

    public Task ImportarAsync(IReadOnlyList<string> caminhos) => _estante.ImportarArquivosAsync(caminhos);

    public Task<bool> RemoverLivroAsync(LivroId id, string? titulo) => _estante.RemoverLivroPeloLeitorAsync(id, titulo);

    public string? MotivoDoBloqueio => _estante.MotivoDoBloqueioDosLivros;

    public event EventHandler? BloqueioMudou
    {
        add => _estante.BloqueioMudou += value;
        remove => _estante.BloqueioMudou -= value;
    }

    public void AoMudarACapa(LivroId id) => _estante.AoMudarACapa(id);

    public string? EscolherArquivoDeBackup() => _estante.Backup?.EscolherArquivoParaRestaurarDoLeitor();

    public Task RestaurarDeArquivoAsync(string arquivo) => _estante.Backup?.RestaurarDeArquivoAsync(arquivo) ?? Task.CompletedTask;
}
