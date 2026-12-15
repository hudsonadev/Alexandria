using Alexandria.Application.Erros;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Zoom por passos, Ctrl+G e "ir para a pagina digitada" no LeitorViewModel (E3-4), sem janela e sem WebView2.</summary>
public sealed class LeitorViewModelNavegacaoTests
{
    private readonly Registro _registro = new();
    private readonly SalvarEmMemoria _salvar;
    private readonly MarcadoresEmMemoria _marcadores;
    private readonly AbrirEmMemoria _abrir;
    private readonly ViewerFalso _viewer;
    private readonly LeitorViewModel _vm;

    public LeitorViewModelNavegacaoTests()
    {
        _salvar = new SalvarEmMemoria(_registro);
        _marcadores = new MarcadoresEmMemoria(_registro);
        _abrir = new AbrirEmMemoria(_salvar, _marcadores);
        _viewer = new ViewerFalso(_registro);
        _vm = new LeitorViewModel(_abrir, _salvar, _marcadores, _marcadores, new JanelaFalsa(_registro, _viewer), new ShellFalso(_registro), new RelogioManual(), NullLoggerFactory.Instance);
    }

    private async Task AbrirAsync(int totalPaginas = 340)
    {
        var livro = _abrir.Semear(totalPaginas);
        _viewer.TotalDePaginas = totalPaginas;   // o total que vale e o que o viewer informa ao abrir
        await _vm.AbrirAsync(livro.Id);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    // ---------- zoom ----------

    [Fact]
    public async Task Zoom_mais_parte_da_escala_efetiva_do_ajustar_e_sobe_passo_a_passo()
    {
        await AbrirAsync();
        _viewer.Mudou(1, 0, new ZoomDoViewer(ModoDeZoomDoViewer.Ajustar, 1.0873)); // 108,7%: o ajustar a largura de um livro

        await _vm.ZoomMaisCommand.ExecuteAsync(null);
        await _vm.ZoomMaisCommand.ExecuteAsync(null);

        Assert.Equal([ZoomDoViewer.ComFator(1.1), ZoomDoViewer.ComFator(1.25)], _viewer.ZoomsPedidos);
    }

    [Fact]
    public async Task Passos_seguidos_antes_de_o_viewer_responder_somam_em_vez_de_repetir_o_mesmo()
    {
        await AbrirAsync();
        _viewer.Mudou(1, 0, ZoomDoViewer.ComFator(1.0));

        for (var i = 0; i < 4; i++)
        {
            await _vm.ZoomMaisCommand.ExecuteAsync(null); // o viewer ainda nao disse nada
        }

        Assert.Equal([1.1, 1.25, 1.5, 1.75], _viewer.ZoomsPedidos.Select(z => z.Valor!.Value));
    }

    [Fact]
    public async Task Zoom_para_no_maximo_de_400_e_no_minimo_de_50_sem_mandar_nada()
    {
        await AbrirAsync();
        _viewer.Mudou(1, 0, ZoomDoViewer.ComFator(4.0));
        await _vm.DefinirZoomAsync(ZoomDoViewer.ComFator(4.0));
        _viewer.ZoomsPedidos.Clear();

        await _vm.ZoomMaisCommand.ExecuteAsync(null);
        Assert.Empty(_viewer.ZoomsPedidos);

        await _vm.DefinirZoomAsync(ZoomDoViewer.ComFator(0.5));
        _viewer.ZoomsPedidos.Clear();
        await _vm.ZoomMenosCommand.ExecuteAsync(null);
        Assert.Empty(_viewer.ZoomsPedidos);

        await _vm.ZoomMaisCommand.ExecuteAsync(null);
        Assert.Equal([ZoomDoViewer.ComFator(0.67)], _viewer.ZoomsPedidos);
    }

    [Fact]
    public async Task Zoom_mais_ate_o_fim_percorre_os_14_passos_e_zoom_menos_volta_a_50()
    {
        await AbrirAsync();
        await _vm.DefinirZoomAsync(ZoomDoViewer.ComFator(0.5));
        _viewer.ZoomsPedidos.Clear();

        for (var i = 0; i < 30; i++)
        {
            await _vm.ZoomMaisCommand.ExecuteAsync(null);
        }

        Assert.Equal(PassosDeZoom.Valores.Skip(1), _viewer.ZoomsPedidos.Select(z => z.Valor!.Value));
        _viewer.ZoomsPedidos.Clear();
        for (var i = 0; i < 30; i++)
        {
            await _vm.ZoomMenosCommand.ExecuteAsync(null);
        }

        Assert.Equal(PassosDeZoom.Valores.SkipLast(1).Reverse(), _viewer.ZoomsPedidos.Select(z => z.Valor!.Value));
    }

    [Fact]
    public async Task Ajustar_volta_ao_ajustar_a_largura_e_e_idempotente()
    {
        await AbrirAsync();
        await _vm.DefinirZoomAsync(ZoomDoViewer.ComFator(2.0));
        _viewer.ZoomsPedidos.Clear();

        await _vm.AjustarALarguraCommand.ExecuteAsync(null);
        Assert.Equal([ZoomDoViewer.AjustarALargura], _viewer.ZoomsPedidos);

        _viewer.Mudou(1, 0, new ZoomDoViewer(ModoDeZoomDoViewer.Ajustar, 1.0873)); // o viewer confirma
        await _vm.AjustarALarguraCommand.ExecuteAsync(null);
        await _vm.AjustarALarguraCommand.ExecuteAsync(null);

        Assert.Single(_viewer.ZoomsPedidos);
    }

    [Fact]
    public async Task Depois_do_ajustar_o_passo_parte_da_escala_efetiva_nao_do_fator_antigo()
    {
        await AbrirAsync();
        await _vm.DefinirZoomAsync(ZoomDoViewer.ComFator(3.0));
        await _vm.AjustarALarguraCommand.ExecuteAsync(null);
        _viewer.Mudou(1, 0, new ZoomDoViewer(ModoDeZoomDoViewer.Ajustar, 1.25)); // o ajustar teve o teto de 125%
        _viewer.ZoomsPedidos.Clear();

        await _vm.ZoomMenosCommand.ExecuteAsync(null);

        Assert.Equal([ZoomDoViewer.ComFator(1.1)], _viewer.ZoomsPedidos);
    }

    [Fact]
    public async Task Ajustar_a_pagina_manda_o_modo_pagina_uma_vez()
    {
        await AbrirAsync();

        await _vm.AjustarAPaginaCommand.ExecuteAsync(null);

        Assert.Equal([ZoomDoViewer.AjustarAPagina], _viewer.ZoomsPedidos);
    }

    [Fact]
    public async Task Comandos_de_zoom_e_de_pagina_so_podem_executar_lendo()
    {
        Assert.False(_vm.ZoomMaisCommand.CanExecute(null));
        Assert.False(_vm.PedirIrParaPaginaCommand.CanExecute(null));
        await _vm.ZoomMaisCommand.ExecuteAsync(null);
        await _vm.AjustarALarguraCommand.ExecuteAsync(null);
        Assert.Empty(_viewer.ZoomsPedidos);

        await AbrirAsync();
        Assert.True(_vm.ZoomMaisCommand.CanExecute(null));
        Assert.True(_vm.ZoomMenosCommand.CanExecute(null));
        Assert.True(_vm.AjustarALarguraCommand.CanExecute(null));
        Assert.True(_vm.PedirIrParaPaginaCommand.CanExecute(null));

        await _vm.VoltarAsync();
        Assert.False(_vm.ZoomMaisCommand.CanExecute(null));
        Assert.False(_vm.PedirIrParaPaginaCommand.CanExecute(null));
    }

    [Fact]
    public async Task Zoom_recusado_pelo_viewer_nao_deixa_o_passo_seguinte_partir_de_um_fator_que_nao_valeu()
    {
        await AbrirAsync();
        _viewer.Mudou(1, 0, ZoomDoViewer.ComFator(1.0));
        _viewer.RecusarZoom = true;
        await _vm.ZoomMaisCommand.ExecuteAsync(null);
        _viewer.RecusarZoom = false;
        _viewer.ZoomsPedidos.Clear();

        await _vm.ZoomMaisCommand.ExecuteAsync(null);

        Assert.Equal([ZoomDoViewer.ComFator(1.1)], _viewer.ZoomsPedidos);
    }

    [Fact]
    public async Task Abrir_outro_livro_zera_o_fator_pretendido()
    {
        await AbrirAsync();
        await _vm.DefinirZoomAsync(ZoomDoViewer.ComFator(3.0));
        await _vm.VoltarAsync();
        await AbrirAsync();
        _viewer.Mudou(1, 0, ZoomDoViewer.ComFator(1.0));
        _viewer.ZoomsPedidos.Clear();

        await _vm.ZoomMaisCommand.ExecuteAsync(null);

        Assert.Equal([ZoomDoViewer.ComFator(1.1)], _viewer.ZoomsPedidos);
    }

    // ---------- atalhos vindos do viewer ----------

    [Theory]
    [InlineData("Ctrl++", 1.1)]
    [InlineData("Ctrl+-", 0.9)]
    public async Task Atalho_de_zoom_do_viewer_faz_um_passo_e_nao_chega_a_tela(string atalho, double esperado)
    {
        await AbrirAsync();
        _viewer.Mudou(1, 0, ZoomDoViewer.ComFator(1.0));
        var vistos = new List<string>();
        _vm.AtalhoPressionado += (_, a) => vistos.Add(a);

        _viewer.Atalho(atalho);

        Assert.Equal([ZoomDoViewer.ComFator(esperado)], _viewer.ZoomsPedidos);
        Assert.Empty(vistos);
    }

    [Fact]
    public async Task Ctrl_0_do_viewer_volta_ao_ajustar_e_nao_chega_a_tela()
    {
        await AbrirAsync();
        await _vm.DefinirZoomAsync(ZoomDoViewer.ComFator(2.0));
        _viewer.ZoomsPedidos.Clear();
        var vistos = new List<string>();
        _vm.AtalhoPressionado += (_, a) => vistos.Add(a);

        _viewer.Atalho("Ctrl+0");

        Assert.Equal([ZoomDoViewer.AjustarALargura], _viewer.ZoomsPedidos);
        Assert.Empty(vistos);
    }

    [Fact]
    public async Task Ctrl_G_do_viewer_pede_o_campo_uma_vez_e_nao_chega_pelo_evento_generico()
    {
        await AbrirAsync();
        var pedidos = 0;
        var vistos = new List<string>();
        _vm.IrParaPaginaSolicitada += (_, _) => pedidos++;
        _vm.AtalhoPressionado += (_, a) => vistos.Add(a);

        _viewer.Atalho("Ctrl+G");

        Assert.Equal(1, pedidos);
        Assert.Empty(vistos);
        Assert.Empty(_viewer.PaginasPedidas);
    }

    [Fact]
    public async Task Ctrl_G_sem_livro_aberto_nao_pede_nada()
    {
        var pedidos = 0;
        _vm.IrParaPaginaSolicitada += (_, _) => pedidos++;

        _vm.PedirIrParaPaginaCommand.Execute(null);

        Assert.Equal(0, pedidos);
        await Task.CompletedTask;
    }

    // ---------- pagina digitada ----------

    [Theory]
    [InlineData("1", 1)]
    [InlineData("340", 340)]
    [InlineData("  112  ", 112)]
    [InlineData("007", 7)]
    [InlineData("+5", 5)]
    public async Task Pagina_digitada_valida_vai_ao_viewer(string texto, int pagina)
    {
        await AbrirAsync(340);

        var r = await _vm.IrParaPaginaDigitadaAsync(texto);

        Assert.True(r.Sucesso);
        Assert.Equal([pagina], _viewer.PaginasPedidas);
        Assert.Null(_vm.ErroDaPaginaDigitada);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1,5")]
    [InlineData("1.5")]
    [InlineData("12a")]
    [InlineData("1 2")]
    [InlineData("-")]
    [InlineData("+")]
    [InlineData("١٢")]                       // algarismos arabes: nao e o numero que o viewer entende
    [InlineData("1e2")]
    [InlineData("0x10")]
    [InlineData("123456789012345678901234567890123456789")] // longo demais para ser pagina
    public async Task Pagina_digitada_que_nao_e_inteiro_vira_erro_tipado_e_nada_vai_ao_viewer(string? texto)
    {
        await AbrirAsync(340);

        var r = await _vm.IrParaPaginaDigitadaAsync(texto);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Leitor.PaginaDigitadaInvalida, r.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Leitor.PaginaDigitadaInvalida, _vm.ErroDaPaginaDigitada!.Value.Codigo);
        Assert.Empty(_viewer.PaginasPedidas);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("-0")]
    [InlineData("341")]
    [InlineData("999999")]
    [InlineData("2147483648")]               // acima de int
    [InlineData("99999999999999999999")]     // acima de long: ainda e um numero, so que fora do livro
    public async Task Pagina_digitada_fora_da_faixa_vira_erro_tipado_e_nada_vai_ao_viewer(string texto)
    {
        await AbrirAsync(340);

        var r = await _vm.IrParaPaginaDigitadaAsync(texto);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Leitor.PaginaForaDoLivro, r.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Leitor.PaginaForaDoLivro, _vm.ErroDaPaginaDigitada!.Value.Codigo);
        Assert.Empty(_viewer.PaginasPedidas);
    }

    [Fact]
    public async Task Pagina_igual_ao_total_vale_e_total_mais_um_nao()
    {
        await AbrirAsync(12);

        Assert.True((await _vm.IrParaPaginaDigitadaAsync("12")).Sucesso);
        Assert.True((await _vm.IrParaPaginaDigitadaAsync("13")).Falhou);
        Assert.Equal([12], _viewer.PaginasPedidas);
    }

    [Fact]
    public async Task Um_acerto_limpa_o_erro_anterior_e_repetir_a_mesma_pagina_e_idempotente()
    {
        await AbrirAsync(340);
        await _vm.IrParaPaginaDigitadaAsync("abc");
        Assert.NotNull(_vm.ErroDaPaginaDigitada);

        await _vm.IrParaPaginaDigitadaAsync("50");
        await _vm.IrParaPaginaDigitadaAsync("50");

        Assert.Null(_vm.ErroDaPaginaDigitada);
        Assert.Equal([50, 50], _viewer.PaginasPedidas);
    }

    [Fact]
    public async Task Pagina_digitada_sem_livro_aberto_e_viewer_indisponivel()
    {
        var r = await _vm.IrParaPaginaDigitadaAsync("3");

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Leitor.ViewerIndisponivel, r.Erro.Codigo);
        Assert.Empty(_viewer.PaginasPedidas);
    }

    [Fact]
    public async Task Erro_da_pagina_digitada_some_ao_abrir_outro_livro()
    {
        await AbrirAsync(340);
        await _vm.IrParaPaginaDigitadaAsync("x");
        Assert.NotNull(_vm.ErroDaPaginaDigitada);

        await _vm.VoltarAsync();
        await AbrirAsync(340);

        Assert.Null(_vm.ErroDaPaginaDigitada);
    }

    [Fact]
    public async Task Viewer_que_recusa_a_pagina_valida_devolve_o_erro_dele()
    {
        await AbrirAsync(340);
        _viewer.RecusarPagina = true;

        var r = await _vm.IrParaPaginaDigitadaAsync("10");

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Leitor.ComandoInvalido, r.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Leitor.ComandoInvalido, _vm.ErroDaPaginaDigitada!.Value.Codigo);
    }

    [Theory]
    [InlineData(5, "5", true)]
    [InlineData(5, "6", false)]
    [InlineData(1, "1", true)]
    [InlineData(1, "2", false)]
    public void Validar_pagina_digitada_e_pura_e_respeita_o_total(int total, string texto, bool valida) =>
        Assert.Equal(valida, LeitorViewModel.ValidarPaginaDigitada(texto, total).Sucesso);
}
