using Alexandria.Application.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Application.Backup.Guardas;

// Guardas (decoradores) das gravacoes ESTRUTURAIS (E6-5): importar, remover e editar. Cada uma pergunta ao coordenador ANTES de chamar o caso
// de uso de verdade; recusado = Resultado de falha operacao_bloqueada_pelo_backup, sem tocar em nada. Um backup que comeca no meio de uma
// chamada ja em andamento nao a interrompe: o que ja passou da guarda termina (o snapshot do banco e consistente de qualquer jeito).

/// <summary>Recusa importar UM livro durante backup, preparo ou restauracao agendada. Tambem protege cada item de um lote em andamento.</summary>
public sealed class ImportarUmLivroGuardado : IImportarUmLivro
{
    private readonly IImportarUmLivro _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public ImportarUmLivroGuardado(IImportarUmLivro interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<ResultadoDaImportacao>> ExecutarAsync(string caminhoOrigem, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Estrutural) is { } erro
            ? Task.FromResult(Resultado<ResultadoDaImportacao>.Falha(erro))
            : _interno.ExecutarAsync(caminhoOrigem, ct);

    public Task<Resultado<ResultadoDaImportacao>> ExecutarAsync(
        string caminhoOrigem, bool aceitarDuplicata, IProgress<AndamentoDoLivro>? andamento, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Estrutural) is { } erro
            ? Task.FromResult(Resultado<ResultadoDaImportacao>.Falha(erro))
            : _interno.ExecutarAsync(caminhoOrigem, aceitarDuplicata, andamento, ct);
}

/// <summary>Recusa iniciar um lote de importacao. O estado do lote continua sendo o do lote de verdade.</summary>
public sealed class ImportarLivrosGuardado : IImportarLivros
{
    private readonly IImportarLivros _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public ImportarLivrosGuardado(IImportarLivros interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public EstadoDoLote Estado => _interno.Estado;

    public Task<Resultado<ResumoDoLote>> ExecutarAsync(
        IReadOnlyList<string> caminhos, IResolvedorDeDuplicata? duplicatas, IProgress<ProgressoDoLote>? progresso, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Estrutural) is { } erro
            ? Task.FromResult(Resultado<ResumoDoLote>.Falha(erro))
            : _interno.ExecutarAsync(caminhos, duplicatas, progresso, ct);
}

/// <summary>Recusa remover livro (a remocao leva o PDF para a Lixeira; o backup nao pode perde-lo no meio).</summary>
public sealed class RemoverLivroGuardado : IRemoverLivro
{
    private readonly IRemoverLivro _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public RemoverLivroGuardado(IRemoverLivro interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<RelatorioRemocao>> ExecutarAsync(LivroId id, ModoRemocao modo, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Estrutural) is { } erro
            ? Task.FromResult(Resultado<RelatorioRemocao>.Falha(erro))
            : _interno.ExecutarAsync(id, modo, ct);
}

/// <summary>Recusa editar titulo e autor.</summary>
public sealed class EditarMetadadosGuardado : IEditarMetadados
{
    private readonly IEditarMetadados _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public EditarMetadadosGuardado(IEditarMetadados interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<Livro>> ExecutarAsync(LivroId id, MetadadosEditaveis novos, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Estrutural) is { } erro
            ? Task.FromResult(Resultado<Livro>.Falha(erro))
            : _interno.ExecutarAsync(id, novos, ct);
}
