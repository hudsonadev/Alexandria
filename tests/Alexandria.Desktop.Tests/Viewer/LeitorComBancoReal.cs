using System.Globalization;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Tests.Leitor;
using Alexandria.Desktop.Viewer;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>A janela de teste: devolve o controlador REAL do ambiente (o WebView2 de verdade) como o viewer do Leitor.</summary>
internal sealed class JanelaDoAmbiente(ControladorDoViewer controlador) : IJanelaDoLeitor
{
    public Task<Resultado<IViewerDoLeitor>> ObterViewerAsync(CancellationToken ct) => Task.FromResult(Resultado<IViewerDoLeitor>.Ok(controlador));
}

/// <summary>Abre o livro semeado (o teste decide o caminho relativo, que o armazenamento falso do ambiente resolve para a COPIA temporaria).</summary>
internal sealed class AbrirLivrosSemeados : IAbrirLivroParaLeitura
{
    private readonly Dictionary<LivroId, Livro> _livros = [];

    public void Semear(Livro livro) => _livros[livro.Id] = livro;

    public Task<Resultado<SessaoDeLeitura>> ExecutarAsync(LivroId id, CancellationToken ct) =>
        Task.FromResult(_livros.TryGetValue(id, out var livro)
            ? Resultado<SessaoDeLeitura>.Ok(new SessaoDeLeitura(livro, null, MarcasDoLivro.Vazias))
            : Resultado<SessaoDeLeitura>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Catalogo.LivroNaoEncontrado)));
}

/// <summary>
/// O LeitorViewModel REAL ligado ao viewer REAL (WebView2/PDF.js do ambiente) e a um SQLite REAL numa pasta temporaria (nada em
/// %LocalAppData%): o que Ctrl+H, Ctrl+J e a barra gravam vai para o banco de verdade, e o teste conta as linhas. Os livros sao COPIAS
/// (o ambiente copia a amostra; livros/ nunca e a origem).
/// </summary>
internal sealed class LeitorComBancoReal : IAsyncDisposable
{
    private readonly AmbienteDoViewer _amb;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "alexandria-tests", "selecao-longa-" + Guid.NewGuid().ToString("N"));
    private readonly FabricaDeConexaoSqlite _fabrica;
    private readonly AbrirLivrosSemeados _abrir = new();
    private readonly Dictionary<string, Livro> _porCaminho = new(StringComparer.Ordinal);
    private int _sequencia;

    public LeitorComBancoReal(AmbienteDoViewer amb)
    {
        _amb = amb;
        Directory.CreateDirectory(_pasta);
        _fabrica = new FabricaDeConexaoSqlite(Path.Combine(_pasta, "alexandria.db"));
        new MigradorDeBanco(_fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();
        var registro = new Registro();
        var salvar = new SalvarEmMemoria(registro);
        var escrita = new FabricaDeUnidadeDeTrabalho(_fabrica);
        var colaboradores = new ColaboradoresDoLeitor
        {
            CriarDestaque = new CriarDestaque(escrita, TimeProvider.System, NullLogger<CriarDestaque>.Instance),
            ListarDestaques = new ListarDestaquesDoLivro(new ConsultasDeLivros(_fabrica), new ConsultasDeDestaques(_fabrica), NullLogger<ListarDestaquesDoLivro>.Instance),
            ExcluirDestaque = new ExcluirDestaque(escrita, NullLogger<ExcluirDestaque>.Instance),
            CriarNota = new CriarNota(escrita, TimeProvider.System, NullLogger<CriarNota>.Instance),
            AtualizarNota = new AtualizarNota(escrita, TimeProvider.System, NullLogger<AtualizarNota>.Instance),
            ExcluirNota = new ExcluirNota(escrita, NullLogger<ExcluirNota>.Instance),
            ListarNotas = new ListarNotasDoLivro(new ConsultasDeLivros(_fabrica), new ConsultasDeNotas(_fabrica), NullLogger<ListarNotasDoLivro>.Instance),
        };
        var marcadores = new MarcadoresEmMemoria(registro);
        Vm = _amb.NaUi(() => new LeitorViewModel(_abrir, salvar, marcadores, marcadores, new JanelaDoAmbiente(_amb.Controlador), new ShellFalso(registro), new RelogioManual(), NullLoggerFactory.Instance, colaboradores: colaboradores)).GetAwaiter().GetResult();
    }

    public LeitorViewModel Vm { get; }

    /// <summary>Semeia (uma vez por caminho) o livro no banco e o abre pelo ViewModel, na pagina 1. O caminho relativo ja esta no armazenamento do ambiente.</summary>
    public async Task AbrirAsync(string caminhoRelativo, int totalPaginas, string? titulo = null)
    {
        if (!_porCaminho.TryGetValue(caminhoRelativo, out var livro))
        {
            var instante = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
            var hash = (Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")).Substring(0, 64);
            livro = new Livro(
                LivroId.Novo(instante.AddSeconds(++_sequencia)), titulo ?? Path.GetFileNameWithoutExtension(caminhoRelativo), "Autor", null, null, null, FonteDosMetadados.Pdf,
                caminhoRelativo, Path.GetFileName(caminhoRelativo), 1000, new HashSha256(hash), totalPaginas, SituacaoTexto.Ok, 1, instante, null);
            await using (var trabalho = await new FabricaDeUnidadeDeTrabalho(_fabrica).CriarAsync(CancellationToken.None))
            {
                await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
                await trabalho.ConfirmarAsync(CancellationToken.None);
            }

            _abrir.Semear(livro);
            _porCaminho[caminhoRelativo] = livro;
        }

        await _amb.Executar(() => Vm.AbrirAsync(livro.Id));
        Assert.Equal(EstadoDoLeitor.Lendo, Vm.Estado);
    }

    public Task FecharAsync() => _amb.Executar(() => Vm.VoltarAsync());

    public int Destaques => Contar("highlight");

    public int Notas => Contar("note");

    public int Contar(string tabela)
    {
        using var c = _fabrica.Abrir();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {tabela}";
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Paginas dos destaques gravados, em ordem (para conferir contra a selecao).</summary>
    public IReadOnlyList<int> PaginasDosDestaques()
    {
        using var c = _fabrica.Abrir();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT page FROM highlight ORDER BY page";
        using var r = cmd.ExecuteReader();
        var lista = new List<int>();
        while (r.Read())
        {
            lista.Add(r.GetInt32(0));
        }

        return lista;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _amb.Executar(() => Vm.VoltarAsync());
            await _amb.Executar(() => Vm.EncerrarAsync());
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException)
        {
            // o viewer ja foi fechado pelo teste
        }

        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_pasta, true);
        }
        catch (IOException)
        {
            // pasta temporaria: o sistema limpa depois
        }
    }
}
