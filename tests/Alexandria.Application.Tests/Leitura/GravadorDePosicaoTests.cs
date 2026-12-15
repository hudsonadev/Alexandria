using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;
using static Alexandria.Application.Tests.Leitura.PontosDeTeste;

namespace Alexandria.Application.Tests.Leitura;

/// <summary>Debounce e coalescencia da posicao (E3-2). Todo o tempo e do relogio manual: nenhum teste espera de verdade.</summary>
public sealed class GravadorDePosicaoTests
{
    private static readonly TimeSpan Quase = TimeSpan.FromMilliseconds(749);
    private static readonly TimeSpan Milissegundo = TimeSpan.FromMilliseconds(1);
    private readonly LivroId _livro = LivroId.Novo(new DateTimeOffset(2026, 11, 3, 10, 0, 0, TimeSpan.Zero));
    private readonly RelogioManual _relogio = new();
    private readonly SalvarFalso _salvar = new();
    private readonly LogEmLista<GravadorDePosicao> _log = new();

    private GravadorDePosicao Novo(OpcoesDoGravadorDePosicao? opcoes = null) => new(_salvar, _livro, _relogio, _log, opcoes);

    [Fact]
    public async Task Nao_grava_antes_dos_750_ms_e_grava_uma_vez_so_com_a_posicao_mais_recente()
    {
        await using var gravador = Novo();

        gravador.Registrar(Ponto(10, 0.1));
        _relogio.Avancar(TimeSpan.FromMilliseconds(300));
        gravador.Registrar(Ponto(11, 0.2));
        _relogio.Avancar(TimeSpan.FromMilliseconds(300));
        gravador.Registrar(Ponto(12, 0.3, zoom: 1.5));
        _relogio.Avancar(Quase);
        Assert.Empty(_salvar.Chamadas);

        _relogio.Avancar(Milissegundo);
        await EsperarAsync(() => _salvar.Chamadas.Count == 1, "o debounce nao gravou");

        var (livro, ponto) = Assert.Single(_salvar.Chamadas);
        Assert.Equal(_livro, livro);
        Assert.Equal(Ponto(12, 0.3, zoom: 1.5), ponto);
        Assert.False(gravador.TemPendente);
    }

    [Fact]
    public async Task Cada_posicao_nova_reinicia_a_espera()
    {
        await using var gravador = Novo();

        gravador.Registrar(Ponto(1));
        _relogio.Avancar(Quase);
        gravador.Registrar(Ponto(2)); // 1 ms antes de vencer: recomeca
        _relogio.Avancar(Quase);

        Assert.Empty(_salvar.Chamadas);
        _relogio.Avancar(Milissegundo);
        await EsperarAsync(() => _salvar.Chamadas.Count == 1, "nao gravou depois de 750 ms quieto");
        Assert.Equal(Ponto(2), _salvar.Chamadas[0].Ponto);
    }

    [Fact]
    public async Task Rolagem_sem_parar_ainda_grava_ao_atingir_a_espera_maxima_de_5_s()
    {
        await using var gravador = Novo();

        // Uma posicao a cada 500 ms: o debounce de 750 ms nunca venceria sozinho.
        for (var i = 1; i <= 10; i++)
        {
            gravador.Registrar(Ponto(i));
            Assert.Empty(_salvar.Chamadas);
            _relogio.Avancar(TimeSpan.FromMilliseconds(500));
        }

        await EsperarAsync(() => _salvar.Chamadas.Count == 1, "a espera maxima nao gravou");
        Assert.Equal(Ponto(10), _salvar.Chamadas[0].Ponto);
    }

    [Fact]
    public async Task Descarregar_grava_na_hora_e_o_debounce_nao_grava_de_novo()
    {
        await using var gravador = Novo();
        gravador.Registrar(Ponto(42, 0.5));

        var resultado = await gravador.DescarregarAsync();

        Assert.True(resultado.Sucesso);
        Assert.Equal(Ponto(42, 0.5), Assert.Single(_salvar.Chamadas).Ponto);
        _relogio.Avancar(TimeSpan.FromSeconds(30));
        Assert.Single(_salvar.Chamadas);
    }

    [Fact]
    public async Task Descarregar_sem_pendente_nao_grava()
    {
        await using var gravador = Novo();

        Assert.True((await gravador.DescarregarAsync()).Sucesso);

        Assert.Empty(_salvar.Chamadas);
    }

    [Fact]
    public async Task Posicao_igual_a_ultima_gravada_nao_volta_a_ser_gravada()
    {
        await using var gravador = Novo();
        gravador.Registrar(Ponto(7, 0.25));
        await gravador.DescarregarAsync();

        gravador.Registrar(Ponto(7, 0.25));

        Assert.False(gravador.TemPendente);
        await gravador.DescarregarAsync();
        Assert.Single(_salvar.Chamadas);
    }

    [Fact]
    public async Task Gravacoes_acontecem_uma_por_vez_e_em_ordem()
    {
        var primeira = new TaskCompletionSource<Resultado>(TaskCreationOptions.RunContinuationsAsynchronously);
        _salvar.Comportamento = n => n == 1 ? primeira.Task : Task.FromResult(Resultado.Ok());
        await using var gravador = Novo();

        gravador.Registrar(Ponto(1));
        _relogio.Avancar(TimeSpan.FromMilliseconds(750));
        await EsperarAsync(() => _salvar.Chamadas.Count == 1, "a primeira gravacao nao comecou");
        gravador.Registrar(Ponto(2));
        _relogio.Avancar(TimeSpan.FromMilliseconds(750)); // a segunda tenta enquanto a primeira ainda esta no ar
        await Task.Delay(50);
        Assert.Single(_salvar.Chamadas);

        primeira.SetResult(Resultado.Ok());

        await EsperarAsync(() => _salvar.Chamadas.Count == 2, "a segunda gravacao nao veio depois da primeira");
        Assert.Equal([Ponto(1), Ponto(2)], _salvar.Chamadas.Select(c => c.Ponto));
    }

    [Fact]
    public async Task Descarregar_espera_a_gravacao_em_andamento_terminar()
    {
        var primeira = new TaskCompletionSource<Resultado>(TaskCreationOptions.RunContinuationsAsynchronously);
        _salvar.Comportamento = n => n == 1 ? primeira.Task : Task.FromResult(Resultado.Ok());
        await using var gravador = Novo();
        gravador.Registrar(Ponto(1));
        _relogio.Avancar(TimeSpan.FromMilliseconds(750));
        await EsperarAsync(() => _salvar.Chamadas.Count == 1, "a primeira gravacao nao comecou");
        gravador.Registrar(Ponto(2));

        var descarga = gravador.DescarregarAsync();
        await Task.Delay(50);
        Assert.False(descarga.IsCompleted);

        primeira.SetResult(Resultado.Ok());
        Assert.True((await descarga).Sucesso);
        Assert.Equal([Ponto(1), Ponto(2)], _salvar.Chamadas.Select(c => c.Ponto));
    }

    [Fact]
    public async Task Falha_do_banco_mantem_a_posicao_pendente_e_a_proxima_tentativa_a_grava()
    {
        var recusa = Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar));
        _salvar.Comportamento = n => Task.FromResult(n == 1 ? recusa : Resultado.Ok());
        await using var gravador = Novo();
        gravador.Registrar(Ponto(9, 0.9));

        var primeira = await gravador.DescarregarAsync();

        Assert.True(primeira.Falhou);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, primeira.Erro.Codigo);
        Assert.True(gravador.TemPendente);

        var segunda = await gravador.DescarregarAsync();

        Assert.True(segunda.Sucesso);
        Assert.False(gravador.TemPendente);
        Assert.Equal([Ponto(9, 0.9), Ponto(9, 0.9)], _salvar.Chamadas.Select(c => c.Ponto));
    }

    [Fact]
    public async Task Posicao_mais_nova_que_chega_durante_uma_falha_nao_e_substituida_pela_antiga()
    {
        var segurada = new TaskCompletionSource<Resultado>(TaskCreationOptions.RunContinuationsAsynchronously);
        _salvar.Comportamento = n => n == 1 ? segurada.Task : Task.FromResult(Resultado.Ok());
        await using var gravador = Novo();
        gravador.Registrar(Ponto(1));
        var descarga = gravador.DescarregarAsync();
        await EsperarAsync(() => _salvar.Chamadas.Count == 1, "a gravacao nao comecou");

        gravador.Registrar(Ponto(2)); // chega enquanto a 1 esta no ar
        segurada.SetResult(Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar)));
        await descarga;
        await gravador.DescarregarAsync();

        Assert.Equal(Ponto(2), _salvar.Chamadas[^1].Ponto);
        Assert.False(gravador.TemPendente);
    }

    [Fact]
    public async Task Defeito_no_caso_de_uso_durante_o_debounce_nao_derruba_e_vai_para_o_log()
    {
        _salvar.Comportamento = _ => throw new InvalidOperationException("defeito injetado");
        await using var gravador = Novo();
        gravador.Registrar(Ponto(3));

        _relogio.Avancar(TimeSpan.FromMilliseconds(750)); // o callback do temporizador nao pode lancar

        await EsperarAsync(() => _log.Registros.Any(r => r.Nivel == Microsoft.Extensions.Logging.LogLevel.Error), "o defeito nao foi registrado");
        Assert.True(gravador.TemPendente);
    }

    [Fact]
    public async Task DisposeAsync_grava_o_que_sobrou_e_depois_ignora_novas_posicoes()
    {
        var gravador = Novo();
        gravador.Registrar(Ponto(5, 0.5));

        await gravador.DisposeAsync();
        gravador.Registrar(Ponto(6));
        _relogio.Avancar(TimeSpan.FromSeconds(10));
        await gravador.DisposeAsync(); // segunda chamada nao faz nada

        Assert.Equal(Ponto(5, 0.5), Assert.Single(_salvar.Chamadas).Ponto);
    }

    [Fact]
    public async Task Registrar_de_varias_threads_ao_mesmo_tempo_grava_uma_das_posicoes_registradas_sem_falhar()
    {
        await using var gravador = Novo();

        Parallel.For(1, 2000, i => gravador.Registrar(Ponto(i)));
        var resultado = await gravador.DescarregarAsync();

        Assert.True(resultado.Sucesso);
        Assert.InRange(_salvar.Chamadas.Count, 1, 2);
        Assert.InRange(_salvar.Chamadas[^1].Ponto.Pagina.Valor, 1, 1999);
    }

    [Fact]
    public void Opcoes_incoerentes_sao_recusadas()
    {
        Assert.Throws<ArgumentException>(() => Novo(new OpcoesDoGravadorDePosicao { Atraso = TimeSpan.Zero }));
        Assert.Throws<ArgumentException>(() => Novo(new OpcoesDoGravadorDePosicao { Atraso = TimeSpan.FromSeconds(2), EsperaMaxima = TimeSpan.FromSeconds(1) }));
    }
}
