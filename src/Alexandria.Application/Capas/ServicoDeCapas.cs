using System.Threading.Channels;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Capas;

/// <summary>Ajustes do <see cref="ServicoDeCapas"/>.</summary>
public sealed record OpcoesDoServicoDeCapas
{
    /// <summary>Pedidos de geracao esperando a vez. Cheia, a capa nova fica desenhada e e pedida de novo na proxima consulta (a Estante mostra ~30 livros por vez).</summary>
    public int CapacidadeDaFila { get; init; } = 64;

    /// <summary>Por quanto tempo uma falha ao gerar e lembrada (nao se tenta de novo a cada rolagem da Estante). Passado o prazo, a proxima consulta tenta.</summary>
    public TimeSpan MemoriaDeFalha { get; init; } = TimeSpan.FromMinutes(5);
}

/// <summary>
/// <see cref="IServicoDeCapas"/>: cache primeiro; sem cache, uma fila limitada com UM trabalhador (um extrator por vez, sem competir com a leitura nem com a indexacao) que renderiza
/// no extrator, converte em JPEG, grava no cache de forma atomica e avisa. Geracao unica por chave: dois livros com o mesmo PDF pedem uma vez so e os dois sao avisados.
/// </summary>
public sealed class ServicoDeCapas : IServicoDeCapas, IDisposable
{
    private readonly IConsultasDeLivros _livros;
    private readonly IConsultasDeReferenciaDosArquivos _referencias;
    private readonly IInspetorDeArquivoDoLivro _arquivos;
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly ICacheDeCapas _cache;
    private readonly IRenderizadorDePagina _renderizador;
    private readonly IConversorDeCapa _conversor;
    private readonly TimeProvider _relogio;
    private readonly ILogger<ServicoDeCapas> _log;
    private readonly OpcoesDoServicoDeCapas _opcoes;

    private readonly Channel<PedidoDeCapa> _fila;
    private readonly CancellationTokenSource _encerramento = new();
    private readonly object _trava = new();
    private readonly Dictionary<ChaveDaCapa, List<LivroId>> _pedidos = [];
    private readonly Dictionary<ChaveDaCapa, DateTimeOffset> _falhas = [];
    private Task? _trabalhador;

    public ServicoDeCapas(
        IConsultasDeLivros livros,
        IConsultasDeReferenciaDosArquivos referencias,
        IInspetorDeArquivoDoLivro arquivos,
        IArmazenamentoArquivos armazenamento,
        ICacheDeCapas cache,
        IRenderizadorDePagina renderizador,
        IConversorDeCapa conversor,
        TimeProvider relogio,
        ILogger<ServicoDeCapas> log,
        OpcoesDoServicoDeCapas? opcoes = null)
    {
        _livros = livros ?? throw new ArgumentNullException(nameof(livros));
        _referencias = referencias ?? throw new ArgumentNullException(nameof(referencias));
        _arquivos = arquivos ?? throw new ArgumentNullException(nameof(arquivos));
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _renderizador = renderizador ?? throw new ArgumentNullException(nameof(renderizador));
        _conversor = conversor ?? throw new ArgumentNullException(nameof(conversor));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _opcoes = opcoes ?? new OpcoesDoServicoDeCapas();
        ArgumentOutOfRangeException.ThrowIfLessThan(_opcoes.CapacidadeDaFila, 1);
        _fila = Channel.CreateBounded<PedidoDeCapa>(new BoundedChannelOptions(_opcoes.CapacidadeDaFila)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait, // so se usa TryWrite: cheia = recusa, nunca bloqueia nem descarta pedido antigo
        });
    }

    public event EventHandler<CapaProntaEventArgs>? CapaPronta;

    public async Task<CapaDoCache> ObterAsync(LivroId id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var livro = await _livros.ObterAsync(id, ct).ConfigureAwait(false);
            if (livro is null || livro.Capa.PaginaDaCapa(livro.TotalPaginas) is not { } pagina)
            {
                return CapaDoCache.Desenhada;
            }

            var chave = new ChaveDaCapa(livro.Hash, pagina);
            if (_cache.Ler(chave) is { } existente)
            {
                return Pronta(existente);
            }

            return Pedir(id, livro, chave);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Capa: o banco recusou a leitura do livro {LivroId}; fica a capa desenhada.", id);
            return CapaDoCache.Desenhada;
        }
    }

    public async Task<int> VarrerOrfaosAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        IReadOnlyList<ReferenciaDoArquivo> referencias;
        try
        {
            referencias = await _referencias.ListarAsync(ct).ConfigureAwait(false);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Capa: sem a lista de livros, a varredura de orfaos do cache nao rodou.");
            return 0;
        }

        var vivos = referencias.Select(r => r.Hash).ToHashSet();
        return await Task.Run(() => _cache.RemoverOrfaos(vivos), ct).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _encerramento.Cancel();
        _fila.Writer.TryComplete();
        _encerramento.Dispose();
    }

    private CapaDoCache Pedir(LivroId id, Livro livro, ChaveDaCapa chave)
    {
        // Sem PDF (restaurado em outro PC) ou com PDF que nao e o importado (tamanho diferente): nao ha de onde gerar uma capa que valha para esta chave.
        if (_arquivos.Observar(livro.ArquivoRelativo) is not { } observado || observado.TamanhoBytes != livro.TamanhoBytes)
        {
            return CapaDoCache.Desenhada;
        }

        if (_armazenamento.ResolverCaminho(livro.ArquivoRelativo) is not { Sucesso: true } resolvido)
        {
            return CapaDoCache.Desenhada;
        }

        lock (_trava)
        {
            if (_falhas.TryGetValue(chave, out var quando))
            {
                if (_relogio.GetUtcNow() - quando < _opcoes.MemoriaDeFalha)
                {
                    return CapaDoCache.Desenhada;
                }

                _falhas.Remove(chave);
            }

            if (_pedidos.TryGetValue(chave, out var esperando))
            {
                if (!esperando.Contains(id))
                {
                    esperando.Add(id);
                }

                return CapaDoCache.Gerando;
            }

            if (!_fila.Writer.TryWrite(new PedidoDeCapa(chave, resolvido.Valor)))
            {
                _log.LogDebug("Capa: a fila de geracao esta cheia; o livro {LivroId} segue com a capa desenhada ate a proxima consulta.", id);
                return CapaDoCache.Desenhada;
            }

            _pedidos[chave] = [id];
            _trabalhador ??= Task.Run(() => TrabalharAsync(_encerramento.Token));
        }

        return CapaDoCache.Gerando;
    }

    private async Task TrabalharAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var pedido in _fila.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                var capa = await GerarAsync(pedido, ct).ConfigureAwait(false);
                List<LivroId> avisar;
                lock (_trava)
                {
                    avisar = _pedidos.Remove(pedido.Chave, out var esperando) ? esperando : [];
                    if (capa.Estado == EstadoDaCapa.Desenhada)
                    {
                        _falhas[pedido.Chave] = _relogio.GetUtcNow();
                    }
                }

                foreach (var livro in avisar)
                {
                    Avisar(livro, capa);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Encerrando o aplicativo: o que estava na fila e regenerado na proxima partida.
        }
    }

    private async Task<CapaDoCache> GerarAsync(PedidoDeCapa pedido, CancellationToken ct)
    {
        try
        {
            // Outro livro com o mesmo PDF (ou uma geracao anterior) pode ter gravado enquanto este pedido esperava na fila.
            if (_cache.Ler(pedido.Chave) is { } pronta)
            {
                return Pronta(pronta);
            }

            var renderizada = await _renderizador.RenderizarAsync(pedido.CaminhoDoPdf, pedido.Chave.Pagina, pedido.Chave.Altura, ct).ConfigureAwait(false);
            if (renderizada.Falhou)
            {
                _log.LogInformation("Capa: o extrator nao gerou a pagina {Pagina} ({Codigo}); fica a capa desenhada.", pedido.Chave.Pagina, renderizada.Erro.Codigo);
                return CapaDoCache.Desenhada;
            }

            var jpeg = _conversor.ParaJpeg(renderizada.Valor);
            if (!_cache.Gravar(pedido.Chave, jpeg))
            {
                return CapaDoCache.Desenhada;
            }

            return _cache.Ler(pedido.Chave) is { } gravada ? Pronta(gravada) : CapaDoCache.Desenhada;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            // Qualquer defeito da conversao ou do disco: a Estante nao pode cair por causa de uma miniatura.
            _log.LogWarning(e, "Capa: falha inesperada ao gerar a pagina {Pagina}; fica a capa desenhada.", pedido.Chave.Pagina);
            return CapaDoCache.Desenhada;
        }
    }

    private void Avisar(LivroId livro, CapaDoCache capa)
    {
        try
        {
            CapaPronta?.Invoke(this, new CapaProntaEventArgs(livro, capa));
        }
        catch (Exception e)
        {
            _log.LogWarning(e, "Capa: um ouvinte de CapaPronta falhou.");
        }
    }

    private static CapaDoCache Pronta(CapaEmCache c) => new(EstadoDaCapa.Pronta, c.Caminho, c.Largura, c.Altura);

    private sealed record PedidoDeCapa(ChaveDaCapa Chave, string CaminhoDoPdf);
}
