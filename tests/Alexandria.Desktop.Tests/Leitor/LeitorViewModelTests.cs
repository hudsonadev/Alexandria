using System.ComponentModel;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// LeitorViewModel sem janela e sem WebView2 (E3-2): estados, debounce, ordem salvar-fechar-voltar, concorrencia e queda do viewer.
/// O tempo e do <see cref="RelogioManual"/>; nenhum teste espera de verdade alem do instante de uma continuacao em outra thread.
/// </summary>
public sealed class LeitorViewModelTests
{
    private readonly Registro _registro = new();
    private readonly RelogioManual _relogio = new();
    private readonly SalvarEmMemoria _salvar;
    private readonly MarcadoresEmMemoria _marcadores;
    private readonly AbrirEmMemoria _abrir;
    private readonly ShellFalso _shell;
    private readonly ViewerFalso _viewer;
    private readonly JanelaFalsa _janela;
    private readonly LeitorViewModel _vm;

    public LeitorViewModelTests()
    {
        _salvar = new SalvarEmMemoria(_registro);
        _marcadores = new MarcadoresEmMemoria(_registro);
        _abrir = new AbrirEmMemoria(_salvar, _marcadores);
        _shell = new ShellFalso(_registro);
        _viewer = new ViewerFalso(_registro);
        _janela = new JanelaFalsa(_registro, _viewer);
        _vm = Novo(_janela);
    }

    private LeitorViewModel Novo(IJanelaDoLeitor janela) =>
        new(_abrir, _salvar, _marcadores, _marcadores, janela, _shell, _relogio, NullLoggerFactory.Instance);

    private static async Task EsperarAsync(Func<bool> condicao, string motivo)
    {
        for (var i = 0; i < 500 && !condicao(); i++)
        {
            await Task.Delay(10); // so para a continuacao de um Task.Run terminar; o limite e folga contra travamento
        }

        Assert.True(condicao(), motivo);
    }

    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(750);

    // ---------- abrir ----------

    [Fact]
    public async Task Abrir_livro_novo_passa_por_Abrindo_e_chega_a_Lendo_na_primeira_pagina()
    {
        var livro = _abrir.Semear(totalPaginas: 340);
        var estados = new List<EstadoDoLeitor>();
        ((INotifyPropertyChanged)_vm).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LeitorViewModel.Estado))
            {
                estados.Add(_vm.Estado);
            }
        };

        await _vm.AbrirAsync(livro.Id);

        Assert.Equal([EstadoDoLeitor.Abrindo, EstadoDoLeitor.Lendo], estados);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        Assert.Equal("Meditações", _vm.Titulo);
        Assert.Equal("Marco Aurélio", _vm.Autor);
        Assert.Equal(340, _vm.TotalPaginas);
        Assert.Equal(1, _vm.PaginaAtual);
        Assert.Equal(livro.Id, _vm.LivroAtual);
        var pedido = Assert.Single(_viewer.Pedidos);
        Assert.Equal((livro.ArquivoRelativo, 1, 0d), (pedido.CaminhoRelativo, pedido.Pagina, pedido.Fracao));
        Assert.Equal(ZoomDoViewer.AjustarALargura, pedido.Zoom);
    }

    [Fact]
    public async Task O_leitor_e_mostrado_antes_do_livro_estar_pronto()
    {
        var livro = _abrir.Semear();

        await _vm.AbrirAsync(livro.Id);

        var linhas = _registro.Linhas;
        Assert.True(linhas.ToList().IndexOf("shell:leitor") < linhas.ToList().FindIndex(l => l.StartsWith("v1:abrir", StringComparison.Ordinal)));
        Assert.Equal(1, _shell.Leitores);
        Assert.Equal(0, _shell.Estantes);
    }

    [Fact]
    public async Task Abrir_livro_com_posicao_salva_pede_ao_viewer_pagina_fracao_e_zoom_e_diz_Abrindo_na_pagina()
    {
        var livro = _abrir.Semear();
        await _salvar.ExecutarAsync(livro.Id, new PontoDeLeitura(new NumeroPagina(112), 0.375, ModoZoom.ComFator(1.5)), CancellationToken.None);
        string? textoDuranteAAbertura = null;
        _viewer.AoAbrir = (_, _) =>
        {
            textoDuranteAAbertura = _vm.TextoDeAbertura;
            return Task.FromResult(Resultado<AberturaDoDocumento>.Ok(new AberturaDoDocumento(340)));
        };

        await _vm.AbrirAsync(livro.Id);

        Assert.Equal("Abrindo na p. 112", textoDuranteAAbertura);
        var pedido = Assert.Single(_viewer.Pedidos);
        Assert.Equal(112, pedido.Pagina);
        Assert.Equal(0.375, pedido.Fracao);
        Assert.Equal(ZoomDoViewer.ComFator(1.5), pedido.Zoom);
        Assert.Equal(112, _vm.PaginaAtual);
        Assert.Equal(ZoomDoViewer.ComFator(1.5), _vm.ZoomAtual);
    }

    [Fact]
    public async Task Abrir_registra_a_abertura_na_hora_para_o_Continuar_mesmo_sem_rolar()
    {
        var livro = _abrir.Semear();

        await _vm.AbrirAsync(livro.Id);

        var gravada = _salvar.Gravada(livro.Id);
        Assert.NotNull(gravada);
        Assert.Equal(1, gravada.Pagina.Valor);
        Assert.Single(_salvar.Chamadas);
    }

    [Fact]
    public async Task Abrir_de_novo_o_mesmo_livro_sem_rolar_nao_regrava_a_mesma_posicao_a_toa()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        await _vm.VoltarAsync();

        await _vm.AbrirAsync(livro.Id);

        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        Assert.Equal(2, _viewer.Pedidos.Count);
        Assert.Equal(1, _viewer.Pedidos[1].Pagina);
    }

    // ---------- posicao: debounce e coalescencia ----------

    [Fact]
    public async Task Posicoes_do_viewer_viram_uma_gravacao_so_depois_de_750_ms_quieto_e_a_tela_ve_a_pagina_na_hora()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        var gravacoesDaAbertura = _salvar.Chamadas.Count;

        _viewer.Mudou(10, 0.1);
        _relogio.Avancar(TimeSpan.FromMilliseconds(300));
        _viewer.Mudou(11, 0.2);
        _relogio.Avancar(TimeSpan.FromMilliseconds(300));
        _viewer.Mudou(12, 0.3, ZoomDoViewer.ComFator(2.0));

        Assert.Equal(12, _vm.PaginaAtual);
        Assert.Equal(ZoomDoViewer.ComFator(2.0), _vm.ZoomAtual);
        _relogio.Avancar(TimeSpan.FromMilliseconds(749));
        Assert.Equal(gravacoesDaAbertura, _salvar.Chamadas.Count);

        _relogio.Avancar(TimeSpan.FromMilliseconds(1));
        await EsperarAsync(() => _salvar.Chamadas.Count == gravacoesDaAbertura + 1, "o debounce nao gravou");
        var ultima = _salvar.Chamadas[^1];
        Assert.Equal((12, 0.3, 2.0), (ultima.Pagina.Valor, ultima.Fracao, ultima.Zoom.Fator));
    }

    [Fact]
    public async Task A_posicao_restaurada_confirmada_pelo_viewer_entra_no_mesmo_debounce()
    {
        var livro = _abrir.Semear();
        await _salvar.ExecutarAsync(livro.Id, new PontoDeLeitura(new NumeroPagina(50), 0.5, ModoZoom.Ajustar), CancellationToken.None);
        await _vm.AbrirAsync(livro.Id);
        var antes = _salvar.Chamadas.Count;

        _viewer.Restaurou(50, 0.49); // o viewer ajustou a fracao ao layout real

        _relogio.Avancar(Debounce);
        await EsperarAsync(() => _salvar.Chamadas.Count == antes + 1, "a posicao restaurada nao foi gravada");
        Assert.Equal(0.49, _salvar.Chamadas[^1].Fracao);
    }

    [Fact]
    public async Task Fracao_ou_pagina_invalidas_vindas_do_viewer_sao_descartadas_sem_derrubar_nada()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        var antes = _salvar.Chamadas.Count;

        _viewer.Mudou(0, 0.5);
        _viewer.Mudou(5, double.NaN);
        _viewer.Mudou(5, 1.5);
        _relogio.Avancar(TimeSpan.FromSeconds(10));

        Assert.Equal(antes, _salvar.Chamadas.Count);
        Assert.Equal(1, _vm.PaginaAtual);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    [Fact]
    public void Conversao_de_zoom_prende_o_fator_a_faixa_e_ajustar_a_pagina_vira_ajustar()
    {
        Assert.Equal(2.0, LeitorViewModel.ParaModoZoom(ZoomDoViewer.ComFator(2.0)).Fator);
        Assert.Equal(ModoZoom.FatorMinimo, LeitorViewModel.ParaModoZoom(new ZoomDoViewer(ModoDeZoomDoViewer.Fator, 0.4999)).Fator);
        Assert.Equal(ModoZoom.FatorMaximo, LeitorViewModel.ParaModoZoom(new ZoomDoViewer(ModoDeZoomDoViewer.Fator, 4.0001)).Fator);
        Assert.True(LeitorViewModel.ParaModoZoom(ZoomDoViewer.AjustarALargura).EhAjustar);
        Assert.True(LeitorViewModel.ParaModoZoom(ZoomDoViewer.AjustarAPagina).EhAjustar);
        Assert.True(LeitorViewModel.ParaModoZoom(new ZoomDoViewer(ModoDeZoomDoViewer.Fator, double.NaN)).EhAjustar);
        Assert.Equal(ZoomDoViewer.ComFator(1.25), LeitorViewModel.ParaZoomDoViewer(ModoZoom.ComFator(1.25)));
        Assert.Equal(ZoomDoViewer.AjustarALargura, LeitorViewModel.ParaZoomDoViewer(ModoZoom.Ajustar));
    }

    // ---------- voltar e encerrar ----------

    [Fact]
    public async Task Voltar_grava_a_posicao_pendente_antes_de_fechar_o_documento_e_so_entao_mostra_a_Estante()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        _viewer.Mudou(77, 0.25);

        await _vm.VoltarAsync();

        var linhas = _registro.Linhas.SkipWhile(l => !l.StartsWith("v1:abrir", StringComparison.Ordinal)).Skip(1).ToList();
        Assert.Equal(["salvar:1:0", "salvar:77:0.25", "v1:fechar", "shell:estante"], linhas);
        Assert.Equal(77, _salvar.Gravada(livro.Id)!.Pagina.Valor);
        Assert.Equal(EstadoDoLeitor.Ocioso, _vm.Estado);
        Assert.Null(_vm.Titulo);
    }

    [Fact]
    public async Task Voltar_sem_nada_pendente_nao_grava_de_novo_mas_fecha_e_mostra_a_Estante()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        var gravacoes = _salvar.Chamadas.Count;

        await _vm.VoltarAsync();

        Assert.Equal(gravacoes, _salvar.Chamadas.Count);
        Assert.Equal(1, _viewer.Fechamentos);
        Assert.Equal(1, _shell.Estantes);
    }

    [Fact]
    public async Task Posicoes_que_o_viewer_ainda_manda_depois_de_voltar_sao_descartadas()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        await _vm.VoltarAsync();
        var gravacoes = _salvar.Chamadas.Count;

        _viewer.Mudou(200, 0.5);
        _relogio.Avancar(TimeSpan.FromSeconds(10));

        Assert.Equal(gravacoes, _salvar.Chamadas.Count);
        Assert.Equal(0, _vm.PaginaAtual);
    }

    [Fact]
    public async Task Falha_ao_gravar_ou_ao_fechar_o_viewer_nunca_prende_a_pessoa_no_Leitor()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        _viewer.Mudou(30);
        _salvar.Recusar = () => Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar));
        _viewer.AoFechar = () => Task.FromResult(Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerNaoRespondeu)));

        await _vm.VoltarAsync();

        Assert.Equal(1, _shell.Estantes);
        Assert.Equal(EstadoDoLeitor.Ocioso, _vm.Estado);
    }

    [Fact]
    public async Task Excecao_ao_fechar_o_viewer_tambem_nao_prende()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        _viewer.AoFechar = () => throw new ObjectDisposedException("viewer");

        await _vm.VoltarAsync();

        Assert.Equal(1, _shell.Estantes);
    }

    [Fact]
    public async Task EncerrarAsync_grava_e_fecha_o_documento_sem_trocar_de_tela()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        _viewer.Mudou(15, 0.6);

        await _vm.EncerrarAsync();
        await _vm.EncerrarAsync(); // pode repetir

        Assert.Equal(15, _salvar.Gravada(livro.Id)!.Pagina.Valor);
        Assert.Equal(1, _viewer.Fechamentos);
        Assert.Equal(0, _shell.Estantes);
        Assert.Equal(EstadoDoLeitor.Ocioso, _vm.Estado);
    }

    [Fact]
    public async Task DisposeAsync_encerra_solta_o_viewer_e_recusa_novas_aberturas()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        _viewer.Mudou(8);

        await _vm.DisposeAsync();

        Assert.Equal(8, _salvar.Gravada(livro.Id)!.Pagina.Valor);
        Assert.Equal(0, _viewer.AssinantesDeEventos);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => _vm.AbrirAsync(livro.Id));
    }

    // ---------- erros ----------

    [Fact]
    public async Task Arquivo_ausente_vai_ao_estado_Erro_com_codigo_e_mensagem_sem_tocar_no_viewer()
    {
        var livro = _abrir.Semear();
        _abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;

        await _vm.AbrirAsync(livro.Id);

        Assert.Equal(EstadoDoLeitor.Erro, _vm.Estado);
        Assert.Equal("arquivo_ausente", _vm.CodigoDoErro);
        Assert.False(string.IsNullOrWhiteSpace(_vm.MensagemDoErro));
        Assert.Empty(_viewer.Pedidos);
        Assert.Equal(0, _janela.Pedidos);
        Assert.Empty(_salvar.Chamadas);
    }

    [Fact]
    public async Task Livro_que_nao_existe_mais_vai_ao_estado_Erro()
    {
        await _vm.AbrirAsync(LivroId.Novo(DateTimeOffset.UnixEpoch));

        Assert.Equal(EstadoDoLeitor.Erro, _vm.Estado);
        Assert.Equal("livro_nao_encontrado", _vm.CodigoDoErro);
    }

    [Theory]
    [InlineData("leitor_pdf_protegido_por_senha")]
    [InlineData("leitor_pdf_invalido")]
    [InlineData("leitor_falha_ao_abrir")]
    [InlineData("viewer_nao_respondeu")]
    [InlineData("viewer_caiu")]
    public async Task Erros_do_viewer_ao_abrir_chegam_ao_estado_Erro_com_o_codigo_e_nada_e_gravado(string codigo)
    {
        var livro = _abrir.Semear();
        _viewer.AoAbrir = (_, _) => Task.FromResult(Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(new CodigoErro(codigo))));

        await _vm.AbrirAsync(livro.Id);

        Assert.Equal(EstadoDoLeitor.Erro, _vm.Estado);
        Assert.Equal(codigo, _vm.CodigoDoErro);
        Assert.False(string.IsNullOrWhiteSpace(_vm.MensagemDoErro));
        Assert.Empty(_salvar.Chamadas);
        Assert.Equal(0, _shell.Estantes); // o erro nao tira a pessoa do Leitor: ela escolhe voltar ou tentar de novo
    }

    [Fact]
    public async Task Viewer_indisponivel_na_janela_vai_ao_estado_Erro()
    {
        var livro = _abrir.Semear();
        _janela.Falha = CodigosDeErro.Leitor.ViewerIndisponivel;

        await _vm.AbrirAsync(livro.Id);

        Assert.Equal(EstadoDoLeitor.Erro, _vm.Estado);
        Assert.Equal("viewer_indisponivel", _vm.CodigoDoErro);
        Assert.Empty(_viewer.Pedidos);
    }

    [Fact]
    public async Task Voltar_a_partir_do_estado_de_erro_leva_a_Estante_e_limpa_o_erro()
    {
        var livro = _abrir.Semear();
        _abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
        await _vm.AbrirAsync(livro.Id);

        await _vm.VoltarAsync();

        Assert.Equal(EstadoDoLeitor.Ocioso, _vm.Estado);
        Assert.Null(_vm.Erro);
        Assert.Equal(1, _shell.Estantes);
    }

    [Fact]
    public async Task Viewer_que_cai_com_o_livro_aberto_vai_a_Erro_e_a_posicao_pendente_e_gravada_na_hora()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        _viewer.Mudou(64, 0.5);

        _viewer.Cair();

        Assert.Equal(EstadoDoLeitor.Erro, _vm.Estado);
        Assert.Equal("viewer_caiu", _vm.CodigoDoErro);
        await EsperarAsync(() => _salvar.Gravada(livro.Id)?.Pagina.Valor == 64, "a posicao pendente nao foi gravada depois da queda");
    }

    [Fact]
    public async Task Tentar_de_novo_depois_da_queda_pede_um_viewer_novo_e_reabre_na_posicao_gravada()
    {
        var livro = _abrir.Semear();
        var novo = new ViewerFalso(_registro, "v2");
        var janela = new JanelaFalsa(_registro, _viewer, novo);
        var vm = Novo(janela);
        await vm.AbrirAsync(livro.Id);
        _viewer.Mudou(64, 0.5);
        _viewer.Cair();

        await vm.TentarDeNovoAsync();

        Assert.Equal(EstadoDoLeitor.Lendo, vm.Estado);
        Assert.Equal(2, janela.Pedidos);
        var pedido = Assert.Single(novo.Pedidos);
        Assert.Equal((64, 0.5), (pedido.Pagina, pedido.Fracao));
        Assert.Equal(0, _viewer.AssinantesDeEventos); // o viewer morto foi solto
        Assert.True(novo.AssinantesDeEventos > 0);
    }

    // ---------- concorrencia ----------

    [Fact]
    public async Task Voltar_durante_a_abertura_cancela_o_viewer_nao_grava_e_deixa_o_leitor_ocioso()
    {
        var livro = _abrir.Semear();
        _viewer.AoAbrir = async (_, ct) =>
        {
            await new TaskCompletionSource().Task.WaitAsync(ct); // nunca termina sozinho
            return Resultado<AberturaDoDocumento>.Ok(new AberturaDoDocumento(1));
        };
        var abrindo = _vm.AbrirAsync(livro.Id);
        await EsperarAsync(() => _viewer.Pedidos.Count == 1, "o viewer nao recebeu o abrir");
        Assert.Equal(EstadoDoLeitor.Abrindo, _vm.Estado);

        await _vm.VoltarAsync();
        await abrindo;

        Assert.Equal(EstadoDoLeitor.Ocioso, _vm.Estado);
        Assert.Null(_vm.Erro);
        Assert.Equal(1, _shell.Estantes);
        Assert.True(_viewer.Fechamentos >= 1);
        Assert.Empty(_salvar.Chamadas);
    }

    [Fact]
    public async Task Abrir_outro_livro_durante_a_abertura_cancela_o_primeiro_e_termina_lendo_o_segundo()
    {
        var a = _abrir.Semear(titulo: "A");
        var b = _abrir.Semear(titulo: "B");
        var primeira = true;
        _viewer.AoAbrir = async (_, ct) =>
        {
            if (primeira)
            {
                primeira = false;
                await new TaskCompletionSource().Task.WaitAsync(ct);
            }

            return Resultado<AberturaDoDocumento>.Ok(new AberturaDoDocumento(100));
        };
        var abrindoA = _vm.AbrirAsync(a.Id);
        await EsperarAsync(() => _viewer.Pedidos.Count == 1, "o viewer nao recebeu o abrir do A");

        await _vm.AbrirAsync(b.Id);
        await abrindoA;

        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        Assert.Equal("B", _vm.Titulo);
        Assert.Equal(b.Id, _vm.LivroAtual);
        Assert.Equal([a.ArquivoRelativo, b.ArquivoRelativo], _viewer.Pedidos.Select(p => p.CaminhoRelativo));
        Assert.Null(_salvar.Gravada(a.Id));
    }

    [Fact]
    public async Task Abrir_outro_livro_com_um_aberto_grava_o_primeiro_fecha_e_so_depois_abre_o_segundo()
    {
        var a = _abrir.Semear(titulo: "A");
        var b = _abrir.Semear(titulo: "B");
        await _vm.AbrirAsync(a.Id);
        _viewer.Mudou(33, 0.5);

        await _vm.AbrirAsync(b.Id);

        var linhas = _registro.Linhas.SkipWhile(l => !l.StartsWith("salvar:1", StringComparison.Ordinal)).ToList();
        Assert.Equal(["salvar:1:0", "salvar:33:0.5", "v1:fechar"], linhas.Take(3));
        Assert.Contains($"v1:abrir:{b.ArquivoRelativo}", linhas);
        Assert.True(linhas.IndexOf("v1:fechar") < linhas.IndexOf($"v1:abrir:{b.ArquivoRelativo}"));
        Assert.Equal(33, _salvar.Gravada(a.Id)!.Pagina.Valor);
        Assert.Equal("B", _vm.Titulo);
    }

    [Fact]
    public async Task Duas_aberturas_e_um_voltar_ao_mesmo_tempo_terminam_em_ordem_sem_travar_nem_corromper_o_estado()
    {
        var a = _abrir.Semear(titulo: "A");
        var b = _abrir.Semear(titulo: "B");

        var tarefas = new[]
        {
            Task.Run(() => _vm.AbrirAsync(a.Id)),
            Task.Run(() => _vm.AbrirAsync(b.Id)),
            Task.Run(() => _vm.VoltarAsync()),
        };
        await Task.WhenAll(tarefas).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(_vm.Estado is EstadoDoLeitor.Ocioso or EstadoDoLeitor.Lendo, $"estado final {_vm.Estado}");
        Assert.Null(_vm.Erro);
        // Nunca fica documento aberto no viewer sem o leitor saber: ou esta lendo, ou o viewer esta fechado.
        Assert.Equal(_vm.Estado == EstadoDoLeitor.Lendo, _viewer.Estado == EstadoDoViewer.Aberto);
    }

    // ---------- atalhos e comandos ----------

    [Theory]
    [InlineData("Escape")]
    [InlineData("Alt+ArrowLeft")]
    public async Task Esc_e_Alt_seta_esquerda_do_viewer_voltam_para_a_Estante(string atalho)
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);

        _viewer.Atalho(atalho);

        await EsperarAsync(() => _shell.Estantes == 1, "o atalho nao voltou para a Estante");
        Assert.Equal(1, _viewer.Fechamentos);
    }

    [Fact]
    public async Task Esc_do_viewer_passa_antes_pela_tela_e_so_volta_se_ela_nao_tratou_a_gaveta_vem_antes()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        var consultas = 0;
        var gavetaAberta = true;
        _vm.AntesDeVoltarPorEsc = () =>
        {
            consultas++;
            var tratou = gavetaAberta;
            gavetaAberta = false;
            return tratou;
        };

        _viewer.Atalho("Escape"); // fecha a gaveta, nao volta
        await Task.Delay(100);
        Assert.Equal(1, consultas);
        Assert.Equal(0, _shell.Estantes);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);

        _viewer.Atalho("Alt+ArrowLeft"); // Alt+Seta nunca passa pela gaveta
        await EsperarAsync(() => _shell.Estantes == 1, "Alt+Seta nao voltou");
        Assert.Equal(1, consultas);
    }

    [Fact]
    public async Task Esc_do_viewer_com_a_tela_que_nao_tratou_volta()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        _vm.AntesDeVoltarPorEsc = () => false;

        _viewer.Atalho("Escape");

        await EsperarAsync(() => _shell.Estantes == 1, "o Esc nao voltou");
    }

    [Fact]
    public async Task Outros_atalhos_sao_repassados_a_tela_sem_voltar()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        var recebidos = new List<string>();
        _vm.AtalhoPressionado += (_, a) => recebidos.Add(a);

        _viewer.Atalho("F9");
        _viewer.Atalho("Ctrl+K");

        Assert.Equal(["F9", "Ctrl+K"], recebidos); // Ctrl+F deixou de ser "outro": e da busca no livro (E5-4)
        Assert.Equal(0, _shell.Estantes);
    }

    [Fact]
    public async Task Ir_para_pagina_e_zoom_so_valem_lendo_e_dentro_do_livro()
    {
        var livro = _abrir.Semear(totalPaginas: 340);
        await _vm.IrParaPaginaAsync(5); // ocioso: ignora
        await _vm.AbrirAsync(livro.Id);

        await _vm.IrParaPaginaAsync(112, 0.5);
        await _vm.IrParaPaginaAsync(0);
        await _vm.IrParaPaginaAsync(341);
        await _vm.DefinirZoomAsync(ZoomDoViewer.ComFator(2));

        Assert.Equal([112], _viewer.PaginasPedidas);
        Assert.Equal([ZoomDoViewer.ComFator(2)], _viewer.ZoomsPedidos);
    }

    [Fact]
    public void Construtor_recusa_dependencias_nulas()
    {
        Assert.Throws<ArgumentNullException>(() => new LeitorViewModel(null!, _salvar, _marcadores, _marcadores, _janela, _shell, _relogio, NullLoggerFactory.Instance));
        Assert.Throws<ArgumentNullException>(() => new LeitorViewModel(_abrir, _salvar, _marcadores, _marcadores, _janela, null!, _relogio, NullLoggerFactory.Instance));
        Assert.Throws<ArgumentNullException>(() => new LeitorViewModel(_abrir, _salvar, null!, _marcadores, _janela, _shell, _relogio, NullLoggerFactory.Instance));
        Assert.Throws<ArgumentNullException>(() => new LeitorViewModel(_abrir, _salvar, _marcadores, null!, _janela, _shell, _relogio, NullLoggerFactory.Instance));
    }
}
