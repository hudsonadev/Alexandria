using Alexandria.Application.Armazenamento;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Catalogo.Metadados;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>Passos do fluxo onde um teste injeta falha, cancelamento ou "queda" usando a infraestrutura real por baixo.</summary>
internal static class Passo
{
    public const string Validar = "validar";
    public const string Copiar = "copiar";
    public const string Duplicata = "duplicata";
    public const string Inspecionar = "inspecionar";
    public const string ConfirmarArquivo = "confirmar-arquivo";
    public const string AbrirBanco = "abrir-banco";
    public const string AntesDeAdicionar = "antes-de-adicionar";
    public const string DepoisDeAdicionar = "depois-de-adicionar";
    public const string AntesDoCommit = "antes-do-commit";

    public const string ContarDependentes = "contar-dependentes";
    public const string AntesDeRemover = "antes-de-remover";
    public const string DepoisDeRemover = "depois-de-remover";
    public const string Lixeira = "lixeira";

    /// <summary>Os passos da remocao, na ordem em que acontecem (abrir-banco e antes-do-commit sao os mesmos da importacao).</summary>
    public static readonly string[] DaRemocao = [AbrirBanco, ContarDependentes, AntesDeRemover, DepoisDeRemover, AntesDoCommit, Lixeira];

    public static readonly string[] Todos =
        [Validar, Copiar, Duplicata, Inspecionar, ConfirmarArquivo, AbrirBanco, AntesDeAdicionar, DepoisDeAdicionar, AntesDoCommit];
}

/// <summary>Um ponto de gancho compartilhado pelos decoradores. O gancho roda ANTES de a operacao real (salvo "depois-de-adicionar").</summary>
internal sealed class Ganchos
{
    public Func<string, Task>? AoChegarEm { get; set; }

    public List<string> Passados { get; } = [];

    public Task Passar(string passo)
    {
        Passados.Add(passo);
        return AoChegarEm?.Invoke(passo) ?? Task.CompletedTask;
    }

    public static Func<string, Task> Em(string passo, Func<Task> acao) => chegou => chegou == passo ? acao() : Task.CompletedTask;

    public static Func<string, Task> Lancar(string passo, Exception excecao) => Em(passo, () => throw excecao);
}

internal sealed class ArmazenamentoComGancho : IArmazenamentoArquivos
{
    private readonly IArmazenamentoArquivos _interno;
    private readonly Ganchos _ganchos;

    public ArmazenamentoComGancho(IArmazenamentoArquivos interno, Ganchos ganchos)
    {
        _interno = interno;
        _ganchos = ganchos;
    }

    public async Task<Resultado> ValidarOrigemPdfAsync(string origem, CancellationToken ct)
    {
        await _ganchos.Passar(Passo.Validar);
        return await _interno.ValidarOrigemPdfAsync(origem, ct);
    }

    public async Task<Resultado<ArquivoEmStaging>> CopiarParaStagingAsync(string origem, IProgress<long>? bytes, CancellationToken ct)
    {
        await _ganchos.Passar(Passo.Copiar);
        return await _interno.CopiarParaStagingAsync(origem, bytes, ct);
    }

    public async Task<Resultado<string>> ConfirmarAsync(ArquivoEmStaging staging, LivroId id, string nomeOriginal, CancellationToken ct)
    {
        await _ganchos.Passar(Passo.ConfirmarArquivo);
        return await _interno.ConfirmarAsync(staging, id, nomeOriginal, ct);
    }

    public Resultado<string> ResolverCaminhoDoStaging(ArquivoEmStaging staging) => _interno.ResolverCaminhoDoStaging(staging);

    public Task DescartarStagingAsync(ArquivoEmStaging staging) => _interno.DescartarStagingAsync(staging);

    public Task<int> LimparStagingOrfaoAsync(CancellationToken ct) => _interno.LimparStagingOrfaoAsync(ct);

    public Resultado<string> ResolverCaminho(string caminhoRelativo) => _interno.ResolverCaminho(caminhoRelativo);

    public bool Existe(string caminhoRelativo) => _interno.Existe(caminhoRelativo);

    public async Task<Resultado> EnviarParaLixeiraAsync(string caminhoRelativo, CancellationToken ct)
    {
        await _ganchos.Passar(Passo.Lixeira);
        return await _interno.EnviarParaLixeiraAsync(caminhoRelativo, ct);
    }

    public Task<Resultado> ApagarDefinitivamenteAsync(string caminhoRelativo, CancellationToken ct) => _interno.ApagarDefinitivamenteAsync(caminhoRelativo, ct);

    public long EspacoLivreBytes() => _interno.EspacoLivreBytes();
}

internal sealed class ExtratorComGancho : IExtratorTexto
{
    private readonly IExtratorTexto _interno;
    private readonly Ganchos _ganchos;

    public ExtratorComGancho(IExtratorTexto interno, Ganchos ganchos)
    {
        _interno = interno;
        _ganchos = ganchos;
    }

    public async Task<Resultado<InspecaoPdf>> InspecionarAsync(string caminhoPdf, CancellationToken ct)
    {
        await _ganchos.Passar(Passo.Inspecionar);
        return await _interno.InspecionarAsync(caminhoPdf, ct);
    }
}

internal sealed class ConsultasComGancho : IConsultasDeLivros
{
    private readonly IConsultasDeLivros _interno;
    private readonly Ganchos _ganchos;

    public ConsultasComGancho(IConsultasDeLivros interno, Ganchos ganchos)
    {
        _interno = interno;
        _ganchos = ganchos;
    }

    public Task<Livro?> ObterAsync(LivroId id, CancellationToken ct) => _interno.ObterAsync(id, ct);

    public async Task<Livro?> ObterPorHashAsync(HashSha256 hash, CancellationToken ct)
    {
        await _ganchos.Passar(Passo.Duplicata);
        return await _interno.ObterPorHashAsync(hash, ct);
    }

    public Task<IReadOnlyList<Livro>> ListarAsync(CancellationToken ct) => _interno.ListarAsync(ct);

    public Task<int> ContarAsync(CancellationToken ct) => _interno.ContarAsync(ct);

    public Task<IReadOnlyList<LivroResumo>> ListarResumosAsync(ConsultaLivros consulta, CancellationToken ct) => _interno.ListarResumosAsync(consulta, ct);

    public Task<int> ContarCorrespondentesAsync(string? texto, CancellationToken ct) => _interno.ContarCorrespondentesAsync(texto, ct);

    public Task<LivroResumo?> ObterUltimoLidoAsync(CancellationToken ct) => _interno.ObterUltimoLidoAsync(ct);

    public Task<ContagemRemocao> ContarDependentesAsync(LivroId id, CancellationToken ct) => _interno.ContarDependentesAsync(id, ct);
}

internal sealed class FabricaComGancho : IFabricaDeUnidadeDeTrabalho
{
    private readonly IFabricaDeUnidadeDeTrabalho _interna;
    private readonly Ganchos _ganchos;

    public FabricaComGancho(IFabricaDeUnidadeDeTrabalho interna, Ganchos ganchos)
    {
        _interna = interna;
        _ganchos = ganchos;
    }

    public async Task<IUnidadeDeTrabalho> CriarAsync(CancellationToken ct)
    {
        await _ganchos.Passar(Passo.AbrirBanco);
        return new Unidade(await _interna.CriarAsync(ct), _ganchos);
    }

    private sealed class Unidade : IUnidadeDeTrabalho, IRepositorioLivros
    {
        private readonly IUnidadeDeTrabalho _interna;
        private readonly Ganchos _ganchos;

        public Unidade(IUnidadeDeTrabalho interna, Ganchos ganchos)
        {
            _interna = interna;
            _ganchos = ganchos;
        }

        public IRepositorioLivros Livros => this;

        public IRepositorioPosicoes Posicoes => _interna.Posicoes;

        public IRepositorioMarcadores Marcadores => _interna.Marcadores;

        public IRepositorioDestaques Destaques => _interna.Destaques;

        public IRepositorioNotas Notas => _interna.Notas;

        public IIndiceTexto Indice => _interna.Indice;

        public async Task AdicionarAsync(Livro livro, CancellationToken ct)
        {
            await _ganchos.Passar(Passo.AntesDeAdicionar);
            await _interna.Livros.AdicionarAsync(livro, ct);
            await _ganchos.Passar(Passo.DepoisDeAdicionar); // as duas linhas ja estao na transacao aberta
        }

        public Task<bool> AtualizarMetadadosManuaisAsync(LivroId id, string titulo, string? autor, CancellationToken ct) =>
            _interna.Livros.AtualizarMetadadosManuaisAsync(id, titulo, autor, ct);

        public Task<bool> AplicarMetadadosAutomaticosAsync(LivroId id, MetadadosResolvidos metadados, CancellationToken ct) =>
            _interna.Livros.AplicarMetadadosAutomaticosAsync(id, metadados, ct);

        public Task<bool> DefinirCapaAsync(LivroId id, EscolhaDaCapa capa, CancellationToken ct) => _interna.Livros.DefinirCapaAsync(id, capa, ct);

        public async Task ConfirmarAsync(CancellationToken ct)
        {
            await _ganchos.Passar(Passo.AntesDoCommit);
            await _interna.ConfirmarAsync(ct);
        }

        public ValueTask DisposeAsync() => _interna.DisposeAsync();

        public Task<Livro?> ObterAsync(LivroId id, CancellationToken ct) => _interna.Livros.ObterAsync(id, ct);

        public Task<Livro?> ObterPorHashAsync(HashSha256 hash, CancellationToken ct) => _interna.Livros.ObterPorHashAsync(hash, ct);

        public Task<IReadOnlyList<Livro>> ListarAsync(CancellationToken ct) => _interna.Livros.ListarAsync(ct);

        public Task<int> ContarAsync(CancellationToken ct) => _interna.Livros.ContarAsync(ct);

        public Task<IReadOnlyList<LivroResumo>> ListarResumosAsync(ConsultaLivros consulta, CancellationToken ct) =>
            _interna.Livros.ListarResumosAsync(consulta, ct);

        public Task<int> ContarCorrespondentesAsync(string? texto, CancellationToken ct) => _interna.Livros.ContarCorrespondentesAsync(texto, ct);

        public Task<LivroResumo?> ObterUltimoLidoAsync(CancellationToken ct) => _interna.Livros.ObterUltimoLidoAsync(ct);

        public async Task<ContagemRemocao> ContarDependentesAsync(LivroId id, CancellationToken ct)
        {
            await _ganchos.Passar(Passo.ContarDependentes);
            return await _interna.Livros.ContarDependentesAsync(id, ct);
        }

        public async Task<bool> RemoverAsync(LivroId id, CancellationToken ct)
        {
            await _ganchos.Passar(Passo.AntesDeRemover);
            var removido = await _interna.Livros.RemoverAsync(id, ct);
            await _ganchos.Passar(Passo.DepoisDeRemover); // a cascata ja esta na transacao aberta
            return removido;
        }
    }
}
