using Alexandria.Application.Capas;
using Alexandria.Application.Leitura;
using Alexandria.Domain;

namespace Alexandria.Application.Backup.Guardas;

// Guardas das gravacoes de CONTEUDO (E6-5): posicao, marcadores, destaques e notas. So a restauracao AGENDADA as recusa (AguardandoReinicio):
// o que fosse gravado agora seria jogado fora na troca. Durante o backup elas continuam permitidas (o snapshot e um instante consistente).
// A listagem (leitura) nunca e guardada.

/// <summary>Recusa gravar a posicao de leitura com restauracao agendada.</summary>
public sealed class SalvarPosicaoGuardado : ISalvarPosicao
{
    private readonly ISalvarPosicao _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public SalvarPosicaoGuardado(ISalvarPosicao interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado> ExecutarAsync(LivroId livro, PontoDeLeitura ponto, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado.Falha(erro))
            : _interno.ExecutarAsync(livro, ponto, ct);
}

public sealed class AlternarMarcadorGuardado : IAlternarMarcador
{
    private readonly IAlternarMarcador _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public AlternarMarcadorGuardado(IAlternarMarcador interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<EstadoDoMarcador>> ExecutarAsync(LivroId livro, NumeroPagina pagina, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<EstadoDoMarcador>.Falha(erro))
            : _interno.ExecutarAsync(livro, pagina, ct);
}

public sealed class ExcluirMarcadorGuardado : IExcluirMarcador
{
    private readonly IExcluirMarcador _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public ExcluirMarcadorGuardado(IExcluirMarcador interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<MarcasDoLivro>> ExecutarAsync(LivroId livro, Guid marcadorId, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<MarcasDoLivro>.Falha(erro))
            : _interno.ExecutarAsync(livro, marcadorId, ct);
}

public sealed class ReinserirMarcadorGuardado : IReinserirMarcador
{
    private readonly IReinserirMarcador _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public ReinserirMarcadorGuardado(IReinserirMarcador interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<MarcasDoLivro>> ExecutarAsync(LivroId livro, Guid marcadorId, NumeroPagina pagina, DateTimeOffset criadoEm, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<MarcasDoLivro>.Falha(erro))
            : _interno.ExecutarAsync(livro, marcadorId, pagina, criadoEm, ct);
}

public sealed class CriarDestaqueGuardado : ICriarDestaque
{
    private readonly ICriarDestaque _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public CriarDestaqueGuardado(ICriarDestaque interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<ResultadoDoDestaque>> ExecutarAsync(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<ResultadoDoDestaque>.Falha(erro))
            : _interno.ExecutarAsync(livro, trechos, ct);
}

public sealed class ExcluirDestaqueGuardado : IExcluirDestaque
{
    private readonly IExcluirDestaque _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public ExcluirDestaqueGuardado(IExcluirDestaque interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<DestaquesDoLivro>> ExecutarAsync(LivroId livro, Guid destaqueId, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<DestaquesDoLivro>.Falha(erro))
            : _interno.ExecutarAsync(livro, destaqueId, ct);
}

/// <summary>Excluir destaque devolvendo a linha para o desfazer (E7-5): mesma classificacao de <see cref="ExcluirDestaqueGuardado"/> (conteudo).</summary>
public sealed class ExcluirDestaqueComDesfazerGuardado : IExcluirDestaqueComDesfazer
{
    private readonly IExcluirDestaqueComDesfazer _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public ExcluirDestaqueComDesfazerGuardado(IExcluirDestaqueComDesfazer interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<ExclusaoDeDestaque>> ExecutarAsync(LivroId livro, Guid destaqueId, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<ExclusaoDeDestaque>.Falha(erro))
            : _interno.ExecutarAsync(livro, destaqueId, ct);
}

/// <summary>Desfazer a exclusao de um destaque (E7-5): grava no banco, entao e escrita de conteudo como reinserir marcador.</summary>
public sealed class DesfazerExclusaoDeDestaqueGuardado : IDesfazerExclusaoDeDestaque
{
    private readonly IDesfazerExclusaoDeDestaque _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public DesfazerExclusaoDeDestaqueGuardado(IDesfazerExclusaoDeDestaque interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<DestaquesDoLivro>> ExecutarAsync(InstantaneoDeDestaque instantaneo, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<DestaquesDoLivro>.Falha(erro))
            : _interno.ExecutarAsync(instantaneo, ct);
}

public sealed class CriarNotaGuardado : ICriarNota
{
    private readonly ICriarNota _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public CriarNotaGuardado(ICriarNota interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<NotaDaSelecao>> DeSelecaoAsync(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<NotaDaSelecao>.Falha(erro))
            : _interno.DeSelecaoAsync(livro, trechos, ct);

    public Task<Resultado<NotaObtida>> DePaginaAsync(LivroId livro, NumeroPagina pagina, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<NotaObtida>.Falha(erro))
            : _interno.DePaginaAsync(livro, pagina, ct);

    public Task<Resultado<NotaObtida>> DoDestaqueAsync(LivroId livro, Guid destaqueId, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<NotaObtida>.Falha(erro))
            : _interno.DoDestaqueAsync(livro, destaqueId, ct);
}

public sealed class AtualizarNotaGuardado : IAtualizarNota
{
    private readonly IAtualizarNota _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public AtualizarNotaGuardado(IAtualizarNota interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<NotaDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, string corpo, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<NotaDoLivro>.Falha(erro))
            : _interno.ExecutarAsync(livro, notaId, corpo, ct);
}

public sealed class ExcluirNotaGuardado : IExcluirNota
{
    private readonly IExcluirNota _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public ExcluirNotaGuardado(IExcluirNota interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<NotasDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<NotasDoLivro>.Falha(erro))
            : _interno.ExecutarAsync(livro, notaId, ct);
}

/// <summary>Recusa gravar a escolha da capa com restauracao agendada (a escolha e do banco; durante o backup continua permitida, como a posicao).</summary>
public sealed class DefinirCapaDoLivroGuardado : IDefinirCapaDoLivro
{
    private readonly IDefinirCapaDoLivro _interno;
    private readonly ICoordenadorDeBackup _coordenador;

    public DefinirCapaDoLivroGuardado(IDefinirCapaDoLivro interno, ICoordenadorDeBackup coordenador)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
    }

    public Task<Resultado<CapaDoLivro>> ExecutarAsync(LivroId id, EscolhaDaCapa escolha, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<CapaDoLivro>.Falha(erro))
            : _interno.ExecutarAsync(id, escolha, ct);

    public Task<Resultado<CapaDoLivro>> EscolherPaginaAsync(LivroId id, int pagina, CancellationToken ct) =>
        _coordenador.RecusarEscrita(TipoDeEscrita.Conteudo) is { } erro
            ? Task.FromResult(Resultado<CapaDoLivro>.Falha(erro))
            : _interno.EscolherPaginaAsync(id, pagina, ct);
}
