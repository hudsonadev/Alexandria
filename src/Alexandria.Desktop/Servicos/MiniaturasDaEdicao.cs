using System.Windows.Media;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Capas;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Servicos;

/// <summary>Miniatura de uma pagina para Editar informacoes: a imagem (congelada) e as medidas do JPEG, para a largura da caixa.</summary>
public sealed record MiniaturaDaCapa(ImageSource Imagem, int Largura, int Altura);

/// <summary>
/// A miniatura de uma pagina QUALQUER do livro (Editar informacoes mostra "Pagina 1", "Pagina N" e a escolha atual lado a lado; o <c>IServicoDeCapas</c> so conhece a pagina
/// escolhida). Cache primeiro; sem cache, renderiza sob demanda. Nunca lanca: nulo = mostrar a capa desenhada.
/// </summary>
public interface IMiniaturasDaEdicao
{
    Task<MiniaturaDaCapa?> ObterAsync(LivroId id, int pagina, CancellationToken ct);
}

/// <summary>
/// <see cref="IMiniaturasDaEdicao"/> com o mesmo cache do servico de capas (mesma chave: hash do PDF, pagina e altura; gravacao atomica). Se a pessoa salvar essa pagina como capa,
/// a Estante a encontra pronta. Como no servico, nao gera de PDF que falta ou que nao e o importado (tamanho diferente).
/// </summary>
internal sealed class MiniaturasDaEdicao : IMiniaturasDaEdicao
{
    private readonly IConsultasDeLivros _livros;
    private readonly IInspetorDeArquivoDoLivro _arquivos;
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly ICacheDeCapas _cache;
    private readonly IRenderizadorDePagina _renderizador;
    private readonly IConversorDeCapa _conversor;
    private readonly ILogger<MiniaturasDaEdicao> _log;
    private readonly Func<double> _escala;

    public MiniaturasDaEdicao(
        IConsultasDeLivros livros,
        IInspetorDeArquivoDoLivro arquivos,
        IArmazenamentoArquivos armazenamento,
        ICacheDeCapas cache,
        IRenderizadorDePagina renderizador,
        IConversorDeCapa conversor,
        ILogger<MiniaturasDaEdicao> log,
        Func<double>? escala = null)
    {
        _livros = livros ?? throw new ArgumentNullException(nameof(livros));
        _arquivos = arquivos ?? throw new ArgumentNullException(nameof(arquivos));
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _renderizador = renderizador ?? throw new ArgumentNullException(nameof(renderizador));
        _conversor = conversor ?? throw new ArgumentNullException(nameof(conversor));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _escala = escala ?? (() => 1.0);
    }

    public async Task<MiniaturaDaCapa?> ObterAsync(LivroId id, int pagina, CancellationToken ct)
    {
        if (pagina < 1)
        {
            return null;
        }

        var escala = _escala(); // lida aqui, na thread de quem chamou (a interface): depois da primeira espera o codigo corre em outra thread
        try
        {
            var livro = await _livros.ObterAsync(id, ct).ConfigureAwait(false);
            if (livro is null || pagina > livro.TotalPaginas)
            {
                return null;
            }

            var chave = new ChaveDaCapa(livro.Hash, pagina);
            var emCache = _cache.Ler(chave) ?? await GerarAsync(livro, chave, ct).ConfigureAwait(false);
            return emCache is null ? null : Carregar(emCache, escala);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogWarning(e, "Capa: a miniatura da pagina {Pagina} do livro {LivroId} falhou; a edicao mostra a capa desenhada.", pagina, id);
            return null;
        }
    }

    private async Task<CapaEmCache?> GerarAsync(Livro livro, ChaveDaCapa chave, CancellationToken ct)
    {
        if (_arquivos.Observar(livro.ArquivoRelativo) is not { } observado || observado.TamanhoBytes != livro.TamanhoBytes
            || _armazenamento.ResolverCaminho(livro.ArquivoRelativo) is not { Sucesso: true } resolvido)
        {
            return null;
        }

        var renderizada = await _renderizador.RenderizarAsync(resolvido.Valor, chave.Pagina, chave.Altura, ct).ConfigureAwait(false);
        if (renderizada.Falhou)
        {
            return null;
        }

        var jpeg = _conversor.ParaJpeg(renderizada.Valor);
        return _cache.Gravar(chave, jpeg) ? _cache.Ler(chave) : null;
    }

    private static MiniaturaDaCapa? Carregar(CapaEmCache emCache, double escala)
    {
        var capa = new CapaDoCache(EstadoDaCapa.Pronta, emCache.Caminho, emCache.Largura, emCache.Altura);
        return ImagensDeCapa.Carregar(capa, MedidasDaCapa.Do(LugarDaCapa.Edicao).Altura, escala) is { } imagem
            ? new MiniaturaDaCapa(imagem, emCache.Largura, emCache.Altura)
            : null;
    }
}
