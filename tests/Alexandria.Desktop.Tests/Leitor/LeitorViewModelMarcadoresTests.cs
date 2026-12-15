using System.ComponentModel;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Leitor.Regua;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Marcadores, contagens do painel e régua no LeitorViewModel (E3-3), sem janela nem WebView2 e sem esperas de tempo.</summary>
public sealed class LeitorViewModelMarcadoresTests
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

    public LeitorViewModelMarcadoresTests()
    {
        _salvar = new SalvarEmMemoria(_registro);
        _marcadores = new MarcadoresEmMemoria(_registro);
        _abrir = new AbrirEmMemoria(_salvar, _marcadores);
        _shell = new ShellFalso(_registro);
        _viewer = new ViewerFalso(_registro);
        _janela = new JanelaFalsa(_registro, _viewer);
        _vm = new LeitorViewModel(_abrir, _salvar, _marcadores, _marcadores, _janela, _shell, _relogio, NullLoggerFactory.Instance);
    }

    private async Task<Livro> AbrirLivroAsync(int totalPaginas = 340, params int[] marcadosAntes)
    {
        var livro = _abrir.Semear(totalPaginas);
        foreach (var p in marcadosAntes)
        {
            _marcadores.Semear(livro.Id, p);
        }

        await _vm.AbrirAsync(livro.Id);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        return livro;
    }

    private static async Task EsperarAsync(Func<bool> condicao, string motivo)
    {
        for (var i = 0; i < 500 && !condicao(); i++)
        {
            await Task.Delay(10); // so para a continuacao de uma tarefa em outra thread terminar; o limite e folga contra travamento
        }

        Assert.True(condicao(), motivo);
    }

    /// <summary>Os marcadores que existem (a linha de desfazer ainda na lista nao conta).</summary>
    private int[] Paginas => [.. _vm.Marcadores.Where(m => !m.ExclusaoRecente).Select(m => m.Pagina)];

    // ---------- abrir ----------

    [Fact]
    public async Task Abrir_livro_carrega_os_marcadores_ja_salvos_ordenados_com_contagens_e_regua()
    {
        _marcadores.Outras = (3, 2);

        await AbrirLivroAsync(340, 200, 97, 3);

        Assert.Equal([3, 97, 200], Paginas);
        Assert.Equal(3, _vm.ContagemDeMarcadores);
        Assert.Equal(3, _vm.ContagemDeDestaques);
        Assert.Equal(2, _vm.ContagemDeNotas);
        Assert.Equal("Marcadores 3 · Destaques 3 · Notas 2", _vm.ResumoDasContagens);
        Assert.Equal([3, 97, 200], _vm.Regua.Marcas.Select(m => m.Pagina));
        Assert.Equal(340, _vm.Regua.TotalPaginas);
        Assert.False(_vm.PaginaAtualMarcada); // abriu na p. 1
    }

    [Fact]
    public async Task Livro_sem_marcadores_abre_com_lista_vazia_e_contagens_zero()
    {
        await AbrirLivroAsync();

        Assert.Empty(_vm.Marcadores);
        Assert.Equal("Marcadores 0 · Destaques 0 · Notas 0", _vm.ResumoDasContagens);
        Assert.Empty(_vm.Regua.Marcas);
    }

    [Fact]
    public async Task Abrir_numa_pagina_marcada_ja_mostra_o_icone_e_o_esta_pagina_do_item()
    {
        var livro = _abrir.Semear();
        _marcadores.Semear(livro.Id, 112);
        await _salvar.ExecutarAsync(livro.Id, new PontoDeLeitura(new NumeroPagina(112), 0.2, ModoZoom.Ajustar), CancellationToken.None);

        await _vm.AbrirAsync(livro.Id);

        Assert.True(_vm.PaginaAtualMarcada);
        Assert.True(_vm.Marcadores.Single().EhPaginaAtual);
        Assert.Equal(111d / 339d, _vm.Regua.PosicaoAtual, precision: 12);
    }

    [Fact]
    public async Task Item_do_painel_traz_rotulo_texto_e_nome_para_leitor_de_tela()
    {
        await AbrirLivroAsync(340, 97);

        var item = _vm.Marcadores.Single();

        Assert.Equal("p. 97", item.RotuloDaPagina);
        Assert.Equal("Marcador", item.Texto);
        Assert.Equal("Marcador na página 97", item.NomeParaLeitorDeTela);
    }

    [Fact]
    public async Task Abrir_outro_livro_troca_a_lista_e_voltar_limpa_tudo()
    {
        var a = await AbrirLivroAsync(340, 10, 20);
        var b = _abrir.Semear(titulo: "B");
        _marcadores.Semear(b.Id, 5);

        await _vm.AbrirAsync(b.Id);
        Assert.Equal([5], Paginas);
        Assert.Equal(1, _vm.ContagemDeMarcadores);

        await _vm.VoltarAsync();
        Assert.Empty(_vm.Marcadores);
        Assert.Equal(0, _vm.ContagemDeMarcadores);
        Assert.False(_vm.PaginaAtualMarcada);
        Assert.Same(ModeloDaRegua.Vazia, _vm.Regua);
        Assert.NotEqual(a.Id, b.Id);
    }

    // ---------- alternar ----------

    [Fact]
    public async Task Alternar_marca_a_pagina_atual_atualiza_lista_icone_contagem_e_regua()
    {
        var livro = await AbrirLivroAsync();
        _viewer.Mudou(112);

        await _vm.AlternarMarcadorCommand.ExecuteAsync(null);

        Assert.Equal([112], Paginas);
        Assert.True(_vm.PaginaAtualMarcada);
        Assert.True(_vm.Marcadores.Single().EhPaginaAtual);
        Assert.Equal(1, _vm.ContagemDeMarcadores);
        Assert.Equal([112], _vm.Regua.Marcas.Select(m => m.Pagina));
        Assert.Equal([112], _marcadores.Paginas(livro.Id)); // gravou no "banco"
        Assert.Null(_vm.ErroDeMarcador);
    }

    [Fact]
    public async Task Alternar_de_novo_desmarca()
    {
        await AbrirLivroAsync();
        _viewer.Mudou(112);
        await _vm.AlternarMarcadorCommand.ExecuteAsync(null);

        await _vm.AlternarMarcadorCommand.ExecuteAsync(null);

        Assert.Empty(_vm.Marcadores);
        Assert.False(_vm.PaginaAtualMarcada);
        Assert.Equal(0, _vm.ContagemDeMarcadores);
        Assert.Empty(_vm.Regua.Marcas);
    }

    [Fact]
    public async Task Ctrl_D_vindo_do_viewer_alterna_o_marcador_e_nao_vira_atalho_para_a_tela()
    {
        await AbrirLivroAsync();
        var repassados = new List<string>();
        _vm.AtalhoPressionado += (_, a) => repassados.Add(a);

        _viewer.Atalho("Ctrl+D");
        await EsperarAsync(() => _vm.ContagemDeMarcadores == 1, "o Ctrl+D nao marcou a pagina");
        _viewer.Atalho("F9");

        Assert.Equal([1], Paginas);
        Assert.Equal(["F9"], repassados);
    }

    [Fact]
    public async Task Duas_teclas_Ctrl_D_seguidas_ligam_e_desligam_em_ordem_sem_duplicar()
    {
        var livro = await AbrirLivroAsync();
        var liberar = new TaskCompletionSource();
        _marcadores.AntesDeResponder = () => liberar.Task;

        _viewer.Atalho("Ctrl+D");
        _viewer.Atalho("Ctrl+D");
        await EsperarAsync(() => _marcadores.Chamadas == 1, "a primeira chamada nao comecou");
        await Task.Delay(50);
        Assert.Equal(1, _marcadores.Chamadas); // a segunda espera a vez: uma operacao por vez

        liberar.SetResult();
        await EsperarAsync(() => _marcadores.Chamadas == 2 && _vm.AlternarMarcadorCommand.IsRunning == false, "a segunda chamada nao terminou");
        await EsperarAsync(() => _marcadores.Paginas(livro.Id).Count == 0 && _vm.ContagemDeMarcadores == 0, "o estado final deveria ser desmarcado");

        Assert.Empty(_vm.Marcadores);
        Assert.False(_vm.PaginaAtualMarcada);
    }

    [Fact]
    public async Task Alternar_usa_a_pagina_de_quando_foi_pedido_mesmo_que_o_leitor_role_enquanto_espera()
    {
        var livro = await AbrirLivroAsync();
        var liberar = new TaskCompletionSource();
        _marcadores.AntesDeResponder = () => liberar.Task;
        _viewer.Mudou(50);

        var tarefa = _vm.AlternarMarcadorAsync();
        _viewer.Mudou(51); // rolou antes de o banco responder
        liberar.SetResult();
        await tarefa;

        Assert.Equal([50], _marcadores.Paginas(livro.Id));
        Assert.Equal(51, _vm.PaginaAtual);
        Assert.False(_vm.PaginaAtualMarcada); // a p. 51 nao tem marcador
    }

    [Fact]
    public async Task Falha_ao_alternar_deixa_a_lista_como_estava_e_expoe_o_erro_ate_a_proxima_operacao_boa()
    {
        await AbrirLivroAsync(340, 10);
        _marcadores.Recusar = () => Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar));

        await _vm.AlternarMarcadorCommand.ExecuteAsync(null);

        Assert.Equal([10], Paginas);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, _vm.ErroDeMarcador!.Value.Codigo);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado); // o erro de marcador nao derruba a leitura

        _marcadores.Recusar = null;
        await _vm.AlternarMarcadorCommand.ExecuteAsync(null);

        Assert.Equal([1, 10], Paginas);
        Assert.Null(_vm.ErroDeMarcador);
    }

    [Fact]
    public async Task Pagina_invalida_recusada_pelo_caso_de_uso_vira_erro_tipado()
    {
        await AbrirLivroAsync();
        _marcadores.Recusar = () => Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Marcadores.PaginaInvalida));

        await _vm.AlternarMarcadorCommand.ExecuteAsync(null);

        Assert.Equal("marcador_pagina_invalida", _vm.ErroDeMarcador!.Value.Codigo.Valor);
        Assert.Empty(_vm.Marcadores);
    }

    [Fact]
    public async Task Fora_do_estado_Lendo_alternar_nao_faz_nada_e_o_comando_fica_desabilitado()
    {
        Assert.False(_vm.AlternarMarcadorCommand.CanExecute(null)); // ocioso
        await _vm.AlternarMarcadorAsync();

        var livro = _abrir.Semear();
        _viewer.AoAbrir = async (_, ct) =>
        {
            await new TaskCompletionSource().Task.WaitAsync(ct);
            return Resultado<Alexandria.Desktop.Viewer.AberturaDoDocumento>.Ok(new Alexandria.Desktop.Viewer.AberturaDoDocumento(340));
        };
        var abrindo = _vm.AbrirAsync(livro.Id);
        await EsperarAsync(() => _viewer.Pedidos.Count == 1, "o viewer nao recebeu o abrir");
        Assert.Equal(EstadoDoLeitor.Abrindo, _vm.Estado);
        Assert.False(_vm.AlternarMarcadorCommand.CanExecute(null));
        await _vm.AlternarMarcadorAsync();

        await _vm.VoltarAsync();
        await abrindo;

        Assert.Equal(0, _marcadores.Chamadas);
    }

    [Fact]
    public async Task O_estado_do_botao_acompanha_a_abertura_e_o_fechamento()
    {
        var mudancas = 0;
        _vm.AlternarMarcadorCommand.CanExecuteChanged += (_, _) => mudancas++;

        await AbrirLivroAsync();
        Assert.True(_vm.AlternarMarcadorCommand.CanExecute(null));
        await _vm.VoltarAsync();

        Assert.False(_vm.AlternarMarcadorCommand.CanExecute(null));
        Assert.True(mudancas >= 2);
    }

    [Fact]
    public async Task Voltar_com_alternar_em_andamento_descarta_a_resposta_e_nao_suja_a_proxima_tela()
    {
        await AbrirLivroAsync();
        var liberar = new TaskCompletionSource();
        _marcadores.AntesDeResponder = () => liberar.Task;
        var tarefa = _vm.AlternarMarcadorAsync();
        await EsperarAsync(() => _marcadores.Chamadas == 1, "a chamada nao comecou");

        await _vm.VoltarAsync();
        liberar.SetResult();
        await tarefa;

        Assert.Empty(_vm.Marcadores);
        Assert.Equal(0, _vm.ContagemDeMarcadores);
        Assert.Equal(EstadoDoLeitor.Ocioso, _vm.Estado);
    }

    // ---------- sincronizar com a posicao ----------

    [Fact]
    public async Task Rolar_para_uma_pagina_marcada_acende_o_icone_e_sair_dela_apaga()
    {
        await AbrirLivroAsync(340, 97, 112);
        var avisos = new List<bool>();
        ((INotifyPropertyChanged)_vm).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LeitorViewModel.PaginaAtualMarcada))
            {
                avisos.Add(_vm.PaginaAtualMarcada);
            }
        };

        _viewer.Mudou(97);
        Assert.True(_vm.PaginaAtualMarcada);
        Assert.Equal(97, _vm.Marcadores.Single(m => m.EhPaginaAtual).Pagina);

        _viewer.Mudou(100, fracao: 0.4);
        Assert.False(_vm.PaginaAtualMarcada);
        Assert.DoesNotContain(_vm.Marcadores, m => m.EhPaginaAtual);

        _viewer.Mudou(112);
        Assert.True(_vm.PaginaAtualMarcada);
        Assert.Equal([true, false, true], avisos);
    }

    [Fact]
    public async Task A_regua_acompanha_a_posicao_do_viewer_inclusive_a_restaurada()
    {
        await AbrirLivroAsync();

        _viewer.Mudou(170);
        Assert.Equal(170, _vm.Regua.PaginaAtual);
        Assert.Equal(169d / 339d, _vm.Regua.PosicaoAtual, precision: 12);

        _viewer.Restaurou(340);
        Assert.Equal(1d, _vm.Regua.PosicaoAtual);
        Assert.Equal("Posição: página 340 de 340", _vm.Regua.NomeParaLeitorDeTela);
    }

    [Fact]
    public async Task O_total_de_paginas_que_o_viewer_confirma_vale_para_a_regua()
    {
        var livro = _abrir.Semear(totalPaginas: 340);
        _viewer.TotalDePaginas = 12; // o PDF real tem 12 paginas
        _marcadores.Semear(livro.Id, 7);
        _marcadores.Semear(livro.Id, 300); // fora do que o viewer abriu: a regua ignora

        await _vm.AbrirAsync(livro.Id);

        Assert.Equal(12, _vm.Regua.TotalPaginas);
        Assert.Equal([7], _vm.Regua.Marcas.Select(m => m.Pagina));
        Assert.Equal([7], Paginas);                                           // o painel mostra so o que existe neste PDF
        Assert.Equal([300], _vm.MarcadoresForaDoLivro.Select(m => m.Pagina)); // e o outro vai para "Fora do livro" (E3-5, DATA-MODEL 7.5)
        Assert.Equal(2, _vm.ContagemDeMarcadores);
    }

    [Fact]
    public async Task Marcador_da_pagina_1_e_do_fim_ficam_nas_pontas_da_regua()
    {
        await AbrirLivroAsync(340, 1, 340);

        Assert.Equal([0d, 1d], _vm.Regua.Marcas.Select(m => m.Posicao));
        Assert.True(_vm.PaginaAtualMarcada);
    }

    // ---------- ir para / excluir ----------

    [Fact]
    public async Task Clicar_no_item_do_painel_vai_para_a_pagina_do_marcador()
    {
        await AbrirLivroAsync(340, 97, 197);

        await _vm.IrParaMarcadorCommand.ExecuteAsync(_vm.Marcadores[1]);

        Assert.Equal([197], _viewer.PaginasPedidas);
    }

    [Fact]
    public async Task Ir_para_marcador_com_item_nulo_ou_fora_de_Lendo_nao_faz_nada()
    {
        await _vm.IrParaMarcadorAsync(null);
        await AbrirLivroAsync(340, 97);
        await _vm.IrParaMarcadorAsync(null);
        var item = _vm.Marcadores.Single();
        await _vm.VoltarAsync();

        await _vm.IrParaMarcadorAsync(item);

        Assert.Empty(_viewer.PaginasPedidas);
    }

    [Fact]
    public async Task Excluir_remove_o_item_atualiza_contagem_icone_e_regua()
    {
        var livro = await AbrirLivroAsync(340, 1, 50);
        Assert.True(_vm.PaginaAtualMarcada);

        await _vm.ExcluirMarcadorCommand.ExecuteAsync(_vm.Marcadores[0]); // p. 1, a pagina atual

        Assert.Equal([50], Paginas);
        Assert.False(_vm.PaginaAtualMarcada);
        Assert.Equal(1, _vm.ContagemDeMarcadores);
        Assert.Equal([50], _vm.Regua.Marcas.Select(m => m.Pagina));
        Assert.Equal([50], _marcadores.Paginas(livro.Id));
    }

    [Fact]
    public async Task Excluir_duas_vezes_o_mesmo_item_e_idempotente()
    {
        await AbrirLivroAsync(340, 10, 20);
        var item = _vm.Marcadores[0];

        await _vm.ExcluirMarcadorCommand.ExecuteAsync(item);
        await _vm.ExcluirMarcadorCommand.ExecuteAsync(item);

        Assert.Equal([20], Paginas);
        Assert.Null(_vm.ErroDeMarcador);
    }

    [Fact]
    public async Task Excluir_com_falha_mantem_a_lista_e_expoe_o_erro()
    {
        await AbrirLivroAsync(340, 10);
        _marcadores.Recusar = () => Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar));

        await _vm.ExcluirMarcadorCommand.ExecuteAsync(_vm.Marcadores[0]);

        Assert.Equal([10], Paginas);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, _vm.ErroDeMarcador!.Value.Codigo);
    }

    [Fact]
    public async Task Excluir_com_item_nulo_nao_faz_nada()
    {
        await AbrirLivroAsync(340, 10);

        await _vm.ExcluirMarcadorAsync(null);

        Assert.Equal(0, _marcadores.Chamadas);
    }

    // ---------- clique na regua ----------

    [Theory]
    [InlineData(0d, 1)]
    [InlineData(1d, 340)]
    [InlineData(0.5, 171)]
    [InlineData(-3d, 1)]
    [InlineData(4d, 340)]
    public async Task Clicar_no_trilho_da_regua_vai_para_a_pagina_da_coordenada(double posicao, int paginaEsperada)
    {
        await AbrirLivroAsync();

        await _vm.IrParaPosicaoDaReguaAsync(posicao);

        Assert.Equal([paginaEsperada], _viewer.PaginasPedidas);
    }

    [Fact]
    public async Task Clicar_na_regua_sem_livro_ou_com_coordenada_invalida_nao_faz_nada()
    {
        await _vm.IrParaPosicaoDaReguaAsync(0.5); // ocioso
        await AbrirLivroAsync();

        await _vm.IrParaPosicaoDaReguaAsync(double.NaN);

        Assert.Empty(_viewer.PaginasPedidas);
    }

    [Fact]
    public async Task Clicar_numa_marca_da_regua_vai_para_a_pagina_da_marca()
    {
        await AbrirLivroAsync(340, 97, 197);

        await _vm.IrParaMarcaDaReguaAsync(_vm.Regua.Marcas[1]);

        Assert.Equal([197], _viewer.PaginasPedidas);
        Assert.Equal("p. 197 · Marcador · clique para ir", _vm.Regua.Marcas[1].Dica);
    }

    [Fact]
    public async Task Livro_de_uma_pagina_clicar_no_trilho_vai_para_a_pagina_1()
    {
        _viewer.TotalDePaginas = 1;
        await AbrirLivroAsync(totalPaginas: 1);

        await _vm.IrParaPosicaoDaReguaAsync(0.9);

        Assert.Equal([1], _viewer.PaginasPedidas);
    }

    [Fact]
    public async Task Contagens_notificam_o_resumo_do_painel()
    {
        await AbrirLivroAsync();
        var avisos = new List<string?>();
        ((INotifyPropertyChanged)_vm).PropertyChanged += (_, e) => avisos.Add(e.PropertyName);

        await _vm.AlternarMarcadorCommand.ExecuteAsync(null);

        Assert.Contains(nameof(LeitorViewModel.ContagemDeMarcadores), avisos);
        Assert.Contains(nameof(LeitorViewModel.ResumoDasContagens), avisos);
        Assert.Contains(nameof(LeitorViewModel.Regua), avisos);
        Assert.Equal("Marcadores 1 · Destaques 0 · Notas 0", _vm.ResumoDasContagens);
    }
}
