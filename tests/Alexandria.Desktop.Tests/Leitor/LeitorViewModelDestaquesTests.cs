using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Destaques no LeitorViewModel (E4-2): carregar ao abrir, destacar (Ctrl+H e barra), falha mantendo a selecao, Esc, clique.</summary>
public sealed class LeitorViewModelDestaquesTests
{
    private readonly Registro _registro = new();
    private readonly RelogioManual _relogio = new();
    private readonly ViewerFalso _viewer;
    private readonly AbrirEmMemoria _abrir;
    private readonly DestaquesFalsos _destaques = new();
    private readonly LeitorViewModel _vm;

    public LeitorViewModelDestaquesTests()
    {
        var salvar = new SalvarEmMemoria(_registro);
        var marcadores = new MarcadoresEmMemoria(_registro);
        _abrir = new AbrirEmMemoria(salvar, marcadores);
        _viewer = new ViewerFalso(_registro);
        var colaboradores = new ColaboradoresDoLeitor { CriarDestaque = _destaques, ListarDestaques = _destaques, ExcluirDestaque = _destaques };
        _vm = new LeitorViewModel(_abrir, salvar, marcadores, marcadores, new JanelaFalsa(_registro, _viewer), new ShellFalso(_registro), _relogio, NullLoggerFactory.Instance, colaboradores: colaboradores);
    }

    private static PaginaSelecionada Pagina(int n, string citacao = "texto") => new(n, [new RetanguloNormalizado(0.1, 0.2, 0.5, 0.25)], citacao);

    private static SelecaoDoLeitor Completa(params PaginaSelecionada[] paginas) => new(true, paginas, false);

    private static Destaque Existente(LivroId livro, int pagina) =>
        Destaque.Novo(livro, new NumeroPagina(pagina), [new RetanguloNormalizado(0.1, 0.2, 0.5, 0.25)], "x", DateTimeOffset.UnixEpoch);

    private async Task<LivroId> AbrirAsync()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        return livro.Id;
    }

    [Fact]
    public async Task Ao_abrir_carrega_os_destaques_e_manda_definirDestaques_ao_viewer()
    {
        var livro = _abrir.Semear();
        _destaques.Lista = [Existente(livro.Id, 3), Existente(livro.Id, 8)];

        await _vm.AbrirAsync(livro.Id);

        Assert.Equal(2, _vm.Destaques.Count);
        Assert.Equal(2, _vm.ContagemDeDestaques);
        Assert.Equal(["definir:2"], _viewer.OperacoesDeDestaque);
        Assert.Equal([3, 8], _viewer.DestaquesDesenhados.Select(d => d.Pagina));
    }

    [Fact]
    public async Task Falha_ao_ler_os_destaques_nao_derruba_a_leitura()
    {
        _destaques.FalharAoListar = true;

        await AbrirAsync();

        Assert.Empty(_vm.Destaques);
        Assert.Empty(_viewer.OperacoesDeDestaque);
    }

    [Fact]
    public async Task Destacar_com_a_selecao_atual_grava_desenha_limpa_a_selecao_e_conta()
    {
        await AbrirAsync();
        _viewer.Selecionou(Completa(Pagina(3), Pagina(4)));

        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);

        Assert.Equal(2, _destaques.Criacoes.Single().Count);
        Assert.Equal(2, _vm.Destaques.Count);
        Assert.Equal(2, _vm.ContagemDeDestaques);
        Assert.Equal(["definir:0", "adicionar:3", "adicionar:4"], _viewer.OperacoesDeDestaque);
        Assert.False(_vm.TemSelecao);
        Assert.Equal(1, _viewer.SelecoesLimpas);
        Assert.Null(_vm.ErroDeAnotacao);
    }

    [Fact]
    public async Task A_acao_da_barra_do_viewer_destaca_a_selecao_que_veio_na_mensagem()
    {
        await AbrirAsync();
        _viewer.Selecionou(Completa(Pagina(3, "velha")));

        _viewer.AcionouASelecao(new AcaoDaSelecao(AcaoDeSelecao.Destacar, Completa(Pagina(9, "da mensagem"))));
        await _destaques.EsperarCriacaoAsync();

        Assert.Equal(9, _destaques.Criacoes.Single().Single().Pagina.Valor);
        Assert.Equal("da mensagem", _destaques.Criacoes.Single().Single().Citacao);
    }

    [Fact]
    public async Task Ctrl_H_pelo_atalho_do_viewer_destaca_a_selecao_atual_e_sem_selecao_nao_faz_nada()
    {
        await AbrirAsync();

        _viewer.Atalho("Ctrl+H");
        await Task.Delay(50);
        Assert.Empty(_destaques.Criacoes);

        _viewer.Selecionou(Completa(Pagina(5)));
        _viewer.Atalho("Ctrl+H");
        await _destaques.EsperarCriacaoAsync();
        Assert.Single(_destaques.Criacoes);
    }

    [Fact]
    public async Task Selecao_incompleta_nunca_e_gravada()
    {
        await AbrirAsync();
        _viewer.Selecionou(new SelecaoDoLeitor(true, [Pagina(3), Pagina(9)], true));

        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);
        _viewer.Atalho("Ctrl+H");
        await Task.Delay(50);

        Assert.Empty(_destaques.Criacoes);
        Assert.True(_vm.TemSelecao);
    }

    [Fact]
    public async Task Selecao_incompleta_sem_nenhuma_pagina_descrita_tambem_nunca_e_gravada()
    {
        await AbrirAsync();
        _viewer.Selecionou(new SelecaoDoLeitor(true, [], true));

        Assert.True(_vm.TemSelecao);
        Assert.True(_vm.Incompleta);
        Assert.False(_vm.PodeGravarSelecao);
        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);
        _viewer.Atalho("Ctrl+H");
        _viewer.Atalho("Ctrl+J");
        _viewer.AcionouASelecao(new AcaoDaSelecao(AcaoDeSelecao.Destacar, new SelecaoDoLeitor(true, [], true)));
        await Task.Delay(50);

        Assert.Empty(_destaques.Criacoes);
    }

    [Fact]
    public async Task Ctrl_H_que_espera_na_fila_nao_grava_se_o_viewer_informou_selecao_incompleta_enquanto_esperava()
    {
        // Corrida do E4-4 (evento de selecao atrasado / selecao que cresce): a gravacao anterior segura a fila; enquanto isso a selecao
        // que o comando pegou vira incompleta (3 paginas). Ao chegar a vez, a velha NAO pode ser gravada.
        await AbrirAsync();
        _viewer.Selecionou(Completa(Pagina(3), Pagina(4)));
        _destaques.Portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _destaques.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;   // a 1a falha, para a selecao nao ser limpa por sucesso

        var primeira = _vm.DestacarSelecaoAsync();
        await _destaques.EsperarCriacaoAsync();
        var segunda = _vm.DestacarSelecaoAsync();   // pegou a selecao completa; espera a fila
        await Task.Delay(40);
        _viewer.Selecionou(new SelecaoDoLeitor(true, [Pagina(3), Pagina(9)], true));
        _destaques.Portao.SetResult();
        await primeira;
        await segunda;

        Assert.Single(_destaques.Criacoes);   // so a 1a tentativa (que falhou); a 2a nao gravou a descricao velha
        Assert.Empty(_vm.Destaques);
    }

    [Fact]
    public async Task Ctrl_H_que_espera_na_fila_nao_grava_se_a_selecao_foi_limpa_ou_trocada_enquanto_esperava()
    {
        await AbrirAsync();
        _viewer.Selecionou(Completa(Pagina(3)));
        _destaques.Portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _destaques.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        var primeira = _vm.DestacarSelecaoAsync();
        await _destaques.EsperarCriacaoAsync();
        var segunda = _vm.DestacarSelecaoAsync();
        await Task.Delay(40);

        _viewer.Selecionou(Completa(Pagina(8, "outra"))); // outra selecao, tambem inteira: a velha (p. 3) nao vale mais
        _destaques.Portao.SetResult();
        await primeira;
        await segunda;

        Assert.Single(_destaques.Criacoes);
    }

    [Fact]
    public async Task A_acao_da_barra_nao_e_barrada_pela_selecao_do_estado_que_ficou_velha()
    {
        // O clique no botao traz a selecao calculada NA HORA do clique no viewer: vale mesmo que o estado do host ainda seja o anterior.
        await AbrirAsync();
        _viewer.Selecionou(new SelecaoDoLeitor(true, [Pagina(3), Pagina(9)], true));

        _viewer.AcionouASelecao(new AcaoDaSelecao(AcaoDeSelecao.Destacar, Completa(Pagina(3), Pagina(4))));
        await _destaques.EsperarCriacaoAsync();

        Assert.Equal([3, 4], _destaques.Criacoes.Single().Select(t => t.Pagina.Valor));
    }

    [Fact]
    public async Task Falha_ao_gravar_mantem_a_selecao_mostra_o_aviso_e_nao_desenha()
    {
        await AbrirAsync();
        _destaques.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        _viewer.Selecionou(Completa(Pagina(3)));

        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);

        Assert.True(_vm.TemSelecao);
        Assert.Equal(0, _viewer.SelecoesLimpas);
        Assert.NotNull(_vm.ErroDeAnotacao);
        Assert.Contains("destaque", _vm.AvisoDeAnotacao!.Completo, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_vm.Destaques);
        Assert.DoesNotContain("adicionar:3", _viewer.OperacoesDeDestaque);

        // Tentar de novo (agora sem falha) funciona sem refazer a selecao e some o aviso.
        _destaques.Falha = null;
        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);
        Assert.Single(_vm.Destaques);
        Assert.Null(_vm.ErroDeAnotacao);
        Assert.False(_vm.TemSelecao);
    }

    [Fact]
    public async Task Destacar_o_que_ja_estava_destacado_e_sucesso_sem_novo_desenho_e_limpa_a_selecao()
    {
        await AbrirAsync();
        _destaques.SoRepetidos = true;
        _viewer.Selecionou(Completa(Pagina(3)));

        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);

        Assert.Empty(_vm.Destaques);
        Assert.Equal(["definir:0"], _viewer.OperacoesDeDestaque);
        Assert.False(_vm.TemSelecao);
        Assert.Null(_vm.ErroDeAnotacao);
    }

    [Fact]
    public async Task Esc_com_selecao_limpa_a_selecao_e_so_o_proximo_Esc_volta()
    {
        await AbrirAsync();
        _viewer.Selecionou(Completa(Pagina(3)));

        _viewer.Atalho("Escape");
        await Task.Delay(50);

        Assert.False(_vm.TemSelecao);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);

        _viewer.Atalho("Escape");
        await Task.Delay(100);
        Assert.NotEqual(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    [Fact]
    public async Task Clique_num_destaque_conhecido_dispara_o_evento_e_id_desconhecido_e_ignorado()
    {
        var livro = _abrir.Semear();
        var conhecido = Existente(livro.Id, 3);
        _destaques.Lista = [conhecido];
        await _vm.AbrirAsync(livro.Id);
        var recebidos = new List<Guid>();
        _vm.DestaqueClicado += (_, id) => recebidos.Add(id);

        _viewer.ClicouNoDestaque(conhecido.Id);
        _viewer.ClicouNoDestaque(Guid.NewGuid());

        Assert.Equal([conhecido.Id], recebidos);
    }

    [Fact]
    public async Task Excluir_destaque_atualiza_a_lista_e_manda_removerDestaque()
    {
        var livro = _abrir.Semear();
        var d = Existente(livro.Id, 3);
        _destaques.Lista = [d];
        await _vm.AbrirAsync(livro.Id);

        var ok = await _vm.ExcluirDestaqueAsync(d.Id);

        Assert.True(ok);
        Assert.Empty(_vm.Destaques);
        Assert.Contains("remover", _viewer.OperacoesDeDestaque);
        Assert.Empty(_viewer.DestaquesDesenhados);
    }

    [Fact]
    public async Task Excluir_destaque_com_falha_do_banco_diz_que_ele_continua_no_livro_e_nada_muda()
    {
        var livro = _abrir.Semear();
        var d = Existente(livro.Id, 3);
        _destaques.Lista = [d];
        await _vm.AbrirAsync(livro.Id);
        _destaques.FalhaAoExcluir = CodigosDeErro.Persistencia.FalhaAoGravar;

        var ok = await _vm.ExcluirDestaqueAsync(d.Id);

        Assert.False(ok);
        Assert.Equal("Não deu para excluir o destaque. Ele continua no livro.", _vm.AvisoDeAnotacao!.Completo);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, _vm.ErroDeAnotacao!.Value.Codigo);
        Assert.Single(_vm.Destaques); // a lista, a contagem e a pagina seguem iguais
        Assert.Equal(1, _vm.ContagemDeDestaques);
        Assert.DoesNotContain("remover", _viewer.OperacoesDeDestaque);
        Assert.Single(_viewer.DestaquesDesenhados);
    }

    [Fact]
    public async Task Excluir_destaque_que_nao_existe_mais_diz_que_a_lista_foi_atualizada()
    {
        var livro = _abrir.Semear();
        var d = Existente(livro.Id, 3);
        _destaques.Lista = [d];
        await _vm.AbrirAsync(livro.Id);
        _destaques.FalhaAoExcluir = CodigosDeErro.Notas.DestaqueNaoEncontrado;

        var ok = await _vm.ExcluirDestaqueAsync(d.Id);

        Assert.False(ok);
        Assert.Equal("Este destaque não existe mais. A lista foi atualizada.", _vm.AvisoDeAnotacao!.Completo);
    }

    [Fact]
    public async Task Excluir_destaque_de_livro_que_sumiu_diz_que_nada_foi_alterado()
    {
        var livro = _abrir.Semear();
        var d = Existente(livro.Id, 3);
        _destaques.Lista = [d];
        await _vm.AbrirAsync(livro.Id);
        _destaques.FalhaAoExcluir = CodigosDeErro.Catalogo.LivroNaoEncontrado;

        Assert.False(await _vm.ExcluirDestaqueAsync(d.Id));

        Assert.Equal("Este livro não está mais na biblioteca. Nada foi alterado.", _vm.AvisoDeAnotacao!.Completo);
    }

    [Fact]
    public async Task Excluir_sem_livro_aberto_nao_chama_o_banco()
    {
        Assert.False(await _vm.ExcluirDestaqueAsync(Guid.NewGuid()));

        Assert.Equal(0, _destaques.Exclusoes);
        Assert.Null(_vm.AvisoDeAnotacao);
    }

    [Fact]
    public async Task Viewer_que_recusa_remover_nao_desfaz_a_exclusao_nem_mostra_aviso_e_o_destaque_some_ao_reabrir()
    {
        var livro = _abrir.Semear();
        var d = Existente(livro.Id, 3);
        _destaques.Lista = [d];
        await _vm.AbrirAsync(livro.Id);
        _viewer.RecusarDestaques = true; // so o removerDestaque vem agora

        var ok = await _vm.ExcluirDestaqueAsync(d.Id);

        Assert.True(ok); // o banco excluiu: o painel mostra a lista nova
        Assert.Empty(_vm.Destaques);
        Assert.Equal(0, _vm.ContagemDeDestaques);
        Assert.Null(_vm.AvisoDeAnotacao); // o desenho aprovado nao tem texto para isso: a falha vai para o log
        Assert.Null(_vm.ErroDeAnotacao);
        Assert.Contains("remover", _viewer.OperacoesDeDestaque);
        Assert.Single(_viewer.DestaquesDesenhados); // o desenho ainda esta na pagina ate o livro ser reaberto...

        _viewer.RecusarDestaques = false;
        await _vm.AbrirAsync(livro.Id);

        Assert.Empty(_viewer.DestaquesDesenhados); // ...e ao reabrir a carga le o banco (a verdade) e a pagina fica coerente com o painel
        Assert.Empty(_vm.Destaques);
    }

    [Fact]
    public async Task Viewer_que_lanca_ao_remover_nao_faz_a_exclusao_lancar_nem_volta_atras()
    {
        var livro = _abrir.Semear();
        var d = Existente(livro.Id, 3);
        _destaques.Lista = [d];
        await _vm.AbrirAsync(livro.Id);
        _viewer.ExcecaoAoRemoverDestaque = new InvalidOperationException("viewer sumiu");

        var ok = await _vm.ExcluirDestaqueAsync(d.Id);

        Assert.True(ok);
        Assert.Empty(_vm.Destaques);
        Assert.Null(_vm.AvisoDeAnotacao);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    [Fact]
    public async Task Os_destaques_zeram_ao_abrir_outro_livro()
    {
        var livro = _abrir.Semear();
        _destaques.Lista = [Existente(livro.Id, 3)];
        await _vm.AbrirAsync(livro.Id);
        Assert.Single(_vm.Destaques);

        _destaques.Lista = [];
        await _vm.AbrirAsync(_abrir.Semear().Id);

        Assert.Empty(_vm.Destaques);
    }

    [Fact]
    public async Task Acao_do_viewer_fora_do_estado_Lendo_e_ignorada()
    {
        _viewer.AcionouASelecao(new AcaoDaSelecao(AcaoDeSelecao.Destacar, Completa(Pagina(3))));
        await Task.Delay(50);

        Assert.Empty(_destaques.Criacoes);
    }

    private sealed class DestaquesFalsos : ICriarDestaque, IListarDestaquesDoLivro, IExcluirDestaque
    {
        private readonly SemaphoreSlim _sinal = new(0);

        public IReadOnlyList<Destaque> Lista { get; set; } = [];

        public bool FalharAoListar { get; set; }

        public bool SoRepetidos { get; set; }

        public CodigoErro? Falha { get; set; }

        public CodigoErro? FalhaAoExcluir { get; set; }

        public int Exclusoes { get; private set; }

        public List<IReadOnlyList<TrechoParaDestacar>> Criacoes { get; } = [];

        /// <summary>Se definido, cada gravacao espera por ele (depois de registrada): segura a fila para o teste de corrida.</summary>
        public TaskCompletionSource? Portao { get; set; }

        public async Task EsperarCriacaoAsync() => await _sinal.WaitAsync(TimeSpan.FromSeconds(5));

        public async Task<Resultado<ResultadoDoDestaque>> ExecutarAsync(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, CancellationToken ct)
        {
            Criacoes.Add(trechos);
            _sinal.Release();
            if (Portao is { } portao)
            {
                await portao.Task;
            }

            return Gravar(livro, trechos);
        }

        private Resultado<ResultadoDoDestaque> Gravar(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos)
        {
            if (Falha is { } codigo)
            {
                return Resultado<ResultadoDoDestaque>.Falha(CodigosDeErro.ErroPadrao(codigo));
            }

            if (SoRepetidos)
            {
                return Resultado<ResultadoDoDestaque>.Ok(new ResultadoDoDestaque([], trechos.Count, Lista.Count));
            }

            var criados = trechos.Select(t => Destaque.Novo(livro, t.Pagina, t.Retangulos, t.Citacao, DateTimeOffset.UnixEpoch)).ToList();
            Lista = [.. Lista, .. criados];
            return Resultado<ResultadoDoDestaque>.Ok(new ResultadoDoDestaque(criados, 0, Lista.Count));
        }

        Task<Resultado<DestaquesDoLivro>> IListarDestaquesDoLivro.ExecutarAsync(LivroId livro, CancellationToken ct) =>
            Task.FromResult(FalharAoListar
                ? Resultado<DestaquesDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer))
                : Resultado<DestaquesDoLivro>.Ok(new DestaquesDoLivro(Lista)));

        Task<Resultado<DestaquesDoLivro>> IExcluirDestaque.ExecutarAsync(LivroId livro, Guid destaqueId, CancellationToken ct)
        {
            Exclusoes++;
            if (FalhaAoExcluir is { } codigo)
            {
                return Task.FromResult(Resultado<DestaquesDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo)));
            }

            Lista = Lista.Where(d => d.Id != destaqueId).ToList();
            return Task.FromResult(Resultado<DestaquesDoLivro>.Ok(new DestaquesDoLivro(Lista)));
        }
    }
}
