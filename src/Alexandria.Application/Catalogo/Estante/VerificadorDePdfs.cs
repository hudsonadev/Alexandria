using Alexandria.Application.Armazenamento;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>Um livro cujo PDF nao esta em <c>dados\livros</c>. So o titulo (do banco), nunca o caminho.</summary>
public sealed record LivroSemPdf(LivroId Id, string Titulo);

/// <summary>
/// Livros sem o PDF (E6-5): <see cref="Total"/> e a contagem completa; <see cref="Livros"/> traz os primeiros (ate
/// <see cref="VerificadorDePdfs.LimiteDaLista"/>, em ordem alfabetica) para o "Ver quais".
/// </summary>
public sealed record LivrosSemPdf(int Total, IReadOnlyList<LivroSemPdf> Livros)
{
    public static LivrosSemPdf Nenhum { get; } = new(0, []);
}

/// <summary>Confere se os PDFs dos livros existem em <c>dados\livros</c> (so leitura; nunca lanca por arquivo ou banco).</summary>
public interface IVerificadorDePdfs
{
    /// <summary>Dos livros pedidos, os que estao sem o PDF. Uma checagem de existencia por livro (com cache de poucos segundos).</summary>
    Task<IReadOnlySet<LivroId>> AusentesEntreAsync(IReadOnlyCollection<LivroId> ids, CancellationToken ct);

    /// <summary>Todos os livros sem PDF (contagem e lista curta de titulos), para o aviso "voltaram sem o PDF" depois de restaurar.</summary>
    Task<Domain.Resultado<LivrosSemPdf>> ListarAusentesAsync(CancellationToken ct);
}

/// <summary>
/// <see cref="IVerificadorDePdfs"/> sobre o cadastro e o armazenamento. A existencia de cada arquivo fica em cache por <see cref="ValidadeDoCache"/>
/// (a Estante recarrega a lista a cada tecla da busca; sem cache seriam N checagens por tecla). A checagem roda fora da thread de quem chamou.
/// </summary>
public sealed class VerificadorDePdfs : IVerificadorDePdfs
{
    public const int LimiteDaLista = 200;
    public static readonly TimeSpan ValidadeDoCache = TimeSpan.FromSeconds(10);

    private readonly IConsultasDeArquivosDosLivros _consultas;
    private readonly IArmazenamentoArquivos _arquivos;
    private readonly TimeProvider _relogio;
    private readonly object _trava = new();
    private readonly Dictionary<string, (bool Existe, DateTimeOffset Em)> _cache = new(StringComparer.Ordinal);

    public VerificadorDePdfs(IConsultasDeArquivosDosLivros consultas, IArmazenamentoArquivos arquivos, TimeProvider? relogio = null)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _arquivos = arquivos ?? throw new ArgumentNullException(nameof(arquivos));
        _relogio = relogio ?? TimeProvider.System;
    }

    public async Task<IReadOnlySet<LivroId>> AusentesEntreAsync(IReadOnlyCollection<LivroId> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new HashSet<LivroId>();
        }

        try
        {
            var pedidos = ids.ToHashSet();
            var todos = await _consultas.ListarAsync(ct).ConfigureAwait(false);
            return await Task.Run(() => todos.Where(a => pedidos.Contains(a.Id) && !Existe(a.ArquivoRelativo)).Select(a => a.Id).ToHashSet(), ct)
                .ConfigureAwait(false);
        }
        catch (FalhaDePersistenciaException)
        {
            return new HashSet<LivroId>(); // a lista da Estante nao some por causa disto: sem informacao, sem legenda
        }
    }

    public async Task<Domain.Resultado<LivrosSemPdf>> ListarAusentesAsync(CancellationToken ct)
    {
        try
        {
            var todos = await _consultas.ListarAsync(ct).ConfigureAwait(false);
            var ausentes = await Task.Run(() => todos.Where(a => !Existe(a.ArquivoRelativo)).ToList(), ct).ConfigureAwait(false);
            return Domain.Resultado<LivrosSemPdf>.Ok(new LivrosSemPdf(
                ausentes.Count,
                ausentes.OrderBy(a => a.Titulo, StringComparer.CurrentCultureIgnoreCase).Take(LimiteDaLista).Select(a => new LivroSemPdf(a.Id, a.Titulo)).ToList()));
        }
        catch (FalhaDePersistenciaException)
        {
            return Domain.Resultado<LivrosSemPdf>.Falha(Erros.CodigosDeErro.ErroPadrao(Erros.CodigosDeErro.Persistencia.FalhaAoLer));
        }
    }

    private bool Existe(string relativo)
    {
        var agora = _relogio.GetUtcNow();
        lock (_trava)
        {
            if (_cache.TryGetValue(relativo, out var visto) && agora - visto.Em < ValidadeDoCache)
            {
                return visto.Existe;
            }
        }

        bool existe;
        try
        {
            existe = _arquivos.Existe(relativo);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            existe = true; // sem conseguir olhar, nao acusa ausencia (um falso "Sem o PDF" seria pior que nenhuma legenda)
        }

        lock (_trava)
        {
            _cache[relativo] = (existe, agora);
        }

        return existe;
    }
}
