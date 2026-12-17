using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Capas;

/// <summary><see cref="IObterCapaDoLivro"/> sobre a consulta de livros (leitura, conexao propria).</summary>
public sealed class ObterCapaDoLivro : IObterCapaDoLivro
{
    private readonly IConsultasDeLivros _consultas;
    private readonly ILogger<ObterCapaDoLivro> _log;

    public ObterCapaDoLivro(IConsultasDeLivros consultas, ILogger<ObterCapaDoLivro> log)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<CapaDoLivro>> ExecutarAsync(LivroId id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var livro = await _consultas.ObterAsync(id, ct).ConfigureAwait(false);
            return livro is null
                ? Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado)
                : Resultado<CapaDoLivro>.Ok(new CapaDoLivro(livro.Id, livro.Capa, livro.TotalPaginas));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Capa: o banco recusou a leitura da escolha do livro {LivroId}.", id);
            return Falha(CodigosDeErro.Persistencia.FalhaAoLer);
        }
    }

    private static Resultado<CapaDoLivro> Falha(CodigoErro codigo) => Resultado<CapaDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo));
}

/// <summary>
/// <see cref="IDefinirCapaDoLivro"/>: le o livro e grava na MESMA transacao (BEGIN IMMEDIATE), entao o total de paginas conferido e o que vale na gravacao.
/// O total vem de <c>book_file.page_count</c>, que e o do arquivo aceito pela biblioteca.
/// </summary>
public sealed class DefinirCapaDoLivro : IDefinirCapaDoLivro
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly ILogger<DefinirCapaDoLivro> _log;

    public DefinirCapaDoLivro(IFabricaDeUnidadeDeTrabalho fabrica, ILogger<DefinirCapaDoLivro> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<CapaDoLivro>> ExecutarAsync(LivroId id, EscolhaDaCapa escolha, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            var livro = await trabalho.Livros.ObterAsync(id, ct).ConfigureAwait(false);
            if (livro is null)
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            if (escolha.Modo == ModoDaCapa.Pagina && escolha.Pagina!.Value > livro.TotalPaginas)
            {
                return Falha(CodigosDeErro.Capa.PaginaForaDoLivro);
            }

            var guardada = Normalizar(escolha);
            if (!await trabalho.Livros.DefinirCapaAsync(id, guardada, ct).ConfigureAwait(false))
            {
                return Falha(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<CapaDoLivro>.Ok(new CapaDoLivro(id, guardada, livro.TotalPaginas));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Capa: o banco recusou a gravacao da escolha do livro {LivroId}.", id);
            return Falha(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    public Task<Resultado<CapaDoLivro>> EscolherPaginaAsync(LivroId id, int pagina, CancellationToken ct) =>
        pagina < 1
            ? Task.FromResult(Falha(CodigosDeErro.Capa.PaginaForaDoLivro))
            : ExecutarAsync(id, EscolhaDaCapa.DaPagina(pagina), ct);

    /// <summary>Pagina 1 e o mesmo que "primeira": um estado so no banco.</summary>
    private static EscolhaDaCapa Normalizar(EscolhaDaCapa escolha) =>
        escolha is { Modo: ModoDaCapa.Pagina, Pagina: 1 } ? EscolhaDaCapa.Primeira : escolha;

    private static Resultado<CapaDoLivro> Falha(CodigoErro codigo) => Resultado<CapaDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
