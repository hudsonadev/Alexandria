using Alexandria.Application.Extracao;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>E5-5: a fila roda em segundo plano, uma vez por abertura, sem bloquear quem a inicia, e para quando o app fecha.</summary>
public sealed class ReindexacaoEmSegundoPlanoTests
{
    private static readonly OpcoesDaReindexacaoEmSegundoPlano SemAtraso = new() { AtrasoInicial = TimeSpan.Zero };

    private static ReindexacaoEmSegundoPlano Criar(IReindexarBiblioteca fila, OpcoesDaReindexacaoEmSegundoPlano? opcoes = null) =>
        new(fila, TimeProvider.System, NullLogger<ReindexacaoEmSegundoPlano>.Instance, opcoes ?? SemAtraso);

    [Fact]
    public async Task Iniciar_volta_na_hora_mesmo_que_a_fila_demore()
    {
        var fila = new FilaControlada();
        using var plano = Criar(fila);

        var tarefa = plano.Iniciar(); // a fila fica bloqueada ate o teste soltar: se Iniciar esperasse por ela, o teste nunca passaria daqui

        Assert.False(tarefa.IsCompleted);
        await fila.Comecou.Task.WaitAsync(TimeSpan.FromSeconds(10));
        fila.Termina.SetResult(new ResumoDaReindexacao(2, 2, 0, 0, 0, 0, false));
        Assert.Equal(2, (await tarefa.WaitAsync(TimeSpan.FromSeconds(10))).Reindexados);
    }

    [Fact]
    public async Task Iniciar_de_novo_devolve_a_mesma_tarefa_e_so_uma_fila_roda_por_abertura()
    {
        var fila = new FilaControlada();
        using var plano = Criar(fila);

        var a = plano.Iniciar();
        var b = plano.Iniciar();
        await fila.Comecou.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Same(a, b);
        Assert.Same(a, plano.Tarefa);
        Assert.Equal(1, fila.Execucoes);
        fila.Termina.SetResult(ResumoDaReindexacao.Vazio);
        await a;
        Assert.Equal(1, fila.Execucoes);
    }

    [Fact]
    public void Antes_de_iniciar_nao_ha_tarefa_nem_progresso()
    {
        using var plano = Criar(new FilaControlada());

        Assert.Null(plano.Tarefa);
        Assert.Null(plano.Ultimo);
    }

    [Fact]
    public async Task Dispose_cancela_a_fila_em_andamento_que_vira_cancelada()
    {
        var fila = new FilaControlada();
        var plano = Criar(fila);
        var tarefa = plano.Iniciar();
        await fila.Comecou.Task.WaitAsync(TimeSpan.FromSeconds(10));

        plano.Dispose();
        var resumo = await tarefa.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(resumo.Cancelada);
        Assert.True(fila.Cancelado);
    }

    [Fact]
    public async Task Dispose_durante_o_atraso_inicial_cancela_sem_nunca_chamar_a_fila()
    {
        var fila = new FilaControlada();
        var plano = Criar(fila, new OpcoesDaReindexacaoEmSegundoPlano { AtrasoInicial = TimeSpan.FromMinutes(5) });
        var tarefa = plano.Iniciar();

        plano.Dispose();
        var resumo = await tarefa.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(resumo.Cancelada);
        Assert.Equal(0, fila.Execucoes);
    }

    [Fact]
    public async Task Progresso_fica_em_Ultimo_e_dispara_o_evento_e_ouvinte_com_defeito_nao_derruba_a_fila()
    {
        var fila = new FilaControlada { Relatos = [new ProgressoDaReindexacao(FaseDaReindexacao.Procurando, 0, 0, null, 0, 0), new ProgressoDaReindexacao(FaseDaReindexacao.Concluida, 1, 1, null, 0, 0)] };
        using var plano = Criar(fila);
        var vistos = new List<FaseDaReindexacao>();
        plano.ProgressoMudou += (_, _) => throw new InvalidOperationException("ouvinte ruim");
        plano.ProgressoMudou += (_, p) => vistos.Add(p.Fase);
        fila.Termina.SetResult(new ResumoDaReindexacao(1, 1, 0, 0, 0, 0, false));

        var resumo = await plano.Iniciar().WaitAsync(TimeSpan.FromSeconds(10));

        // O 1o ouvinte lanca; o 2o continua sendo chamado e a fila termina normalmente.
        Assert.Equal(1, resumo.Reindexados);
        Assert.Equal([FaseDaReindexacao.Procurando, FaseDaReindexacao.Concluida], vistos);
        Assert.Equal(FaseDaReindexacao.Concluida, plano.Ultimo!.Fase);
    }

    [Fact]
    public async Task Defeito_inesperado_da_fila_vira_resumo_com_erro_e_nunca_lanca()
    {
        var fila = new FilaControlada();
        using var plano = Criar(fila);
        fila.Termina.SetException(new InvalidOperationException("defeito"));

        var resumo = await plano.Iniciar().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(1, resumo.ComErro);
        Assert.False(resumo.Cancelada);
    }

    [Fact]
    public void Dependencias_nulas_sao_recusadas()
    {
        Assert.Throws<ArgumentNullException>(() => new ReindexacaoEmSegundoPlano(null!, TimeProvider.System, NullLogger<ReindexacaoEmSegundoPlano>.Instance));
        Assert.Throws<ArgumentNullException>(() => new ReindexacaoEmSegundoPlano(new FilaControlada(), null!, NullLogger<ReindexacaoEmSegundoPlano>.Instance));
        Assert.Throws<ArgumentNullException>(() => new ReindexacaoEmSegundoPlano(new FilaControlada(), TimeProvider.System, null!));
    }

    private sealed class FilaControlada : IReindexarBiblioteca
    {
        private int _execucoes;

        public TaskCompletionSource Comecou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<ResumoDaReindexacao> Termina { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<ProgressoDaReindexacao> Relatos { get; init; } = [];

        public bool Cancelado { get; private set; }

        public int Execucoes => Volatile.Read(ref _execucoes);

        public async Task<ResumoDaReindexacao> ExecutarAsync(IProgress<ProgressoDaReindexacao>? progresso, CancellationToken ct)
        {
            Interlocked.Increment(ref _execucoes);
            foreach (var relato in Relatos)
            {
                progresso?.Report(relato);
            }

            Comecou.TrySetResult();
            try
            {
                return await Termina.Task.WaitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                Cancelado = true;
                throw;
            }
        }
    }
}
