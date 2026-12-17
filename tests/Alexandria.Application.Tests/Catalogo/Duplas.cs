using System.Security.Cryptography;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Catalogo.Metadados;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Tests.Catalogo;

/// <summary>Passos do fluxo de importacao. Um teste injeta falha, defeito ou cancelamento "ao chegar" em cada um.</summary>
internal static class Passo
{
    public const string Validar = "validar";
    public const string Copiar = "copiar";
    public const string Duplicata = "duplicata";
    public const string ResolverStaging = "resolver-staging";
    public const string Inspecionar = "inspecionar";
    public const string ConfirmarArquivo = "confirmar-arquivo";
    public const string AbrirBanco = "abrir-banco";
    public const string Adicionar = "adicionar";
    public const string ConfirmarBanco = "confirmar-banco";
    public const string AtualizarMetadados = "atualizar-metadados";
    public const string Indexar = "indexar";

    public static readonly string[] Todos =
        [Validar, Copiar, Duplicata, ResolverStaging, Inspecionar, ConfirmarArquivo, AbrirBanco, Adicionar, ConfirmarBanco];
}

/// <summary>Ponto unico por onde os fakes passam: o teste decide o que acontece em cada passo.</summary>
internal sealed class Trilha
{
    public Action<string>? AoChegarEm { get; set; }

    public List<string> Passados { get; } = [];

    public void Passar(string passo)
    {
        Passados.Add(passo);
        AoChegarEm?.Invoke(passo);
    }
}

internal sealed class ArmazenamentoFalso : IArmazenamentoArquivos
{
    private readonly Trilha _trilha;

    public ArmazenamentoFalso(Trilha trilha) => _trilha = trilha;

    /// <summary>Sistema de arquivos de origem: caminho para bytes.</summary>
    public Dictionary<string, byte[]> Origens { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<Guid, byte[]> Staging { get; } = [];

    /// <summary>PDFs gerenciados: caminho relativo para bytes.</summary>
    public Dictionary<string, byte[]> Biblioteca { get; } = new(StringComparer.Ordinal);

    public CodigoErro? FalharAoDesfazer { get; set; }

    public int ChamadasDeApagar { get; private set; }

    public Task<Resultado> ValidarOrigemPdfAsync(string origem, CancellationToken ct)
    {
        _trilha.Passar(Passo.Validar);
        ct.ThrowIfCancellationRequested();
        if (!Origens.TryGetValue(origem, out var bytes))
        {
            return Task.FromResult(Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.OrigemInexistente)));
        }

        if (!origem.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Importacao.ExtensaoInvalida)));
        }

        return Task.FromResult(bytes.Length == 0
            ? Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Importacao.ArquivoVazio))
            : Resultado.Ok());
    }

    public Task<Resultado<ArquivoEmStaging>> CopiarParaStagingAsync(string origem, IProgress<long>? bytes, CancellationToken ct)
    {
        _trilha.Passar(Passo.Copiar);
        ct.ThrowIfCancellationRequested();
        var conteudo = Origens[origem];
        var id = Guid.NewGuid();
        Staging[id] = conteudo;
        bytes?.Report(conteudo.Length);
        var hash = new HashSha256(Convert.ToHexStringLower(SHA256.HashData(conteudo)));
        return Task.FromResult(Resultado<ArquivoEmStaging>.Ok(new ArquivoEmStaging(id, hash, conteudo.Length)));
    }

    public Resultado<string> ResolverCaminhoDoStaging(ArquivoEmStaging staging)
    {
        _trilha.Passar(Passo.ResolverStaging);
        return Staging.ContainsKey(staging.Identificador)
            ? Resultado<string>.Ok($@"C:\fake\staging\{staging.Identificador:N}.part")
            : Resultado<string>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.StagingInexistente));
    }

    public Task<Resultado<string>> ConfirmarAsync(ArquivoEmStaging staging, LivroId id, string nomeOriginal, CancellationToken ct)
    {
        _trilha.Passar(Passo.ConfirmarArquivo);
        ct.ThrowIfCancellationRequested();
        var relativo = $"livros/{id}/{nomeOriginal}";
        Biblioteca[relativo] = Staging[staging.Identificador];
        Staging.Remove(staging.Identificador);
        return Task.FromResult(Resultado<string>.Ok(relativo));
    }

    public Task DescartarStagingAsync(ArquivoEmStaging staging)
    {
        Staging.Remove(staging.Identificador);
        return Task.CompletedTask;
    }

    public Task<Resultado> ApagarDefinitivamenteAsync(string caminhoRelativo, CancellationToken ct)
    {
        ChamadasDeApagar++;
        if (FalharAoDesfazer is { } codigo)
        {
            return Task.FromResult(Resultado.Falha(CodigosDeErro.ErroPadrao(codigo)));
        }

        Biblioteca.Remove(caminhoRelativo);
        return Task.FromResult(Resultado.Ok());
    }

    public Task<int> LimparStagingOrfaoAsync(CancellationToken ct) => throw new NotSupportedException();

    public Resultado<string> ResolverCaminho(string caminhoRelativo) => Resultado<string>.Ok($@"C:\fake\dados\{caminhoRelativo.Replace('/', '\\')}");

    public bool Existe(string caminhoRelativo) => Biblioteca.ContainsKey(caminhoRelativo);

    public Task<Resultado> EnviarParaLixeiraAsync(string caminhoRelativo, CancellationToken ct) => throw new NotSupportedException();

    public long EspacoLivreBytes() => long.MaxValue;
}

internal sealed class ExtratorDeMentira : IExtratorTexto
{
    private readonly Trilha _trilha;

    public ExtratorDeMentira(Trilha trilha) => _trilha = trilha;

    public Resultado<InspecaoPdf> Resposta { get; set; } =
        Resultado<InspecaoPdf>.Ok(new InspecaoPdf(ClasseDoPdf.Ok, 12, null, true, null));

    public int Chamadas { get; private set; }

    public Task<Resultado<InspecaoPdf>> InspecionarAsync(string caminhoPdf, CancellationToken ct)
    {
        Chamadas++;
        _trilha.Passar(Passo.Inspecionar);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Resposta);
    }
}

/// <summary>Banco em memoria com transacao de verdade: o que nao foi confirmado some no descarte.</summary>
internal sealed class BancoFalso : IConsultasDeLivros, IFabricaDeUnidadeDeTrabalho
{
    private readonly Trilha _trilha;
    private readonly SemaphoreSlim _escritaUnica = new(1, 1);

    public BancoFalso(Trilha trilha) => _trilha = trilha;

    public List<Livro> Livros { get; } = [];

    /// <summary>O indice CONFIRMADO de cada livro (E5-2): paginas e resumo gravados por <c>SubstituirLivroAsync</c> numa unidade que foi confirmada.</summary>
    public Dictionary<LivroId, (IReadOnlyList<PaginaIndexada> Paginas, ResumoDoIndice Resumo)> Indices { get; } = [];

    public Task<Livro?> ObterAsync(LivroId id, CancellationToken ct) => Task.FromResult(Livros.FirstOrDefault(l => l.Id == id));

    public Task<Livro?> ObterPorHashAsync(HashSha256 hash, CancellationToken ct)
    {
        _trilha.Passar(Passo.Duplicata);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Livros.FirstOrDefault(l => l.Hash == hash));
    }

    public Task<IReadOnlyList<Livro>> ListarAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<Livro>>(Livros.ToList());

    public Task<int> ContarAsync(CancellationToken ct) => Task.FromResult(Livros.Count);

    public Task<IReadOnlyList<LivroResumo>> ListarResumosAsync(ConsultaLivros consulta, CancellationToken ct) => throw new NotSupportedException();

    public Task<int> ContarCorrespondentesAsync(string? texto, CancellationToken ct) => throw new NotSupportedException();

    public Task<LivroResumo?> ObterUltimoLidoAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<ContagemRemocao> ContarDependentesAsync(LivroId id, CancellationToken ct) => throw new NotSupportedException();

    public async Task<IUnidadeDeTrabalho> CriarAsync(CancellationToken ct)
    {
        await _escritaUnica.WaitAsync(ct);
        try
        {
            _trilha.Passar(Passo.AbrirBanco);
            ct.ThrowIfCancellationRequested();
            return new Unidade(this);
        }
        catch
        {
            _escritaUnica.Release();
            throw;
        }
    }

    private sealed class Unidade : IUnidadeDeTrabalho, IRepositorioLivros, IIndiceTexto
    {
        private readonly BancoFalso _banco;
        private readonly List<Livro> _pendentes = [];
        private readonly List<Action> _alteracoes = [];

        public Unidade(BancoFalso banco) => _banco = banco;

        public IRepositorioLivros Livros => this;

        public IIndiceTexto Indice => this;

        public Task<bool> SubstituirLivroAsync(LivroId id, IReadOnlyList<PaginaIndexada> paginas, ResumoDoIndice resumo, CancellationToken ct)
        {
            _banco._trilha.Passar(Passo.Indexar);
            ct.ThrowIfCancellationRequested();
            var existe = _banco.Livros.Concat(_pendentes).Any(l => l.Id == id);
            if (existe)
            {
                _alteracoes.Add(() => _banco.Indices[id] = (paginas.ToList(), resumo));
            }

            return Task.FromResult(existe);
        }

        public Task<int> RemoverLivroAsync(LivroId id, CancellationToken ct) => throw new NotSupportedException();

        public IRepositorioPosicoes Posicoes => throw new NotSupportedException();

        public IRepositorioMarcadores Marcadores => throw new NotSupportedException();

        public IRepositorioDestaques Destaques => throw new NotSupportedException();

        public IRepositorioNotas Notas => throw new NotSupportedException();

        public Task AdicionarAsync(Livro livro, CancellationToken ct)
        {
            _banco._trilha.Passar(Passo.Adicionar);
            ct.ThrowIfCancellationRequested();
            _pendentes.Add(livro);
            return Task.CompletedTask;
        }

        public Task<bool> AtualizarMetadadosManuaisAsync(LivroId id, string titulo, string? autor, CancellationToken ct) =>
            Atualizar(id, titulo, autor, FonteDosMetadados.Manual, apenasSeNaoManual: false);

        public Task<bool> AplicarMetadadosAutomaticosAsync(LivroId id, MetadadosResolvidos metadados, CancellationToken ct) =>
            Atualizar(id, metadados.Titulo, metadados.Autor, metadados.Fonte, apenasSeNaoManual: true);

        private Task<bool> Atualizar(LivroId id, string titulo, string? autor, FonteDosMetadados fonte, bool apenasSeNaoManual)
        {
            _banco._trilha.Passar(Passo.AtualizarMetadados);
            var atual = _banco.Livros.Concat(_pendentes).FirstOrDefault(l => l.Id == id);
            if (atual is null || (apenasSeNaoManual && atual.Fonte == FonteDosMetadados.Manual))
            {
                return Task.FromResult(false);
            }

            var novo = new Livro(
                atual.Id, titulo, autor, atual.Editora, atual.Ano, atual.Descricao, fonte, atual.ArquivoRelativo, atual.NomeOriginal,
                atual.TamanhoBytes, atual.Hash, atual.TotalPaginas, atual.SituacaoTexto, atual.VersaoIndice, atual.ImportadoEm, atual.UltimaLeituraEm, atual.Capa);
            _alteracoes.Add(() =>
            {
                var i = _banco.Livros.FindIndex(l => l.Id == id);
                _banco.Livros[i] = novo;
            });
            _visaoPendente[id] = novo;
            return Task.FromResult(true);
        }

        public Task<bool> DefinirCapaAsync(LivroId id, EscolhaDaCapa capa, CancellationToken ct)
        {
            _banco._trilha.Passar(Passo.AtualizarMetadados);
            var atual = _banco.Livros.Concat(_pendentes).FirstOrDefault(l => l.Id == id);
            if (atual is null)
            {
                return Task.FromResult(false);
            }

            var novo = new Livro(
                atual.Id, atual.Titulo, atual.Autor, atual.Editora, atual.Ano, atual.Descricao, atual.Fonte, atual.ArquivoRelativo, atual.NomeOriginal,
                atual.TamanhoBytes, atual.Hash, atual.TotalPaginas, atual.SituacaoTexto, atual.VersaoIndice, atual.ImportadoEm, atual.UltimaLeituraEm, capa);
            _alteracoes.Add(() =>
            {
                var i = _banco.Livros.FindIndex(l => l.Id == id);
                _banco.Livros[i] = novo;
            });
            _visaoPendente[id] = novo;
            return Task.FromResult(true);
        }

        private readonly Dictionary<LivroId, Livro> _visaoPendente = [];

        public Task ConfirmarAsync(CancellationToken ct)
        {
            _banco._trilha.Passar(Passo.ConfirmarBanco);
            ct.ThrowIfCancellationRequested();
            _banco.Livros.AddRange(_pendentes);
            _pendentes.Clear();
            foreach (var alteracao in _alteracoes)
            {
                alteracao();
            }

            _alteracoes.Clear();
            _visaoPendente.Clear();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            _banco._escritaUnica.Release();
            return ValueTask.CompletedTask;
        }

        public Task<Livro?> ObterAsync(LivroId id, CancellationToken ct) =>
            _visaoPendente.TryGetValue(id, out var pendente) ? Task.FromResult<Livro?>(pendente) : _banco.ObterAsync(id, ct);

        public Task<Livro?> ObterPorHashAsync(HashSha256 hash, CancellationToken ct) => _banco.ObterPorHashAsync(hash, ct);

        public Task<IReadOnlyList<Livro>> ListarAsync(CancellationToken ct) => _banco.ListarAsync(ct);

        public Task<int> ContarAsync(CancellationToken ct) => _banco.ContarAsync(ct);

        public Task<IReadOnlyList<LivroResumo>> ListarResumosAsync(ConsultaLivros consulta, CancellationToken ct) => _banco.ListarResumosAsync(consulta, ct);

        public Task<int> ContarCorrespondentesAsync(string? texto, CancellationToken ct) => _banco.ContarCorrespondentesAsync(texto, ct);

        public Task<LivroResumo?> ObterUltimoLidoAsync(CancellationToken ct) => _banco.ObterUltimoLidoAsync(ct);

        public Task<ContagemRemocao> ContarDependentesAsync(LivroId id, CancellationToken ct) => _banco.ContarDependentesAsync(id, ct);

        public Task<bool> RemoverAsync(LivroId id, CancellationToken ct) => throw new NotSupportedException();
    }
}

internal sealed class LogEmLista<T> : ILogger<T>
{
    public List<(LogLevel Nivel, string Mensagem)> Registros { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Registros.Add((logLevel, formatter(state, exception)));
}
