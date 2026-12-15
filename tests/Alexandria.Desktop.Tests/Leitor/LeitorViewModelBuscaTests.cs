using Alexandria.Application.Busca;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Servicos;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>O servico de reindexacao em segundo plano, controlado pelo teste: <see cref="Emitir"/> dispara <c>ProgressoMudou</c> como a fila (numa thread propria).</summary>
internal sealed class ReindexacaoFalsa : IObservarReindexacao
{
    private EventHandler<ProgressoDaReindexacao>? _tratadores;

    public ProgressoDaReindexacao? Ultimo { get; set; }

    public int Assinantes => _tratadores?.GetInvocationList().Length ?? 0;

    public event EventHandler<ProgressoDaReindexacao>? ProgressoMudou
    {
        add => _tratadores += value;
        remove => _tratadores -= value;
    }

    public void Emitir(FaseDaReindexacao fase, LivroId? livro = null, int feitos = 0, int total = 2)
    {
        var progresso = new ProgressoDaReindexacao(fase, total, feitos, livro, 0, 0);
        Ultimo = progresso;
        _tratadores?.Invoke(this, progresso);
    }
}

/// <summary>Uma busca controlavel: cada chamada fica pendente ate o teste responder (cancelamento, "Buscando..." e ordem de chegada).</summary>
internal sealed class BuscaFalsa : IBuscarNoLivro
{
    private readonly object _trava = new();

    public List<Chamada> Chamadas { get; } = [];

    /// <summary>Se definido, responde na hora (sem ficar pendente).</summary>
    public Func<string, ResultadoBusca>? Resposta { get; set; }

    public sealed class Chamada(LivroId livro, string texto, int limite, bool prefixo, CancellationToken ct)
    {
        public LivroId Livro { get; } = livro;
        public string Texto { get; } = texto;
        public int Limite { get; } = limite;
        public bool Prefixo { get; } = prefixo;
        public CancellationToken Token { get; } = ct;
        public TaskCompletionSource<ResultadoBusca> Resposta { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public Task<ResultadoBusca> ExecutarAsync(LivroId id, string? textoDigitado, int limite, CancellationToken ct, bool prefixoNoUltimoTermo = false)
    {
        var chamada = new Chamada(id, textoDigitado ?? string.Empty, limite, prefixoNoUltimoTermo, ct);
        lock (_trava)
        {
            Chamadas.Add(chamada);
        }

        if (Resposta is { } responder)
        {
            chamada.Resposta.SetResult(responder(chamada.Texto));
        }

        return chamada.Resposta.Task;
    }

    /// <summary>A causa que a leitura barata da linha do indice devolve (E5-5); nula = nenhuma. Nao e uma busca: nao entra em <see cref="Chamadas"/>.</summary>
    public Func<LivroId, CausaDoIndice>? CausaDaFalha { get; set; }

    public List<LivroId> LeiturasDaCausa { get; } = [];

    public Task<CausaDoIndice> CausaDaFalhaDeLeituraAsync(LivroId id, CancellationToken ct)
    {
        lock (_trava)
        {
            LeiturasDaCausa.Add(id);
        }

        return Task.FromResult(CausaDaFalha?.Invoke(id) ?? CausaDoIndice.Nenhuma);
    }

    /// <summary>A situacao que a releitura barata do indice devolve (E5-5, A-07); nula = livro nao encontrado. Nao e uma busca: nao entra em <see cref="Chamadas"/>.</summary>
    public Func<LivroId, SituacaoDoTextoDoLivro?>? SituacaoDoTexto { get; set; }

    public List<LivroId> LeiturasDaSituacao { get; } = [];

    public Task<SituacaoDoTextoDoLivro?> SituacaoDoTextoAsync(LivroId id, CancellationToken ct)
    {
        lock (_trava)
        {
            LeiturasDaSituacao.Add(id);
        }

        return Task.FromResult(SituacaoDoTexto?.Invoke(id));
    }

    public async Task<Chamada> EsperarChamadaAsync(int numero)
    {
        for (var i = 0; i < 500; i++)
        {
            lock (_trava)
            {
                if (Chamadas.Count >= numero)
                {
                    return Chamadas[numero - 1];
                }
            }

            await Task.Delay(10);
        }

        throw new TimeoutException($"A chamada {numero} da busca nao veio.");
    }

    public int Total
    {
        get
        {
            lock (_trava)
            {
                return Chamadas.Count;
            }
        }
    }
}

internal static class ResultadosDeBusca
{
    public static OcorrenciaDeBusca Ocorrencia(int ordem, int pagina, int ordemNaPagina = 1, string texto = "a virtude e a medida")
        => new(pagina, ordem, ordemNaPagina, 0, new TrechoMarcado(texto, [new MarcaNoTrecho(2, 7)], 0, false, false));

    /// <summary>Um resultado concluido com <paramref name="paginas"/> (uma ocorrencia em cada pagina dada; repetir a pagina cria mais de uma na pagina).</summary>
    public static ResultadoBusca Com(params int[] paginas)
    {
        var ocorrencias = new List<OcorrenciaDeBusca>();
        var contador = new Dictionary<int, int>();
        foreach (var p in paginas)
        {
            contador[p] = contador.GetValueOrDefault(p) + 1;
            ocorrencias.Add(Ocorrencia(ocorrencias.Count + 1, p, contador[p]));
        }

        var porPagina = contador.OrderBy(c => c.Key).Select(c => new ContagemDaPagina(c.Key, c.Value)).ToList();
        return ResultadoBusca.Com(ocorrencias, ocorrencias.Count, porPagina.Count, false, ["virtude"], porPagina, true);
    }

    public static ResultadoBusca Truncado(int total, int paginas)
    {
        var lista = Enumerable.Range(1, IBuscarNoLivro.LimiteDaListaDoLeitor).Select(i => Ocorrencia(i, i)).ToList();
        return ResultadoBusca.Com(lista, total, paginas, false, ["virtude"], lista.Select(o => new ContagemDaPagina(o.Pagina, 1)).ToList(), true);
    }
}

/// <summary>Busca no livro no LeitorViewModel (E5-4 parte 2): debounce, cancelamento, "Buscando...", navegacao em roda, Esc em dois niveis, estados e descarte.</summary>
public sealed class LeitorViewModelBuscaTests
{
    private readonly Registro _registro = new();
    private readonly RelogioManual _relogio = new();
    private readonly ViewerFalso _viewer;
    private readonly AbrirEmMemoria _abrir;
    private readonly BuscaFalsa _busca = new();
    private readonly ReindexacaoFalsa _reindexacao = new();
    private readonly SalvarEmMemoria _salvar;
    private readonly MarcadoresEmMemoria _marcadores;
    private readonly LeitorViewModel _vm;

    public LeitorViewModelBuscaTests()
    {
        _salvar = new SalvarEmMemoria(_registro);
        _marcadores = new MarcadoresEmMemoria(_registro);
        _abrir = new AbrirEmMemoria(_salvar, _marcadores);
        _viewer = new ViewerFalso(_registro);
        _vm = CriarVm(ui: null);
    }

    private LeitorViewModel CriarVm(IDespachanteDaUi? ui)
    {
        var colaboradores = new ColaboradoresDoLeitor { Busca = _busca, ConstrutorDeConsulta = new ConstrutorDeConsultaFts(), Reindexacao = _reindexacao, Ui = ui };
        return new LeitorViewModel(_abrir, _salvar, _marcadores, _marcadores, new JanelaFalsa(_registro, _viewer), new ShellFalso(_registro), _relogio, NullLoggerFactory.Instance, colaboradores: colaboradores);
    }

    private static string Id(ViewerFalso v) => v.OcorrenciasDefinidas[^1].Id ?? throw new InvalidOperationException("O comando nao levou id.");

    private async Task<LivroId> AbrirAsync(SituacaoTexto situacao = SituacaoTexto.Ok)
    {
        var livro = _abrir.Semear(situacao: situacao);
        await _vm.AbrirAsync(livro.Id);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        return livro.Id;
    }

    /// <summary>Digita, deixa passar o atraso de 250 ms e espera a busca terminar.</summary>
    private async Task DigitarEBuscarAsync(string texto)
    {
        _vm.TextoDaBusca = texto;
        _relogio.Avancar(TimeSpan.FromMilliseconds(250));
        await _vm.AguardarBuscaAsync();
    }

    [Fact]
    public async Task Digitar_espera_250_ms_depois_da_ultima_tecla_e_busca_so_uma_vez()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(5, 9);

        _vm.TextoDaBusca = "vir";
        _relogio.Avancar(TimeSpan.FromMilliseconds(200));
        _vm.TextoDaBusca = "virt";
        _relogio.Avancar(TimeSpan.FromMilliseconds(200));
        Assert.Equal(0, _busca.Total);

        _relogio.Avancar(TimeSpan.FromMilliseconds(50));
        await _vm.AguardarBuscaAsync();

        var chamada = Assert.Single(_busca.Chamadas);
        Assert.Equal("virt", chamada.Texto);
        Assert.True(chamada.Prefixo);
        Assert.Equal(IBuscarNoLivro.LimiteDaListaDoLeitor, chamada.Limite);
        Assert.Equal(200, chamada.Limite);
        Assert.Equal(FaseDaBusca.ComResultados, _vm.FaseDaBusca);
        Assert.Equal("2", _vm.TextoDaContagemCurta);
        Assert.Equal("2 neste livro", _vm.TextoDaContagemLonga);
    }

    [Fact]
    public async Task Ultimo_termo_com_menos_de_3_letras_espera_o_Enter_e_nao_busca_sozinho()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(5);

        await DigitarEBuscarAsync("vi");

        Assert.Equal(0, _busca.Total);
        Assert.Equal(FaseDaBusca.Aguardando, _vm.FaseDaBusca);
        Assert.False(_vm.ResultadosDisponiveis);

        await _vm.ConfirmarBuscaAsync();

        Assert.Equal("vi", Assert.Single(_busca.Chamadas).Texto);
        Assert.Equal(FaseDaBusca.ComResultados, _vm.FaseDaBusca);
    }

    [Fact]
    public async Task Varias_palavras_buscam_ao_digitar_mesmo_com_o_ultimo_termo_curto()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(5);

        await DigitarEBuscarAsync("a virtude e");

        Assert.Equal(1, _busca.Total);
    }

    [Fact]
    public async Task Buscando_so_aparece_depois_de_300_ms_e_some_ao_chegar_o_resultado()
    {
        await AbrirAsync();

        _vm.TextoDaBusca = "virtude";
        _relogio.Avancar(TimeSpan.FromMilliseconds(250));
        var chamada = await _busca.EsperarChamadaAsync(1);
        _relogio.Avancar(TimeSpan.FromMilliseconds(299));
        Assert.False(_vm.BuscaDemorando);
        Assert.Equal(string.Empty, _vm.TextoDaContagemCurta);

        _relogio.Avancar(TimeSpan.FromMilliseconds(1));
        Assert.True(_vm.BuscaDemorando);
        Assert.Equal("Buscando…", _vm.TextoDaContagemCurta);
        Assert.Equal(TomDaContagem.Suave, _vm.TomDaContagem);
        Assert.False(_vm.SetasVisiveis);

        chamada.Resposta.SetResult(ResultadosDeBusca.Com(3, 4, 4));
        await _vm.AguardarBuscaAsync();

        Assert.False(_vm.BuscaDemorando);
        Assert.Equal("3", _vm.TextoDaContagemCurta);
    }

    [Fact]
    public async Task Resposta_rapida_nunca_mostra_Buscando()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(3);

        await DigitarEBuscarAsync("virtude");
        _relogio.Avancar(TimeSpan.FromSeconds(1));

        Assert.False(_vm.BuscaDemorando);
    }

    [Fact]
    public async Task Digitar_cancela_a_busca_anterior_e_descarta_a_resposta_atrasada()
    {
        await AbrirAsync();

        _vm.TextoDaBusca = "virtude";
        _relogio.Avancar(TimeSpan.FromMilliseconds(250));
        var primeira = await _busca.EsperarChamadaAsync(1);

        _vm.TextoDaBusca = "virtudes";
        Assert.True(primeira.Token.IsCancellationRequested);
        _relogio.Avancar(TimeSpan.FromMilliseconds(250));
        var segunda = await _busca.EsperarChamadaAsync(2);
        segunda.Resposta.SetResult(ResultadosDeBusca.Com(8));
        await _vm.AguardarBuscaAsync();

        primeira.Resposta.SetResult(ResultadosDeBusca.Com(1, 2, 3, 4)); // chega tarde: nao pode sobrescrever
        await Task.Delay(50);

        Assert.Equal("1", _vm.TextoDaContagemCurta);
        Assert.Single(_vm.Resultados);
        Assert.Equal(8, _vm.Resultados[0].Pagina);
    }

    [Fact]
    public async Task Enter_vai_a_primeira_ocorrencia_a_partir_da_pagina_atual_e_anda_em_roda()
    {
        await AbrirAsync();
        _viewer.Mudou(50);
        await Task.Yield();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 60, 60, 200);
        await DigitarEBuscarAsync("virtude");
        Assert.Null(_vm.OrdemAtual);
        Assert.Equal("4", _vm.TextoDaContagemCurta);

        await _vm.ConfirmarBuscaAsync();
        Assert.Equal(2, _vm.OrdemAtual);
        Assert.Equal("2 de 4", _vm.TextoDaContagemCurta);
        Assert.Equal("2 de 4 neste livro", _vm.TextoDaContagemLonga);
        var (_, _, atual, _) = _viewer.OcorrenciasDefinidas[^1];
        Assert.Equal(new OcorrenciaAtual(60, 1), atual);

        await _vm.ProximaOcorrenciaAsync();
        Assert.Equal(3, _vm.OrdemAtual);
        await _vm.ProximaOcorrenciaAsync();
        Assert.Equal(4, _vm.OrdemAtual);
        await _vm.ProximaOcorrenciaAsync(); // depois da ultima: volta ao comeco
        Assert.Equal(1, _vm.OrdemAtual);
        Assert.Equal("1 de 4, página 10, voltou ao início do livro", _vm.AnuncioDaBusca);

        await _vm.OcorrenciaAnteriorAsync(); // antes da primeira: volta ao fim
        Assert.Equal(4, _vm.OrdemAtual);
        Assert.Equal(new OcorrenciaAtual(200, 1), _viewer.OcorrenciasDefinidas[^1].Atual);
        Assert.Single(_busca.Chamadas); // navegar nunca busca de novo
        Assert.Equal(1, _vm.Resultados.Count(r => r.EhAtual));
        Assert.True(_vm.Resultados[3].EhAtual);
    }

    [Fact]
    public async Task Enter_duplo_com_a_busca_em_voo_anda_uma_vez_so_pela_lista_da_busca_que_valeu()
    {
        await AbrirAsync();
        _vm.TextoDaBusca = "virtude";

        var primeiro = _vm.ConfirmarBuscaAsync();
        var chamada1 = await _busca.EsperarChamadaAsync(1);
        var segundo = _vm.ConfirmarBuscaAsync(); // o segundo Enter refaz a busca e cancela a primeira
        var chamada2 = await _busca.EsperarChamadaAsync(2);
        Assert.True(chamada1.Token.IsCancellationRequested);

        chamada2.Resposta.SetResult(ResultadosDeBusca.Com(10, 60));
        await segundo;
        chamada1.Resposta.SetResult(ResultadosDeBusca.Com(1, 2, 3, 4)); // a velha chega tarde
        await primeiro;

        Assert.Equal(2, _busca.Total);
        Assert.Equal(1, _vm.OrdemAtual);
        Assert.Equal(2, _vm.Resultados.Count);
        var comAtual = _viewer.OcorrenciasDefinidas.Where(d => d.Atual is not null).ToList();
        Assert.Single(comAtual); // so um passo foi dado, e na lista da busca 2
        Assert.Equal(new OcorrenciaAtual(10, 1), comAtual[0].Atual);
    }

    [Fact]
    public async Task Enter_com_a_busca_em_voo_e_uma_nova_busca_depois_nao_anda_pela_lista_nenhuma()
    {
        await AbrirAsync();
        _vm.TextoDaBusca = "virtude";
        var enter = _vm.ConfirmarBuscaAsync();
        var chamada1 = await _busca.EsperarChamadaAsync(1);

        _vm.TextoDaBusca = "virtudes"; // digitou mais: o Enter da busca velha perde o sentido
        Assert.True(chamada1.Token.IsCancellationRequested);
        _relogio.Avancar(TimeSpan.FromMilliseconds(250));
        var chamada2 = await _busca.EsperarChamadaAsync(2);
        chamada2.Resposta.SetResult(ResultadosDeBusca.Com(8, 9));
        await _vm.AguardarBuscaAsync();
        chamada1.Resposta.SetResult(ResultadosDeBusca.Com(1, 2, 3, 4));
        await enter;

        Assert.Equal(FaseDaBusca.ComResultados, _vm.FaseDaBusca);
        Assert.Equal(2, _vm.Resultados.Count);
        Assert.Null(_vm.OrdemAtual);
        Assert.DoesNotContain(_viewer.OcorrenciasDefinidas, d => d.Atual is not null);
    }

    [Fact]
    public async Task Enter_com_a_busca_cancelada_e_o_texto_mudado_nao_anda_pela_lista_velha()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 60);
        await DigitarEBuscarAsync("virtude");
        _busca.Resposta = null; // as proximas ficam em voo

        _vm.TextoDaBusca = "virtudes"; // a lista continua a velha (texto "virtude"), o campo ja e outro
        var enter = _vm.ConfirmarBuscaAsync();
        var chamada = await _busca.EsperarChamadaAsync(2);
        _vm.TextoDaBusca = "virtudes e"; // cancela a busca do Enter
        chamada.Resposta.SetResult(ResultadosDeBusca.Com(30, 40));
        await enter;

        Assert.Null(_vm.OrdemAtual);
        Assert.DoesNotContain(_viewer.OcorrenciasDefinidas, d => d.Atual is not null);
    }

    [Fact]
    public async Task Trocar_de_livro_com_a_busca_do_Enter_em_voo_descarta_tudo_e_nao_anda()
    {
        await AbrirAsync();
        _vm.TextoDaBusca = "virtude";
        var enter = _vm.ConfirmarBuscaAsync();
        var chamada = await _busca.EsperarChamadaAsync(1);

        var outro = _abrir.Semear(titulo: "Outro");
        await _vm.AbrirAsync(outro.Id);
        chamada.Resposta.SetResult(ResultadosDeBusca.Com(10, 60)); // a resposta do livro anterior chega depois da troca
        await enter;

        Assert.True(chamada.Token.IsCancellationRequested);
        Assert.Equal(FaseDaBusca.Inativa, _vm.FaseDaBusca);
        Assert.Equal(string.Empty, _vm.TextoDaBusca);
        Assert.Empty(_vm.Resultados);
        Assert.Null(_vm.OrdemAtual);
        Assert.DoesNotContain(_viewer.OcorrenciasDefinidas, d => d.Atual is not null);
    }

    [Fact]
    public async Task Enter_sem_ocorrencia_depois_da_pagina_atual_volta_a_primeira()
    {
        await AbrirAsync();
        _viewer.Mudou(300);
        await Task.Yield();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 60);

        await DigitarEBuscarAsync("virtude");
        await _vm.ConfirmarBuscaAsync();

        Assert.Equal(1, _vm.OrdemAtual);
    }

    [Fact]
    public async Task Ir_para_um_resultado_da_lista_torna_a_ocorrencia_atual()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 60, 90);
        await DigitarEBuscarAsync("virtude");

        await _vm.IrParaResultadoCommand.ExecuteAsync(_vm.Resultados[2]);

        Assert.Equal(3, _vm.OrdemAtual);
        Assert.Equal("3 de 3", _vm.TextoDaContagemCurta);
        Assert.True(_vm.Resultados[2].EhAtual);
        Assert.Equal(new OcorrenciaAtual(90, 1), _viewer.OcorrenciasDefinidas[^1].Atual);
    }

    [Fact]
    public async Task Esc_tem_dois_niveis_o_primeiro_limpa_a_busca_o_seguinte_volta_a_Estante()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 60);
        await DigitarEBuscarAsync("virtude");
        await _vm.ConfirmarBuscaAsync();
        var antes = _viewer.OcorrenciasLimpas;

        _viewer.Atalho("Escape");
        await Task.Delay(50);

        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        Assert.Equal(string.Empty, _vm.TextoDaBusca);
        Assert.Equal(FaseDaBusca.Inativa, _vm.FaseDaBusca);
        Assert.Empty(_vm.Resultados);
        Assert.Empty(_vm.Regua.TiquesDaBusca);
        Assert.False(_vm.ResultadosDisponiveis);
        Assert.True(_viewer.OcorrenciasLimpas > antes);

        _viewer.Atalho("Escape");
        await Task.Delay(100);

        Assert.NotEqual(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    [Fact]
    public async Task Apagar_o_texto_faz_o_mesmo_que_o_primeiro_Esc()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 60);
        await DigitarEBuscarAsync("virtude");

        _vm.TextoDaBusca = string.Empty;

        Assert.Equal(FaseDaBusca.Inativa, _vm.FaseDaBusca);
        Assert.Empty(_vm.Resultados);
        Assert.Equal(string.Empty, _vm.TextoDaContagemCurta);
        Assert.False(_vm.BuscaAtiva);
    }

    [Fact]
    public async Task Trocar_de_livro_descarta_a_busca()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 60);
        await DigitarEBuscarAsync("virtude");
        Assert.Equal(FaseDaBusca.ComResultados, _vm.FaseDaBusca);

        var outro = _abrir.Semear(titulo: "Outro");
        await _vm.AbrirAsync(outro.Id);

        Assert.Equal(string.Empty, _vm.TextoDaBusca);
        Assert.Equal(FaseDaBusca.Inativa, _vm.FaseDaBusca);
        Assert.Empty(_vm.Resultados);
        Assert.False(_vm.CampoDeBuscaSomenteLeitura);
    }

    [Fact]
    public async Task Os_tiques_da_regua_vem_de_OcorrenciasPorPagina_do_livro_inteiro_mesmo_com_a_lista_cortada()
    {
        await AbrirAsync();
        var truncado = ResultadosDeBusca.Truncado(total: 14922, paginas: 338);
        var porPagina = new List<ContagemDaPagina> { new(10, 5), new(100, 4), new(340, 1) };
        _busca.Resposta = _ => ResultadoBusca.Com(truncado.Ocorrencias, 14922, 3, false, ["virtude"], porPagina, true);

        await DigitarEBuscarAsync("virtude");

        Assert.Equal(3, _vm.Regua.TiquesDaBusca.Count);
        Assert.True(_vm.Regua.TiquesDaBusca[0] < _vm.Regua.TiquesDaBusca[1]);
        Assert.Equal(200, _vm.Resultados.Count);
        Assert.Equal("Mostrando as primeiras 200 de 14.922 ocorrências (em 3 páginas).", _vm.LinhaDoTopoTruncada);
        Assert.Equal("14.922", _vm.TextoDaContagemCurta);
        Assert.Equal("14.922", _vm.TextoDaContagemLonga); // N >= 1.000: sem "neste livro"
    }

    [Fact]
    public async Task Lista_truncada_da_a_volta_na_lista_listada_e_anuncia_o_fim()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Truncado(14922, 338);
        await DigitarEBuscarAsync("virtude");
        await _vm.IrParaResultadoCommand.ExecuteAsync(_vm.Resultados[199]);

        await _vm.ProximaOcorrenciaAsync();

        Assert.Equal(1, _vm.OrdemAtual);
        Assert.Equal("Fim da lista; voltou à primeira", _vm.AnuncioDaBusca);
        Assert.Equal("Fim da lista: as primeiras 200 ocorrências, até a p. 200. As setas andam só por elas; daqui, Enter volta à primeira.", _vm.FimDaListaTruncada);
        Assert.Equal("Para chegar às outras, acrescente uma palavra que esteja na mesma página ou busque uma expressão entre aspas.", _vm.ApoioDoFimDaListaTruncada);
    }

    [Fact]
    public async Task Sem_resultado_tem_dica_pela_forma_da_consulta()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadoBusca.Com([], 0, 0, false, ["virtudes"], [], true);

        await DigitarEBuscarAsync("virtudes");
        Assert.Equal(FaseDaBusca.SemResultado, _vm.FaseDaBusca);
        Assert.Equal("Nenhuma ocorrência", _vm.TextoDaContagemCurta);
        Assert.Equal("Nenhuma ocorrência de “virtudes” neste livro.", _vm.FraseDoSemResultado);
        Assert.Equal("A busca ignora acentos e maiúsculas e aceita o começo da palavra, mas não o fim: tente uma parte menor, como “virtu”.", _vm.DicaDoSemResultado);
        Assert.False(_vm.SetasVisiveis);
        Assert.True(_vm.ResultadosDisponiveis);

        _busca.Resposta = _ => ResultadoBusca.Com([], 0, 0, false, ["a", "virtude"], [], true);
        await DigitarEBuscarAsync("a virtude e");
        Assert.Equal("Todas as palavras precisam estar na mesma página. Tente com menos palavras.", _vm.DicaDoSemResultado);

        _busca.Resposta = _ => ResultadoBusca.Com([], 0, 0, false, ["a", "virtude"], [], false);
        await DigitarEBuscarAsync("\"a virtude\"");
        Assert.Equal("Entre aspas, as palavras precisam estar juntas e nessa ordem. Tente sem as aspas.", _vm.DicaDoSemResultado);
    }

    [Fact]
    public async Task Consulta_vazia_mostra_o_texto_do_desenho()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadoBusca.Vazia(consultaTruncada: false);

        await DigitarEBuscarAsync("?!?");

        Assert.Equal(FaseDaBusca.ConsultaVazia, _vm.FaseDaBusca);
        Assert.Equal("Sinais e pontuação não entram na busca. Digite uma palavra.", _vm.TextoDaConsultaVazia);
        Assert.Equal(string.Empty, _vm.TextoDaContagemCurta);
    }

    [Fact]
    public async Task Consulta_truncada_avisa_na_aba_Resultados()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadoBusca.Com([ResultadosDeBusca.Ocorrencia(1, 4)], 1, 1, consultaTruncada: true, ["virtude"], [new ContagemDaPagina(4, 1)], true);

        await DigitarEBuscarAsync("virtude virtude virtude");

        Assert.Equal("O texto era longo: a busca usou só o começo dele (até 12 palavras ou 200 letras).", _vm.LinhaDaConsultaTruncada);
    }

    [Fact]
    public async Task Parcial_so_aparece_depois_de_uma_busca_concluida()
    {
        await AbrirAsync();
        var texto = new TextoDoLivro(SituacaoTexto.Parcial, 340, 322, 18);
        _busca.Resposta = _ => ResultadoBusca.Com([ResultadosDeBusca.Ocorrencia(1, 4)], 1, 1, false, ["virtude"], [new ContagemDaPagina(4, 1)], true, texto);
        Assert.Null(_vm.LinhaDePaginasSemTexto);

        await DigitarEBuscarAsync("virtude");

        Assert.Equal("18 das 340 páginas deste livro não têm texto; nelas a busca não encontra nada.", _vm.LinhaDePaginasSemTexto);
    }

    [Fact]
    public async Task Ocorrencia_nao_achada_pelo_viewer_mantem_a_contagem_e_mostra_o_aviso()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 60, 90);
        await DigitarEBuscarAsync("virtude");
        await _vm.ConfirmarBuscaAsync();
        var contagem = _vm.TextoDaContagemCurta;
        Assert.Null(_vm.AvisoDaBusca);

        _viewer.DispararOcorrenciaMarcada(new OcorrenciaMarcada(10, 1, Achada: false) { Id = Id(_viewer) });

        Assert.True(_vm.Resultados[0].NaoMostradaNaPagina);
        Assert.Equal(contagem, _vm.TextoDaContagemCurta);
        Assert.Equal(3, _vm.Resultados.Count);
        var aviso = _vm.AvisoDaBusca!;
        Assert.True(aviso.Neutro);
        Assert.Equal("Ocorrência 1 na p. 10.", aviso.OQueHouve);
        Assert.Equal("Ela está nesta página, mas não deu para mostrar onde (a palavra pode estar partida no fim de uma linha).", aviso.Consequencia);

        _vm.DispensarAvisoDaBuscaCommand.Execute(null);
        Assert.Null(_vm.AvisoDaBusca);

        await _vm.ProximaOcorrenciaAsync(); // outra ocorrencia: o aviso da anterior some
        Assert.False(_vm.Resultados[0].NaoMostradaNaPagina);
    }

    [Fact]
    public async Task Ocorrencia_achada_nao_gera_aviso_e_evento_de_outra_ocorrencia_e_ignorado()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 60);
        await DigitarEBuscarAsync("virtude");
        await _vm.ConfirmarBuscaAsync();

        _viewer.DispararOcorrenciaMarcada(new OcorrenciaMarcada(10, 1, Achada: true) { Id = Id(_viewer) });
        _viewer.DispararOcorrenciaMarcada(new OcorrenciaMarcada(60, 1, Achada: false) { Id = Id(_viewer) });

        Assert.Null(_vm.AvisoDaBusca);
    }

    [Fact]
    public async Task Evento_atrasado_de_outra_busca_com_a_mesma_pagina_e_ordem_nao_marca_a_ocorrencia_nova()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 60);
        await DigitarEBuscarAsync("virtude");
        await _vm.ConfirmarBuscaAsync();
        var idVelho = Id(_viewer);

        await DigitarEBuscarAsync("virtudes"); // outra busca; a lista nova tambem tem a pagina 10, ordem 1
        await _vm.ConfirmarBuscaAsync();
        var idNovo = Id(_viewer);
        Assert.NotEqual(idVelho, idNovo);

        _viewer.DispararOcorrenciaMarcada(new OcorrenciaMarcada(10, 1, Achada: false) { Id = idVelho }); // atrasado, da busca velha
        _viewer.DispararOcorrenciaMarcada(new OcorrenciaMarcada(10, 1, Achada: false)); // sem id: nao e resposta a comando nosso
        Assert.Null(_vm.AvisoDaBusca);
        Assert.False(_vm.Resultados[0].NaoMostradaNaPagina);

        _viewer.DispararOcorrenciaMarcada(new OcorrenciaMarcada(10, 1, Achada: false) { Id = idNovo });
        Assert.True(_vm.Resultados[0].NaoMostradaNaPagina);
    }

    [Fact]
    public async Task Evento_atrasado_da_ocorrencia_anterior_nao_marca_a_atual()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(10, 10);
        await DigitarEBuscarAsync("virtude");
        await _vm.ConfirmarBuscaAsync();
        var idDaPrimeira = Id(_viewer);
        await _vm.ProximaOcorrenciaAsync();

        _viewer.DispararOcorrenciaMarcada(new OcorrenciaMarcada(10, 1, Achada: false) { Id = idDaPrimeira });

        Assert.Null(_vm.AvisoDaBusca);
        Assert.All(_vm.Resultados, r => Assert.False(r.NaoMostradaNaPagina));
    }

    // ---------- frase e anuncio do sem resultado (R4) ----------

    [Fact]
    public async Task A_frase_e_o_anuncio_do_sem_resultado_cortam_o_texto_no_limite_do_construtor_de_consulta()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadoBusca.Com([], 0, 0, false, ["a"], [], true);
        var colagem = new string('a', 1_000_000); // 1 MB colado no campo

        await DigitarEBuscarAsync(colagem);

        Assert.Equal(FaseDaBusca.SemResultado, _vm.FaseDaBusca);
        var esperado = new string('a', IConstrutorDeConsultaFts.TamanhoMaximoDoTexto);
        Assert.Equal(200, IConstrutorDeConsultaFts.TamanhoMaximoDoTexto);
        Assert.Equal($"Nenhuma ocorrência de “{esperado}” neste livro.", _vm.FraseDoSemResultado);
        _relogio.Avancar(TimeSpan.FromMilliseconds(450));
        Assert.Equal($"Nenhuma ocorrência de {esperado} neste livro", _vm.AnuncioDaBusca);
    }

    [Fact]
    public async Task A_frase_do_sem_resultado_nao_acompanha_o_campo_enquanto_a_busca_nova_nao_chega()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadoBusca.Com([], 0, 0, false, ["virtudes"], [], true);
        await DigitarEBuscarAsync("virtudes");
        Assert.Equal("Nenhuma ocorrência de “virtudes” neste livro.", _vm.FraseDoSemResultado);

        _vm.TextoDaBusca = "  outra coisa bem diferente "; // ainda nao buscou (atraso): o resultado na tela e o de "virtudes"

        Assert.Equal(FaseDaBusca.SemResultado, _vm.FaseDaBusca);
        Assert.Equal("Nenhuma ocorrência de “virtudes” neste livro.", _vm.FraseDoSemResultado);
    }

    [Fact]
    public async Task O_corte_da_frase_do_sem_resultado_nao_parte_um_par_substituto_e_tira_os_espacos_das_pontas()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadoBusca.Com([], 0, 0, false, ["a"], [], true);

        await DigitarEBuscarAsync("   " + new string('a', 199) + "😀zzz");

        Assert.Equal($"Nenhuma ocorrência de “{new string('a', 199)}” neste livro.", _vm.FraseDoSemResultado);
    }

    [Theory]
    [InlineData(CausaDoIndice.ExtratorCaiu, "A leitura do texto parou no meio, mais de uma vez.")]
    [InlineData(CausaDoIndice.PaginasComErro, "Nenhuma página deixou o texto ser lido.")]
    [InlineData(CausaDoIndice.PdfComSenha, "O PDF passou a pedir senha.")]
    [InlineData(CausaDoIndice.PdfDanificado, "Uma parte do arquivo está danificada: as páginas abrem, mas o texto delas não pôde ser lido.")]
    [InlineData(CausaDoIndice.NaoEPdf, "O arquivo não é mais um PDF.")]
    [InlineData(CausaDoIndice.PdfVazio, "O arquivo do PDF está vazio.")]
    [InlineData(CausaDoIndice.Inesperada, "Um erro inesperado parou a leitura do texto.")]
    public async Task Livro_com_falha_de_leitura_mostra_a_frase_exata_da_causa_na_dica(CausaDoIndice causa, string frase)
    {
        _busca.CausaDaFalha = _ => causa;

        await AbrirAsync(SituacaoTexto.ExtracaoFalhou);
        await Esperar(() => _vm.CausaDoIndiceDaBusca == causa);
        Assert.Equal(0, _busca.Total); // a causa vem de uma leitura propria da linha do indice, nunca de uma busca ('a')
        Assert.Single(_busca.LeiturasDaCausa);

        Assert.Equal(MotivoSemBusca.FalhouAoPreparar, _vm.MotivoSemBusca);
        Assert.Equal("Sem busca: não deu para preparar", _vm.TextoDoCampoDeBusca);
        Assert.Equal(["Não deu para preparar a busca deste livro.", frase, "Dá para ler, marcar e anotar.", "Se tiver outra cópia do PDF, importe-a: ela entra como um livro novo.", "O ALEXANDRIA tenta de novo uma vez, na próxima vez que abrir."],
            _vm.DicaDoCampoDesabilitado.SelectMany(p => new[] { p.Destaque, p.Apoio }).Where(t => t.Length > 0));
        Assert.Equal("Buscar neste livro, indisponível", _vm.NomeDoCampoDeBusca);
    }

    [Fact]
    public async Task Livro_nao_indexado_e_digitalizado_desabilitam_o_campo_com_os_textos_do_desenho()
    {
        await AbrirAsync(SituacaoTexto.NaoIndexado);
        Assert.Equal("Busca ainda não preparada", _vm.TextoDoCampoDeBusca);
        Assert.Equal("A busca deste livro ainda não foi preparada.", _vm.DicaDoCampoDesabilitado[0].Destaque);
        Assert.Equal(["A busca deste livro ainda não foi preparada.", "Dá para ler, marcar, destacar e anotar.", "A leitura do texto acontece sozinha, em segundo plano; a busca aparece aqui quando ela terminar."],
            _vm.DicaDoCampoDesabilitado.SelectMany(p => new[] { p.Destaque, p.Apoio }).Where(t => t.Length > 0));
        Assert.True(_vm.CampoDeBuscaSomenteLeitura);

        _vm.TextoDaBusca = "virtude";
        _relogio.Avancar(TimeSpan.FromMilliseconds(250));
        Assert.Equal(0, _busca.Total); // desabilitado: nunca busca

        var digitalizado = _abrir.Semear(situacao: SituacaoTexto.SemCamadaDeTexto);
        await _vm.AbrirAsync(digitalizado.Id);
        Assert.Equal("Sem busca: PDF digitalizado", _vm.TextoDoCampoDeBusca);
        Assert.Equal("PDF digitalizado: as páginas são imagens, não há texto para buscar.", _vm.DicaDoCampoDesabilitado[0].Destaque);
    }

    [Fact]
    public async Task Banco_indisponivel_mostra_Falhou_anuncia_e_o_Enter_tenta_de_novo()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadoBusca.Indisponivel(false);
        await DigitarEBuscarAsync("virtude");

        Assert.Equal(FaseDaBusca.BancoIndisponivel, _vm.FaseDaBusca);
        Assert.Equal("Falhou", _vm.TextoDaContagemCurta);
        Assert.Equal(TomDaContagem.Erro, _vm.TomDaContagem);
        Assert.Equal("Não deu para buscar agora", _vm.AnuncioUrgenteDaBusca);
        Assert.True(_vm.MostrarBancoIndisponivel);
        Assert.Equal("Não deu para buscar agora.", _vm.AvisoDaBusca!.OQueHouve);
        Assert.False(_vm.AvisoDaBusca.Neutro);
        Assert.Equal("Resultados", _vm.RotuloDaAbaDeResultados);

        _busca.Resposta = _ => ResultadosDeBusca.Com(4);
        await _vm.TentarBuscarDeNovoCommand.ExecuteAsync(null);

        Assert.Equal(2, _busca.Total);
        Assert.Equal(FaseDaBusca.ComResultados, _vm.FaseDaBusca);
    }

    [Fact]
    public async Task Livro_nao_encontrado_leva_a_tela_de_erro_aprovada()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadoBusca.SemBusca(CausaSemBusca.LivroNaoEncontrado, CausaDoIndice.Nenhuma, false);

        await DigitarEBuscarAsync("virtude");

        Assert.Equal(EstadoDoLeitor.Erro, _vm.Estado);
        Assert.Equal(string.Empty, _vm.TextoDaBusca);
    }

    [Fact]
    public async Task Resumo_so_e_anunciado_700_ms_depois_da_ultima_tecla_e_uma_vez_por_busca()
    {
        await AbrirAsync();
        _busca.Resposta = _ => ResultadosDeBusca.Com(4, 4, 9);

        await DigitarEBuscarAsync("virtude");
        Assert.Null(_vm.AnuncioDaBusca);
        _relogio.Avancar(TimeSpan.FromMilliseconds(450));

        Assert.Equal("3 ocorrências em 2 páginas", _vm.AnuncioDaBusca);
    }

    [Fact]
    public async Task Ctrl_F_pede_o_foco_no_campo_so_com_o_livro_a_vista()
    {
        var pedidos = 0;
        _vm.BuscaSolicitada += (_, _) => pedidos++;
        await AbrirAsync();

        _viewer.Atalho("Ctrl+F");
        await Task.Delay(50);

        Assert.Equal(1, pedidos);
    }

    [Fact]
    public async Task Resultados_chegam_sem_abrir_nada_e_avisam_a_tela()
    {
        await AbrirAsync();
        var chegou = 0;
        _vm.ResultadosChegaram += (_, _) => chegou++;
        _busca.Resposta = _ => ResultadosDeBusca.Com(4);

        await DigitarEBuscarAsync("virtude");

        Assert.Equal(1, chegou);
        Assert.Equal("Resultados 1", _vm.RotuloDaAbaDeResultados);
        Assert.Equal("1 ocorrência em 1 página. Enter leva à primeira a partir desta página.", _vm.LinhaAntesDoEnter);
    }

    // ---------- atualizacao ao vivo (E5-5, A-07) ----------

    private static SituacaoDoTextoDoLivro Pronto => new(SituacaoTexto.Ok, CausaDoIndice.Nenhuma);

    [Fact]
    public async Task Livro_nao_preparado_ganha_a_busca_quando_a_reindexacao_termina_ESTE_livro()
    {
        var id = await AbrirAsync(SituacaoTexto.NaoIndexado);
        var outro = LivroId.Novo(DateTimeOffset.UtcNow);
        var pagina = _vm.PaginaAtual;
        var operacoesDoViewer = _viewer.OperacoesDeDestaque.Count;
        Assert.Equal(1, _reindexacao.Assinantes);
        _busca.SituacaoDoTexto = _ => Pronto;
        var mudancas = new List<string?>();
        _vm.PropertyChanged += (_, e) => mudancas.Add(e.PropertyName);

        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, id);
        Assert.Empty(_busca.LeiturasDaSituacao); // ainda refazendo: nada a reler
        Assert.True(_vm.CampoDeBuscaSomenteLeitura);

        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, outro, feitos: 1);
        await Esperar(() => _vm.MotivoSemBusca == MotivoSemBusca.Nenhum);

        Assert.Equal([id], _busca.LeiturasDaSituacao);
        Assert.Equal(0, _busca.Total); // releitura barata da linha do indice, nunca uma busca-sonda
        Assert.False(_vm.CampoDeBuscaSomenteLeitura);
        Assert.Equal("Buscar neste livro", _vm.TextoDoCampoDeBusca);
        Assert.Equal("Buscar neste livro", _vm.NomeDoCampoDeBusca);
        Assert.Equal("Enter: próxima. Shift+Enter: anterior. Esc: limpar", _vm.AjudaDoCampoDeBusca);
        Assert.Contains(nameof(LeitorViewModel.CampoDeBuscaSomenteLeitura), mudancas);
        Assert.Null(_vm.AnuncioDaBusca); // o desenho aprovado nao define anuncio para "a busca ficou pronta": silencioso
        Assert.Null(_vm.AnuncioUrgenteDaBusca);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        Assert.Equal(pagina, _vm.PaginaAtual);
        Assert.Equal(operacoesDoViewer, _viewer.OperacoesDeDestaque.Count);
        Assert.Equal(0, _reindexacao.Assinantes); // acabou de ganhar a busca: nada mais a ouvir

        _busca.Resposta = _ => ResultadosDeBusca.Com(3);
        await DigitarEBuscarAsync("virtude");
        Assert.Equal(FaseDaBusca.ComResultados, _vm.FaseDaBusca);
    }

    [Fact]
    public async Task Livro_cuja_leitura_falhou_ganha_a_busca_se_a_nova_tentativa_der_certo()
    {
        _busca.CausaDaFalha = _ => CausaDoIndice.ExtratorCaiu;
        var id = await AbrirAsync(SituacaoTexto.ExtracaoFalhou);
        await Esperar(() => _vm.CausaDoIndiceDaBusca == CausaDoIndice.ExtratorCaiu);
        _busca.SituacaoDoTexto = _ => Pronto;

        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, id);
        _reindexacao.Emitir(FaseDaReindexacao.Concluida, null, feitos: 1, total: 1);
        await Esperar(() => _vm.MotivoSemBusca == MotivoSemBusca.Nenhum);

        Assert.False(_vm.CampoDeBuscaSomenteLeitura);
        Assert.Equal(CausaDoIndice.Nenhuma, _vm.CausaDoIndiceDaBusca);
        Assert.Equal(0, _reindexacao.Assinantes);
    }

    [Fact]
    public async Task Nao_preparado_que_falha_na_nova_leitura_troca_para_nao_deu_para_preparar_com_a_causa()
    {
        var id = await AbrirAsync(SituacaoTexto.NaoIndexado);
        _busca.SituacaoDoTexto = _ => new(SituacaoTexto.ExtracaoFalhou, CausaDoIndice.PdfComSenha);

        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, id);
        _reindexacao.Emitir(FaseDaReindexacao.Concluida, null, feitos: 1, total: 1);
        await Esperar(() => _vm.MotivoSemBusca == MotivoSemBusca.FalhouAoPreparar);

        Assert.Equal(CausaDoIndice.PdfComSenha, _vm.CausaDoIndiceDaBusca);
        Assert.Equal("Sem busca: não deu para preparar", _vm.TextoDoCampoDeBusca);
        Assert.Contains("O PDF passou a pedir senha.", _vm.DicaDoCampoDesabilitado.Select(p => p.Apoio));
        Assert.True(_vm.CampoDeBuscaSomenteLeitura);
        Assert.Equal(0, _reindexacao.Assinantes); // a fila acabou: uma tentativa por abertura
    }

    [Fact]
    public async Task Nao_preparado_que_virou_digitalizado_mostra_a_dica_do_digitalizado()
    {
        var id = await AbrirAsync(SituacaoTexto.NaoIndexado);
        _busca.SituacaoDoTexto = _ => new(SituacaoTexto.SemCamadaDeTexto, CausaDoIndice.Nenhuma);

        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, id);
        _reindexacao.Emitir(FaseDaReindexacao.Procurando);
        await Esperar(() => _vm.MotivoSemBusca == MotivoSemBusca.Digitalizado);

        Assert.Equal("Sem busca: PDF digitalizado", _vm.TextoDoCampoDeBusca);
        Assert.Equal(0, _reindexacao.Assinantes);
    }

    [Fact]
    public async Task Relatos_de_outros_livros_ou_da_busca_pela_fila_nao_releem_nada()
    {
        await AbrirAsync(SituacaoTexto.NaoIndexado);
        var outro = LivroId.Novo(DateTimeOffset.UtcNow);
        _busca.SituacaoDoTexto = _ => Pronto;

        _reindexacao.Emitir(FaseDaReindexacao.Procurando);
        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, outro);
        _reindexacao.Emitir(FaseDaReindexacao.EsperandoOBackup);
        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, LivroId.Novo(DateTimeOffset.UtcNow), feitos: 1);
        await Task.Delay(50);

        Assert.Empty(_busca.LeiturasDaSituacao);
        Assert.Equal(MotivoSemBusca.NaoPreparada, _vm.MotivoSemBusca);
        Assert.Equal(1, _reindexacao.Assinantes);
    }

    [Fact]
    public async Task Fim_da_fila_sem_ter_visto_o_livro_le_uma_vez_e_nao_muda_se_o_estado_e_o_mesmo()
    {
        await AbrirAsync(SituacaoTexto.NaoIndexado);
        _busca.SituacaoDoTexto = _ => new(SituacaoTexto.NaoIndexado, CausaDoIndice.Nenhuma); // pulado: PDF ausente, por exemplo

        _reindexacao.Emitir(FaseDaReindexacao.Concluida, null, feitos: 3, total: 3);
        await Esperar(() => _busca.LeiturasDaSituacao.Count == 1);
        await Task.Delay(20);

        Assert.Equal(MotivoSemBusca.NaoPreparada, _vm.MotivoSemBusca);
        Assert.Equal(0, _reindexacao.Assinantes);
    }

    [Fact]
    public async Task Livro_ja_em_andamento_na_fila_ao_abrir_tambem_e_reconhecido()
    {
        var livro = _abrir.Semear(situacao: SituacaoTexto.NaoIndexado);
        _reindexacao.Ultimo = new ProgressoDaReindexacao(FaseDaReindexacao.Reindexando, 2, 0, livro.Id, 4, 90);
        await _vm.AbrirAsync(livro.Id);
        _busca.SituacaoDoTexto = _ => Pronto;

        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, LivroId.Novo(DateTimeOffset.UtcNow), feitos: 1);
        await Esperar(() => _vm.MotivoSemBusca == MotivoSemBusca.Nenhum);
    }

    [Theory]
    [InlineData(SituacaoTexto.Ok)]
    [InlineData(SituacaoTexto.Parcial)]
    [InlineData(SituacaoTexto.SemCamadaDeTexto)]
    public async Task Livro_que_nao_espera_a_reindexacao_nem_assina(SituacaoTexto situacao)
    {
        await AbrirAsync(situacao);

        Assert.Equal(0, _reindexacao.Assinantes);
    }

    [Fact]
    public async Task Trocar_de_livro_voltar_e_descartar_o_leitor_desassinam_sem_vazar()
    {
        var primeiro = await AbrirAsync(SituacaoTexto.NaoIndexado);
        Assert.Equal(1, _reindexacao.Assinantes);

        await AbrirAsync(SituacaoTexto.Ok); // outro livro, com busca
        Assert.Equal(0, _reindexacao.Assinantes);
        _busca.SituacaoDoTexto = _ => new(SituacaoTexto.NaoIndexado, CausaDoIndice.Nenhuma);
        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, primeiro);
        _reindexacao.Emitir(FaseDaReindexacao.Concluida);
        await Task.Delay(30);
        Assert.Empty(_busca.LeiturasDaSituacao);
        Assert.Equal(MotivoSemBusca.Nenhum, _vm.MotivoSemBusca); // o livro novo nao foi tocado pelo relato do antigo

        await AbrirAsync(SituacaoTexto.ExtracaoFalhou);
        Assert.Equal(1, _reindexacao.Assinantes);
        await _vm.VoltarAsync();
        Assert.Equal(0, _reindexacao.Assinantes);

        await AbrirAsync(SituacaoTexto.NaoIndexado);
        Assert.Equal(1, _reindexacao.Assinantes);
        await _vm.DisposeAsync();
        Assert.Equal(0, _reindexacao.Assinantes);
    }

    [Fact]
    public async Task Erro_ao_abrir_o_livro_nao_deixa_assinatura_pendurada()
    {
        var livro = _abrir.Semear(situacao: SituacaoTexto.NaoIndexado);
        _viewer.AoAbrir = (_, _) => Task.FromResult(Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerCaiu)));
        await _vm.AbrirAsync(livro.Id);
        Assert.Equal(EstadoDoLeitor.Erro, _vm.Estado);
        Assert.Equal(0, _reindexacao.Assinantes);

        _busca.SituacaoDoTexto = _ => Pronto;
        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, livro.Id);
        _reindexacao.Emitir(FaseDaReindexacao.Concluida);
        await Task.Delay(30);
        Assert.Empty(_busca.LeiturasDaSituacao); // fora do estado Lendo nunca se mexe no campo
    }

    [Fact]
    public async Task O_relato_da_fila_volta_para_a_thread_da_interface_antes_de_mexer_no_estado()
    {
        var ui = new DespachanteEnfileirado();
        var vm = CriarVm(ui);
        var livro = _abrir.Semear(situacao: SituacaoTexto.NaoIndexado);
        await vm.AbrirAsync(livro.Id);
        _busca.SituacaoDoTexto = _ => Pronto;

        await Task.Run(() =>
        {
            _reindexacao.Emitir(FaseDaReindexacao.Reindexando, livro.Id); // a fila relata de outra thread
            _reindexacao.Emitir(FaseDaReindexacao.Concluida);
        });
        await Task.Delay(30);
        Assert.Equal(MotivoSemBusca.NaoPreparada, vm.MotivoSemBusca); // nada mudou fora da thread da interface
        Assert.Empty(_busca.LeiturasDaSituacao);

        ui.ExecutarOsPostados();
        await Esperar(() => vm.MotivoSemBusca == MotivoSemBusca.Nenhum);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Servico_que_relata_sem_livro_aberto_ou_depois_do_descarte_e_ignorado()
    {
        var id = await AbrirAsync(SituacaoTexto.NaoIndexado);
        await _vm.VoltarAsync();
        _busca.SituacaoDoTexto = _ => Pronto;

        _reindexacao.Emitir(FaseDaReindexacao.Reindexando, id);
        _reindexacao.Emitir(FaseDaReindexacao.Concluida);
        await Task.Delay(30);

        Assert.Empty(_busca.LeiturasDaSituacao);
        Assert.Equal(MotivoSemBusca.Nenhum, _vm.MotivoSemBusca);
    }

    private sealed class DespachanteEnfileirado : IDespachanteDaUi
    {
        private readonly Queue<Action> _fila = new();

        public void Postar(Action acao)
        {
            lock (_fila)
            {
                _fila.Enqueue(acao);
            }
        }

        public Task<T> ExecutarAsync<T>(Func<Task<T>> funcao) => funcao();

        public void ExecutarOsPostados()
        {
            while (true)
            {
                Action acao;
                lock (_fila)
                {
                    if (_fila.Count == 0)
                    {
                        return;
                    }

                    acao = _fila.Dequeue();
                }

                acao();
            }
        }
    }

    private static async Task Esperar(Func<bool> condicao)
    {
        for (var i = 0; i < 300 && !condicao(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condicao());
    }
}
