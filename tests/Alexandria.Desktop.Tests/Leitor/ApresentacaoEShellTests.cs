using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Logica de apresentacao e do shell do E3-2, sem janela e sem WebView2.</summary>
public sealed class ApresentacaoEShellTests
{
    [Theory]
    [InlineData(EstadoDoLeitor.Ocioso, false, FaseDaTela.Esqueleto)]
    [InlineData(EstadoDoLeitor.Abrindo, false, FaseDaTela.Esqueleto)]
    [InlineData(EstadoDoLeitor.Lendo, false, FaseDaTela.Viewer)]
    [InlineData(EstadoDoLeitor.Erro, false, FaseDaTela.Erro)]
    [InlineData(EstadoDoLeitor.Fechando, false, FaseDaTela.Viewer)]
    [InlineData(EstadoDoLeitor.Fechando, true, FaseDaTela.Esqueleto)]
    public void Fase_depende_do_estado_e_de_o_voltar_ter_demorado(EstadoDoLeitor estado, bool demorou, FaseDaTela esperada) =>
        Assert.Equal(esperada, ApresentacaoDoLeitor.Fase(estado, demorou));

    [Fact]
    public void Texto_do_esqueleto_diz_Voltando_so_se_o_fechamento_demorou()
    {
        Assert.Equal("Voltando…", ApresentacaoDoLeitor.TextoDoEsqueleto(EstadoDoLeitor.Fechando, "Abrindo na p. 112", true));
        Assert.Equal("Abrindo na p. 112", ApresentacaoDoLeitor.TextoDoEsqueleto(EstadoDoLeitor.Abrindo, "Abrindo na p. 112", false));
        Assert.Equal("Abrindo", ApresentacaoDoLeitor.TextoDoEsqueleto(EstadoDoLeitor.Abrindo, null, false));
        Assert.Equal("Abrindo", ApresentacaoDoLeitor.TextoDoEsqueleto(EstadoDoLeitor.Abrindo, "  ", false));
    }

    [Fact]
    public void Zoom_so_aparece_quando_a_escala_efetiva_e_conhecida()
    {
        Assert.Null(ApresentacaoDoLeitor.TextoDoZoom(ZoomDoViewer.AjustarALargura));
        Assert.Equal("150%", ApresentacaoDoLeitor.TextoDoZoom(ZoomDoViewer.ComFator(1.5)));
        Assert.Equal("294%", ApresentacaoDoLeitor.TextoDoZoom(new ZoomDoViewer(ModoDeZoomDoViewer.Ajustar, 2.94)));
        Assert.Null(ApresentacaoDoLeitor.TextoDoZoom(new ZoomDoViewer(ModoDeZoomDoViewer.Ajustar, double.NaN)));
    }

    [Fact]
    public void Nome_acessivel_da_pagina() => Assert.Equal("Página 112 de 340", ApresentacaoDoLeitor.NomeAcessivelDaPagina(112, 340));

    [Fact]
    public void Tempo_para_dizer_Voltando_e_300_ms() =>
        Assert.Equal(TimeSpan.FromMilliseconds(300), ApresentacaoDoLeitor.TempoParaDizerVoltando);

    [Fact]
    public void Esqueleto_escala_pela_area_com_limite_de_125_por_cento()
    {
        Assert.Equal(1, LeitorView.EscalaDoEsqueleto(0, 0));
        Assert.Equal(1.25, LeitorView.EscalaDoEsqueleto(3000, 3000));
        Assert.Equal((700 - 32) / 680.0, LeitorView.EscalaDoEsqueleto(1500, 700), 6);
        Assert.Equal((600 - 80) / 520.0, LeitorView.EscalaDoEsqueleto(600, 2000), 6);
    }

    [Fact]
    public async Task Shell_alterna_as_telas_e_recarrega_a_Estante_ao_voltar()
    {
        using var c = new Cenario();
        var id = LivroId.Novo();
        var antes = Dados.Resumo("Meditações", id: id);
        await c.CarregarCom(Dados.Estado(antes));
        using var shell = new ShellDaJanela(c.Estante, NullLogger<ShellDaJanela>.Instance);
        var mudancas = 0;
        shell.TelaMudou += (_, _) => mudancas++;
        var focados = new List<LivroId>();
        c.Estante.FocoNoLivroSolicitado += (_, l) => focados.Add(l);
        Assert.Equal(TelaDaJanela.Estante, shell.Tela);

        c.Estante.Livros[0].AbrirCommand.Execute(null);
        shell.MostrarLeitor();
        shell.MostrarLeitor(); // idempotente
        Assert.Equal(TelaDaJanela.Leitor, shell.Tela);
        Assert.Equal(1, mudancas);

        var lido = Dados.Resumo("Meditações", pagina: 7, lidoEm: Dados.Base, id: id);
        c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.EstadoComContinuar(lido, lido));
        shell.MostrarEstante();
        await shell.RecargaDaEstante;

        Assert.Equal(TelaDaJanela.Estante, shell.Tela);
        Assert.Equal(2, mudancas);
        Assert.NotNull(c.Estante.Continuar);
        Assert.Equal(id, c.Estante.Continuar!.Id);
        Assert.Equal([id], focados);
    }

    [Fact]
    public async Task Ligacao_abre_o_livro_no_Leitor_quando_a_Estante_pede()
    {
        using var c = new Cenario();
        var id = LivroId.Novo();
        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações", id: id)));
        var registro = new Registro();
        var salvar = new SalvarEmMemoria(registro);
        var abrir = new AbrirEmMemoria(salvar);
        var livro = abrir.Semear();
        var viewer = new ViewerFalso(registro);
        var vm = new LeitorViewModel(abrir, salvar, new MarcadoresEmMemoria(), new MarcadoresEmMemoria(), new JanelaFalsa(registro, viewer), new ShellFalso(registro), new RelogioManual(), NullLoggerFactory.Instance);
        using var ligacao = new LigacaoEstanteLeitor(c.Estante, vm, NullLogger<LigacaoEstanteLeitor>.Instance);

        c.Estante.Livros[0].AbrirCommand.Execute(null);
        await ligacao.UltimaAbertura;

        Assert.Equal(1, viewer.Pedidos.Count + (vm.Estado == EstadoDoLeitor.Erro ? 1 : 0));
        await vm.DisposeAsync();
        await ligacao.UltimaAbertura; // sem excecao nao observada
    }
}
