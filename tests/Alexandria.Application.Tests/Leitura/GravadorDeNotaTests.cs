using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;
using static Alexandria.Application.Tests.Leitura.PontosDeTeste;

namespace Alexandria.Application.Tests.Leitura;

/// <summary>Autosave das notas (E4-3): debounce de 600 ms, espera maxima, descarga, falha que mantem o texto, ordem e nada de sobrescrever texto novo.</summary>
public sealed class GravadorDeNotaTests
{
    private static readonly TimeSpan Quase = TimeSpan.FromMilliseconds(599);
    private static readonly TimeSpan Milissegundo = TimeSpan.FromMilliseconds(1);
    private readonly LivroId _livro = LivroId.Novo(new DateTimeOffset(2026, 11, 3, 10, 0, 0, TimeSpan.Zero));
    private readonly RelogioManual _relogio = new();
    private readonly AtualizarFalso _atualizar = new();
    private readonly LogEmLista<GravadorDeNota> _log = new();
    private readonly Guid _a = Guid.NewGuid();
    private readonly Guid _b = Guid.NewGuid();

    private GravadorDeNota Novo(OpcoesDoGravadorDeNota? opcoes = null) => new(_atualizar, _livro, _relogio, _log, opcoes);

    [Fact]
    public async Task Grava_uma_vez_so_com_o_texto_mais_recente_depois_de_600_ms_quieto()
    {
        await using var gravador = Novo();

        gravador.Registrar(_a, "o");
        _relogio.Avancar(TimeSpan.FromMilliseconds(300));
        gravador.Registrar(_a, "ol");
        _relogio.Avancar(Quase);
        Assert.Empty(_atualizar.Chamadas);
        Assert.Equal(EstadoDeGravacaoDaNota.Salvando, gravador.EstadoDe(_a));

        _relogio.Avancar(Milissegundo);
        await EsperarAsync(() => _atualizar.Chamadas.Count == 1, "o debounce nao gravou");

        Assert.Equal((_a, "ol"), _atualizar.Chamadas.Single());
        await EsperarAsync(() => gravador.EstadoDe(_a) == EstadoDeGravacaoDaNota.Salvo, "nao voltou a Salvo");
        Assert.False(gravador.TemPendente);
    }

    [Fact]
    public async Task Digitando_sem_parar_grava_ao_atingir_a_espera_maxima()
    {
        await using var gravador = Novo();

        for (var i = 1; i <= 12; i++)
        {
            gravador.Registrar(_a, new string('x', i));
            Assert.Empty(_atualizar.Chamadas);
            _relogio.Avancar(TimeSpan.FromMilliseconds(450));
        }

        await EsperarAsync(() => _atualizar.Chamadas.Count >= 1, "a espera maxima nao gravou");
        Assert.True(_atualizar.Chamadas[0].Corpo.Length >= 10);
    }

    [Fact]
    public async Task Descarregar_grava_na_hora_e_o_debounce_nao_grava_de_novo()
    {
        await using var gravador = Novo();
        gravador.Registrar(_a, "texto");

        var r = await gravador.DescarregarAsync();
        _relogio.Avancar(TimeSpan.FromSeconds(10));
        await Task.Delay(50);

        Assert.True(r.Sucesso);
        Assert.Single(_atualizar.Chamadas);
        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, gravador.EstadoDe(_a));
    }

    [Fact]
    public async Task Descarregar_de_uma_nota_nao_grava_as_outras_e_descarregar_tudo_grava_na_ordem_de_digitacao()
    {
        await using var gravador = Novo();
        gravador.Registrar(_b, "b1");
        gravador.Registrar(_a, "a1");

        await gravador.DescarregarAsync(_a);
        Assert.Equal([(_a, "a1")], _atualizar.Chamadas);

        gravador.Registrar(_a, "a2");
        await gravador.DescarregarAsync();
        Assert.Equal([(_a, "a1"), (_b, "b1"), (_a, "a2")], _atualizar.Chamadas);
    }

    [Fact]
    public async Task Texto_igual_ao_que_o_banco_ja_tem_nao_e_regravado()
    {
        await using var gravador = Novo();
        gravador.Acompanhar(_a, "igual");

        gravador.Registrar(_a, "igual");
        await gravador.DescarregarAsync();

        Assert.Empty(_atualizar.Chamadas);
        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, gravador.EstadoDe(_a));
    }

    [Fact]
    public async Task Falha_mantem_o_texto_vira_Nao_salvo_com_o_erro_e_a_nova_tentativa_grava()
    {
        await using var gravador = Novo();
        _atualizar.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        gravador.Registrar(_a, "importante");

        var r = await gravador.DescarregarAsync();

        Assert.True(r.Falhou);
        Assert.Equal(EstadoDeGravacaoDaNota.NaoSalvo, gravador.EstadoDe(_a));
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, gravador.UltimoErroDe(_a)!.Value.Codigo);
        Assert.True(gravador.TemPendenteDa(_a));

        _atualizar.Falha = null;
        var denovo = await gravador.DescarregarAsync(_a);

        Assert.True(denovo.Sucesso);
        Assert.Equal("importante", _atualizar.Gravado[_a]);
        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, gravador.EstadoDe(_a));
        Assert.Null(gravador.UltimoErroDe(_a));
    }

    [Fact]
    public async Task Falha_de_banco_e_repetida_sozinha_depois_do_atraso_da_nova_tentativa()
    {
        await using var gravador = Novo();
        _atualizar.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        gravador.Registrar(_a, "texto");
        _relogio.Avancar(TimeSpan.FromMilliseconds(600));
        await EsperarAsync(() => gravador.EstadoDe(_a) == EstadoDeGravacaoDaNota.NaoSalvo, "nao marcou Nao salvo");

        _atualizar.Falha = null;
        _relogio.Avancar(TimeSpan.FromSeconds(5));

        await EsperarAsync(() => gravador.EstadoDe(_a) == EstadoDeGravacaoDaNota.Salvo, "a nova tentativa automatica nao gravou");
        Assert.Equal("texto", _atualizar.Gravado[_a]);
    }

    [Fact]
    public async Task Erro_que_repetir_nao_resolve_nao_e_tentado_sozinho_mas_o_texto_continua_pendente()
    {
        await using var gravador = Novo();
        _atualizar.Falha = CodigosDeErro.Notas.NaoEncontrada;
        gravador.Registrar(_a, "texto");
        _relogio.Avancar(TimeSpan.FromMilliseconds(600));
        await EsperarAsync(() => gravador.EstadoDe(_a) == EstadoDeGravacaoDaNota.NaoSalvo, "nao marcou Nao salvo");
        var chamadas = _atualizar.Chamadas.Count;

        _relogio.Avancar(TimeSpan.FromSeconds(60));
        await Task.Delay(50);

        Assert.Equal(chamadas, _atualizar.Chamadas.Count);
        Assert.True(gravador.TemPendenteDa(_a));
    }

    [Fact]
    public async Task VaiTentarDeNovo_e_verdadeiro_durante_as_tentativas_e_falso_depois_das_6_e_em_erro_que_repetir_nao_resolve()
    {
        await using var gravador = Novo();
        Assert.False(gravador.VaiTentarDeNovo(_a)); // nota sem pendencia

        _atualizar.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        gravador.Registrar(_a, "texto");
        _relogio.Avancar(TimeSpan.FromMilliseconds(600));
        await EsperarAsync(() => gravador.EstadoDe(_a) == EstadoDeGravacaoDaNota.NaoSalvo, "nao marcou Nao salvo");
        Assert.True(gravador.VaiTentarDeNovo(_a));

        for (var i = 0; i < 10 && gravador.VaiTentarDeNovo(_a); i++)
        {
            _relogio.Avancar(TimeSpan.FromSeconds(5));
            await Task.Delay(40);
        }

        await EsperarAsync(() => !gravador.VaiTentarDeNovo(_a), "continuou tentando depois das tentativas automaticas");
        Assert.Equal(EstadoDeGravacaoDaNota.NaoSalvo, gravador.EstadoDe(_a));
        Assert.True(gravador.TemPendenteDa(_a));

        _atualizar.Falha = CodigosDeErro.Notas.NaoEncontrada;
        gravador.Registrar(_b, "outro");
        _relogio.Avancar(TimeSpan.FromMilliseconds(600));
        await EsperarAsync(() => gravador.EstadoDe(_b) == EstadoDeGravacaoDaNota.NaoSalvo, "nao marcou Nao salvo (b)");
        Assert.False(gravador.VaiTentarDeNovo(_b));
    }

    [Fact]
    public async Task DescartarPendente_limpa_o_texto_volta_a_Salvo_devolve_o_ultimo_gravado_e_nada_e_regravado_depois()
    {
        await using var gravador = Novo();
        gravador.Registrar(_a, "gravado");
        await gravador.DescarregarAsync();
        _atualizar.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        gravador.Registrar(_a, "gravado e mais um pouco");
        _relogio.Avancar(TimeSpan.FromMilliseconds(600));
        await EsperarAsync(() => gravador.EstadoDe(_a) == EstadoDeGravacaoDaNota.NaoSalvo, "nao marcou Nao salvo");
        var chamadas = _atualizar.Chamadas.Count;

        var devolvido = await gravador.DescartarPendenteAsync(_a);

        Assert.Equal("gravado", devolvido);
        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, gravador.EstadoDe(_a));
        Assert.False(gravador.TemPendenteDa(_a));
        Assert.False(gravador.VaiTentarDeNovo(_a));
        Assert.Null(gravador.UltimoErroDe(_a));
        _atualizar.Falha = null;
        _relogio.Avancar(TimeSpan.FromSeconds(60));
        await Task.Delay(60);
        Assert.Equal(chamadas, _atualizar.Chamadas.Count);
        Assert.Equal("gravado", _atualizar.Gravado[_a]);
    }

    [Fact]
    public async Task DescartarPendente_de_nota_desconhecida_ou_sem_pendencia_nao_faz_nada_e_devolve_nulo()
    {
        await using var gravador = Novo();

        Assert.Null(await gravador.DescartarPendenteAsync(_a));
        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, gravador.EstadoDe(_a));
    }

    [Fact]
    public async Task Texto_digitado_durante_uma_gravacao_em_andamento_nunca_e_perdido_nem_sobrescrito_por_texto_antigo()
    {
        await using var gravador = Novo();
        var liberar = new TaskCompletionSource();
        _atualizar.Segurar = liberar.Task;
        gravador.Registrar(_a, "velho");
        var descarga = gravador.DescarregarAsync();
        await EsperarAsync(() => _atualizar.Chamadas.Count == 1, "a primeira gravacao nao comecou");

        gravador.Registrar(_a, "novo");
        liberar.SetResult();
        await descarga;
        await gravador.DescarregarAsync();

        Assert.Equal([(_a, "velho"), (_a, "novo")], _atualizar.Chamadas);
        Assert.Equal("novo", _atualizar.Gravado[_a]);
        Assert.Equal("novo", gravador.UltimoGravadoDe(_a));
    }

    [Fact]
    public async Task Esquecer_a_nota_descarta_o_texto_pendente()
    {
        await using var gravador = Novo();
        gravador.Registrar(_a, "vai sumir");

        gravador.Esquecer(_a);
        await gravador.DescarregarAsync();
        _relogio.Avancar(TimeSpan.FromSeconds(10));
        await Task.Delay(50);

        Assert.Empty(_atualizar.Chamadas);
    }

    [Fact]
    public async Task Eventos_de_estado_avisam_a_nota_certa_e_o_estado_lido_na_hora_e_o_verdadeiro()
    {
        await using var gravador = Novo();
        var avisos = new List<Guid>();
        gravador.AoMudarEstado += avisos.Add;

        gravador.Registrar(_a, "x");
        await gravador.DescarregarAsync();

        Assert.NotEmpty(avisos);
        Assert.All(avisos, id => Assert.Equal(_a, id));
        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, gravador.EstadoDe(_a));
    }

    [Fact]
    public async Task Dispose_grava_o_que_sobrou_e_depois_disso_Registrar_nao_faz_nada()
    {
        var gravador = Novo();
        gravador.Registrar(_a, "ultimo");

        await gravador.DisposeAsync();
        gravador.Registrar(_a, "depois");
        await Task.Delay(30);

        Assert.Equal([(_a, "ultimo")], _atualizar.Chamadas);
    }

    [Fact]
    public void Opcoes_invalidas_sao_recusadas()
    {
        Assert.Throws<ArgumentException>(() => Novo(new OpcoesDoGravadorDeNota { Atraso = TimeSpan.Zero }));
        Assert.Throws<ArgumentException>(() => Novo(new OpcoesDoGravadorDeNota { Atraso = TimeSpan.FromSeconds(9), EsperaMaxima = TimeSpan.FromSeconds(1) }));
    }

    [Fact]
    public async Task O_texto_da_nota_nunca_vai_para_o_log()
    {
        await using var gravador = Novo();
        _atualizar.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        gravador.Registrar(_a, "segredo-da-pessoa");

        await gravador.DescarregarAsync();
        await gravador.DisposeAsync();

        Assert.DoesNotContain(_log.Registros.Select(r => r.Mensagem), m => m.Contains("segredo-da-pessoa", StringComparison.Ordinal));
    }

    private sealed class AtualizarFalso : IAtualizarNota
    {
        private readonly object _trava = new();
        private readonly List<(Guid Nota, string Corpo)> _chamadas = [];
        private readonly Dictionary<Guid, string> _gravado = [];

        public CodigoErro? Falha { get; set; }

        public Task? Segurar { get; set; }

        public IReadOnlyList<(Guid Nota, string Corpo)> Chamadas
        {
            get
            {
                lock (_trava)
                {
                    return [.. _chamadas];
                }
            }
        }

        public IReadOnlyDictionary<Guid, string> Gravado
        {
            get
            {
                lock (_trava)
                {
                    return new Dictionary<Guid, string>(_gravado);
                }
            }
        }

        public async Task<Resultado<NotaDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, string corpo, CancellationToken ct)
        {
            var segurar = Segurar;
            lock (_trava)
            {
                _chamadas.Add((notaId, corpo));
            }

            if (segurar is not null)
            {
                Segurar = null;
                await segurar.ConfigureAwait(false);
            }

            if (Falha is { } codigo)
            {
                return Resultado<NotaDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo));
            }

            lock (_trava)
            {
                _gravado[notaId] = corpo;
            }

            var nota = Anotacao.NovaDePagina(livro, new NumeroPagina(1), corpo, DateTimeOffset.UnixEpoch);
            return Resultado<NotaDoLivro>.Ok(new NotaDoLivro(nota, null));
        }
    }
}
