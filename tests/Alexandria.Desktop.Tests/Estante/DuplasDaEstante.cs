using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Servicos;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Estante;

internal sealed class DespachanteImediato : IDespachanteDaUi
{
    public void Postar(Action acao) => acao();

    public Task<T> ExecutarAsync<T>(Func<Task<T>> funcao) => funcao();
}

/// <summary>Relogio e temporizadores que so andam quando o teste manda (a busca e os avisos dependem de tempo).</summary>
internal sealed class RelogioManual : TimeProvider
{
    private readonly List<TemporizadorManual> _temporizadores = [];
    private DateTimeOffset _agora = new(2026, 12, 12, 15, 30, 0, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => _agora;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var temporizador = new TemporizadorManual(this, callback, state);
        temporizador.Change(dueTime, period);
        _temporizadores.Add(temporizador);
        return temporizador;
    }

    public void Avancar(TimeSpan tempo)
    {
        _agora += tempo;
        foreach (var t in _temporizadores.ToArray())
        {
            t.DispararSeVenceu();
        }
    }

    public int TemporizadoresAtivos => _temporizadores.Count(t => !t.Descartado && t.Vence is not null);

    private sealed class TemporizadorManual(RelogioManual relogio, TimerCallback callback, object? estado) : ITimer
    {
        public DateTimeOffset? Vence { get; private set; }

        public bool Descartado { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Vence = dueTime == Timeout.InfiniteTimeSpan ? null : relogio._agora + dueTime;
            return true;
        }

        public void DispararSeVenceu()
        {
            if (!Descartado && Vence is { } vence && vence <= relogio._agora)
            {
                Vence = null;
                callback(estado);
            }
        }

        public void Dispose() => Descartado = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

internal static class Dados
{
    public static readonly DateTimeOffset Base = new(2026, 11, 3, 10, 0, 0, TimeSpan.Zero);

    public static LivroResumo Resumo(
        string titulo, string? autor = "Autor", int total = 100, int? pagina = null, SituacaoTexto situacao = SituacaoTexto.Ok,
        DateTimeOffset? lidoEm = null, LivroId? id = null) =>
        new(id ?? LivroId.Novo(), titulo, autor, total, situacao, Base, lidoEm, pagina);

    public static Livro Livro(string titulo, SituacaoTexto situacao = SituacaoTexto.Ok, LivroId? id = null) =>
        new(id ?? LivroId.Novo(), titulo, "Autor", null, null, null, FonteDosMetadados.Pdf, "livros/x.pdf", "x.pdf", 1000,
            new HashSha256(new string('a', 64)), 10, situacao, 0, Base, null);

    public static EstadoDaEstante Estado(params LivroResumo[] livros) =>
        new(livros, livros.Length, livros.Length, null, false);

    public static EstadoDaEstante EstadoComContinuar(LivroResumo continuar, params LivroResumo[] livros) =>
        new(livros, livros.Length, livros.Length, continuar, false);

    public static EstadoDaEstante Vazio() => new([], 0, 0, null, false);

    public static EstadoDaEstante Busca(int totalNaBiblioteca, params LivroResumo[] achados) =>
        new(achados, totalNaBiblioteca, achados.Length, null, true);

    public static ResumoDoLote Lote(
        int total, IEnumerable<ItemImportado>? importados = null, IEnumerable<ItemPulado>? pulados = null,
        IEnumerable<FalhaDoItem>? falhas = null, IEnumerable<string>? cancelados = null) =>
        new(total, (importados ?? []).ToList(), (pulados ?? []).ToList(), (falhas ?? []).ToList(), (cancelados ?? []).ToList(), 0);

    public static ProgressoDoLote Progresso(
        int indice, int total, string nome, FaseDoItem fase, long bytes = 0, int importados = 0, int pulados = 0, int falhas = 0, FalhaDoItem? ultima = null) =>
        new(EstadoDoLote.EmAndamento, indice, total, nome, fase, bytes, importados, pulados, falhas, ultima);

    public static Erro Erro(CodigoErro codigo) => CodigosDeErro.ErroPadrao(codigo);
}

internal sealed class ConsultarFalsa : IConsultarEstante
{
    public Func<ConsultaLivros, Resultado<EstadoDaEstante>> Resposta { get; set; } = _ => Resultado<EstadoDaEstante>.Ok(Dados.Vazio());

    public List<ConsultaLivros> Consultas { get; } = [];

    public Func<ConsultaLivros, Task>? Antes { get; set; }

    public async Task<Resultado<EstadoDaEstante>> ExecutarAsync(ConsultaLivros consulta, CancellationToken ct)
    {
        lock (Consultas)
        {
            Consultas.Add(consulta);
        }

        if (Antes is not null)
        {
            await Antes(consulta);
        }

        ct.ThrowIfCancellationRequested();
        return Resposta(consulta);
    }
}

internal sealed class PrevisaoFalsa : IPrevisaoRemocao
{
    public Resultado<PrevisaoDeRemocao> Resposta { get; set; } =
        Resultado<PrevisaoDeRemocao>.Ok(new PrevisaoDeRemocao("Odisseia", new ContagemRemocao(3, 1, 2)));

    public Task<Resultado<PrevisaoDeRemocao>> ExecutarAsync(LivroId id, CancellationToken ct) => Task.FromResult(Resposta);
}

internal sealed class RemoverFalso : IRemoverLivro
{
    public Resultado<RelatorioRemocao> Resposta { get; set; } = Resultado<RelatorioRemocao>.Ok(
        new RelatorioRemocao("Odisseia", new ContagemRemocao(3, 1, 2), ModoRemocao.SoDaBiblioteca, DestinoDoPdf.ContinuaNaPasta, null, null));

    public List<(LivroId Id, ModoRemocao Modo)> Chamadas { get; } = [];

    public Task<Resultado<RelatorioRemocao>> ExecutarAsync(LivroId id, ModoRemocao modo, CancellationToken ct)
    {
        Chamadas.Add((id, modo));
        return Task.FromResult(Resposta);
    }
}

internal sealed class EditarFalso : IEditarMetadados
{
    public Func<LivroId, MetadadosEditaveis, Resultado<Livro>> Resposta { get; set; } = (id, _) => Resultado<Livro>.Ok(Dados.Livro("Novo", id: id));

    public List<(LivroId Id, MetadadosEditaveis Novos)> Chamadas { get; } = [];

    public Task<Resultado<Livro>> ExecutarAsync(LivroId id, MetadadosEditaveis novos, CancellationToken ct)
    {
        Chamadas.Add((id, novos));
        return Task.FromResult(Resposta(id, novos));
    }
}

internal sealed class ImportarFalso : IImportarLivros
{
    public EstadoDoLote Estado => EstadoDoLote.Ociosa;

    public Func<IReadOnlyList<string>, IResolvedorDeDuplicata?, IProgress<ProgressoDoLote>?, CancellationToken, Task<Resultado<ResumoDoLote>>> Roteiro { get; set; } =
        (c, _, _, _) => Task.FromResult(Resultado<ResumoDoLote>.Ok(Dados.Lote(c.Count)));

    public List<IReadOnlyList<string>> Chamadas { get; } = [];

    public Task<Resultado<ResumoDoLote>> ExecutarAsync(
        IReadOnlyList<string> caminhos, IResolvedorDeDuplicata? duplicatas, IProgress<ProgressoDoLote>? progresso, CancellationToken ct)
    {
        Chamadas.Add(caminhos);
        return Roteiro(caminhos, duplicatas, progresso, ct);
    }
}

internal sealed class SeletorFalso : ISeletorDeArquivos
{
    public IReadOnlyList<string>? Escolha { get; set; }

    public int Chamadas { get; private set; }

    public IReadOnlyList<string>? EscolherPdfs()
    {
        Chamadas++;
        return Escolha;
    }
}

internal sealed class ExploradorFalso : IExploradorDeArquivos
{
    public Dictionary<string, long> Tamanhos { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Mostrados { get; } = [];

    public void MostrarNaPasta(string caminho) => Mostrados.Add(caminho);

    public long? TamanhoDoArquivo(string caminho) => Tamanhos.TryGetValue(caminho, out var t) ? t : null;

    public List<string> PastasAbertas { get; } = [];

    public bool AbrirPastaFunciona { get; set; } = true;

    public bool AbrirPasta(string pasta)
    {
        PastasAbertas.Add(pasta);
        return AbrirPastaFunciona;
    }
}

/// <summary>Monta a Estante com fakes dos casos de uso e entrega os fakes para o teste ajustar.</summary>
internal sealed class Cenario : IDisposable
{
    public Cenario()
    {
        Estante = new EstanteViewModel(
            Consultar, Previsao, Remover, Editar, Importar, new DespachanteImediato(), Seletor, Explorador, Relogio,
            NullLogger<EstanteViewModel>.Instance);
    }

    public ConsultarFalsa Consultar { get; } = new();

    public PrevisaoFalsa Previsao { get; } = new();

    public RemoverFalso Remover { get; } = new();

    public EditarFalso Editar { get; } = new();

    public ImportarFalso Importar { get; } = new();

    public SeletorFalso Seletor { get; } = new();

    public ExploradorFalso Explorador { get; } = new();

    public RelogioManual Relogio { get; } = new();

    public EstanteViewModel Estante { get; }

    public async Task CarregarCom(EstadoDaEstante estado)
    {
        Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(estado);
        await Estante.CarregarAsync();
    }

    /// <summary>Espera uma condicao que depende de outra thread (o lote roda em segundo plano), com limite de 5 s.</summary>
    public static async Task AguardarAsync(Func<bool> condicao, string descricao)
    {
        var limite = DateTime.UtcNow.AddSeconds(5);
        while (!condicao())
        {
            if (DateTime.UtcNow > limite)
            {
                throw new TimeoutException("Nao aconteceu a tempo: " + descricao);
            }

            await Task.Delay(5);
        }
    }

    public void Dispose() => Estante.Dispose();
}
