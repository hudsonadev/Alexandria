using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// Notas no LeitorViewModel (E4-3), com casos de uso REAIS e SQLite REAL numa pasta temporaria (nada em %LocalAppData%) e viewer falso:
/// Anotar (barra e Ctrl+J), nota de pagina, autosave com relogio manual, Pronto e nota vazia, exclusao com confirmacao, destaque
/// excluido, falha de gravacao sem perder texto, erros em faixa propria, pino, sair e reabrir.
/// </summary>
public sealed class LeitorViewModelNotasTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "alexandria-notas-vm-" + Guid.NewGuid().ToString("N"));
    private readonly FabricaDeConexaoSqlite _fabrica;
    private readonly Registro _registro = new();
    private readonly RelogioManual _relogio = new();
    private readonly ViewerFalso _viewer;
    private readonly SalvarEmMemoria _salvar;
    private readonly AbrirEmMemoria _abrir;
    private readonly AtualizarComFalha _atualizar;
    private readonly ColaboradoresDoLeitor _colaboradores;
    private readonly LeitorViewModel _vm;

    public LeitorViewModelNotasTests()
    {
        Directory.CreateDirectory(_pasta);
        _fabrica = new FabricaDeConexaoSqlite(Path.Combine(_pasta, "alexandria.db"));
        new MigradorDeBanco(_fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();
        _salvar = new SalvarEmMemoria(_registro);
        var marcadores = new MarcadoresEmMemoria(_registro);
        _abrir = new AbrirEmMemoria(_salvar, marcadores);
        _viewer = new ViewerFalso(_registro);
        var escrita = new FabricaDeUnidadeDeTrabalho(_fabrica);
        _atualizar = new AtualizarComFalha(new AtualizarNota(escrita, TimeProvider.System, NullLogger<AtualizarNota>.Instance));
        _colaboradores = new ColaboradoresDoLeitor
        {
            CriarDestaque = new CriarDestaque(escrita, TimeProvider.System, NullLogger<CriarDestaque>.Instance),
            ListarDestaques = new ListarDestaquesDoLivro(new ConsultasDeLivros(_fabrica), new ConsultasDeDestaques(_fabrica), NullLogger<ListarDestaquesDoLivro>.Instance),
            ExcluirDestaque = new ExcluirDestaque(escrita, NullLogger<ExcluirDestaque>.Instance),
            CriarNota = new CriarNota(escrita, TimeProvider.System, NullLogger<CriarNota>.Instance),
            AtualizarNota = _atualizar,
            ExcluirNota = new ExcluirNota(escrita, NullLogger<ExcluirNota>.Instance),
            ListarNotas = new ListarNotasDoLivro(new ConsultasDeLivros(_fabrica), new ConsultasDeNotas(_fabrica), NullLogger<ListarNotasDoLivro>.Instance),
        };
        _vm = NovoVm(_viewer);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_pasta, true);
        }
        catch (IOException)
        {
            // pasta temporaria: o proximo ciclo do sistema limpa
        }
    }

    private LeitorViewModel NovoVm(ViewerFalso viewer) =>
        new(_abrir, _salvar, new MarcadoresEmMemoria(_registro), new MarcadoresEmMemoria(_registro), new JanelaFalsa(_registro, viewer), new ShellFalso(_registro), _relogio, NullLoggerFactory.Instance, colaboradores: _colaboradores);

    private static PaginaSelecionada Pagina(int n, string citacao = "texto selecionado") => new(n, [new RetanguloNormalizado(0.1, 0.2, 0.5, 0.25)], citacao);

    private static SelecaoDoLeitor Completa(params PaginaSelecionada[] paginas) => new(true, paginas, false);

    private async Task<Livro> AbrirAsync(int pagina = 3)
    {
        var livro = _abrir.Semear();
        await using (var trabalho = await new FabricaDeUnidadeDeTrabalho(_fabrica).CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }

        await _vm.AbrirAsync(livro.Id);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        _viewer.Mudou(pagina);
        return livro;
    }

    private string? CorpoNoBanco(Guid notaId)
    {
        using var c = _fabrica.Abrir();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT body FROM note WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", notaId.ToString("D"));
        return cmd.ExecuteScalar() as string;
    }

    private int LinhasNoBanco(string tabela)
    {
        using var c = _fabrica.Abrir();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {tabela}";
        return Convert.ToInt32(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task EsperarAsync(Func<bool> condicao, string motivo)
    {
        for (var i = 0; i < 500 && !condicao(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condicao(), motivo);
    }

    private async Task<NotaDoPainel> AnotarAsync(int pagina = 5, string citacao = "trecho")
    {
        _viewer.Selecionou(Completa(Pagina(pagina, citacao)));
        await _vm.AnotarSelecaoCommand.ExecuteAsync(null);
        return Assert.Single(_vm.Notas, n => n.Pagina == pagina);
    }

    // ---------- criar ----------

    [Fact]
    public async Task Anotar_cria_destaque_e_nota_abre_a_nota_em_edicao_desenha_o_pino_limpa_a_selecao_e_conta()
    {
        await AbrirAsync();

        var nota = await AnotarAsync(5, "trecho anotado");

        Assert.Same(nota, _vm.NotaEmEdicao);
        Assert.True(nota.EmEdicao);
        Assert.True(nota.Selecionada);
        Assert.Equal("trecho anotado", nota.Citacao);
        Assert.Equal("", nota.Corpo);
        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, nota.Estado);
        Assert.False(_vm.TemSelecao);
        Assert.Equal(1, _vm.ContagemDeNotas);
        Assert.Equal(1, _vm.ContagemDeDestaques);
        var destaque = Assert.Single(_vm.DestaquesNoPainel);
        Assert.Equal(nota.DestaqueId, destaque.Id);
        Assert.True(destaque.TemNota);
        Assert.Equal(nota.Id, destaque.NotaId);
        Assert.True(Assert.Single(_viewer.DestaquesDesenhados).TemNota);
        Assert.Equal("Nota criada na página 5.", _vm.AnuncioDoPainel);
        Assert.Null(_vm.ErroDeAnotacao);
    }

    [Fact]
    public async Task O_botao_Anotar_do_viewer_e_o_Ctrl_J_anotam_a_selecao_certa()
    {
        await AbrirAsync();
        _viewer.Selecionou(Completa(Pagina(3, "velha")));

        _viewer.AcionouASelecao(new AcaoDaSelecao(AcaoDeSelecao.Anotar, Completa(Pagina(9, "da mensagem"))));
        await EsperarAsync(() => _vm.Notas.Count == 1, "o botao Anotar nao criou a nota");
        Assert.Equal(9, _vm.Notas.Single().Pagina);
        _vm.Notas.Single().Corpo = "com texto, para nao ser descartada vazia";

        _viewer.Selecionou(Completa(Pagina(12, "pelo atalho")));
        _viewer.Atalho("Ctrl+J");
        await EsperarAsync(() => _vm.Notas.Count == 2, "o Ctrl+J nao criou a nota");
        Assert.Equal([9, 12], _vm.Notas.Select(n => n.Pagina));
    }

    [Fact]
    public async Task Ctrl_J_sem_selecao_ou_com_selecao_incompleta_nao_faz_nada()
    {
        await AbrirAsync();

        _viewer.Atalho("Ctrl+J");
        _viewer.Selecionou(new SelecaoDoLeitor(true, [Pagina(3), Pagina(9)], true));
        _viewer.Atalho("Ctrl+J");
        await Task.Delay(80);

        Assert.Empty(_vm.Notas);
        Assert.Equal(0, LinhasNoBanco("note"));
        Assert.Equal(0, LinhasNoBanco("highlight"));
        Assert.False(_vm.AnotarSelecaoCommand.CanExecute(null));
    }

    [Fact]
    public async Task Selecao_de_duas_paginas_cria_dois_destaques_e_uma_nota_na_pagina_da_primeira()
    {
        await AbrirAsync();
        _viewer.Selecionou(Completa(Pagina(7), Pagina(8)));

        await _vm.AnotarSelecaoCommand.ExecuteAsync(null);

        Assert.Equal(2, _vm.ContagemDeDestaques);
        Assert.Equal(7, Assert.Single(_vm.Notas).Pagina);
        Assert.Equal(2, _viewer.DestaquesDesenhados.Count);
        Assert.Single(_viewer.DestaquesDesenhados, d => d.TemNota);
    }

    [Fact]
    public async Task Anotar_o_que_ja_estava_destacado_liga_a_nota_ao_destaque_existente_e_avisa_o_viewer()
    {
        await AbrirAsync();
        _viewer.Selecionou(Completa(Pagina(4)));
        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);
        Assert.False(_viewer.DestaquesDesenhados.Single().TemNota);

        _viewer.Selecionou(Completa(Pagina(4)));
        await _vm.AnotarSelecaoCommand.ExecuteAsync(null);

        Assert.Equal(1, _vm.ContagemDeDestaques);
        Assert.Equal(_vm.Destaques.Single().Id, _vm.Notas.Single().DestaqueId);
        Assert.True(_viewer.DestaquesAtualizados.Single().TemNota);
    }

    [Fact]
    public async Task Nota_de_pagina_vale_na_pagina_atual_sem_destaque_e_abre_em_edicao()
    {
        await AbrirAsync(pagina: 21);

        await _vm.CriarNotaDePaginaCommand.ExecuteAsync(null);

        var nota = Assert.Single(_vm.Notas);
        Assert.Equal(21, nota.Pagina);
        Assert.True(nota.EhDePagina);
        Assert.Null(nota.Citacao);
        Assert.Same(nota, _vm.NotaEmEdicao);
        Assert.Empty(_vm.DestaquesNoPainel);
        Assert.Equal(0, _vm.ContagemDeDestaques);
        Assert.Equal(1, _vm.ContagemDeNotas);
        Assert.Empty(_viewer.DestaquesDesenhados);
    }

    [Fact]
    public async Task Nota_para_destaque_do_painel_sem_nota_liga_e_atualiza_o_pino()
    {
        await AbrirAsync();
        _viewer.Selecionou(Completa(Pagina(6)));
        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);
        var item = Assert.Single(_vm.DestaquesNoPainel);

        await _vm.CriarNotaDoDestaqueCommand.ExecuteAsync(item);

        Assert.True(item.TemNota);
        Assert.Equal(item.Id, _vm.NotaEmEdicao!.DestaqueId);
        Assert.True(_viewer.DestaquesAtualizados.Single().TemNota);
    }

    [Fact]
    public async Task Criar_nota_falha_em_faixa_propria_e_sem_tocar_no_aviso_de_marcador()
    {
        await AbrirAsync();
        using (var c = _fabrica.Abrir())
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TRIGGER barra_nota BEFORE INSERT ON note BEGIN SELECT RAISE(ABORT, 'falha de teste'); END";
            cmd.ExecuteNonQuery();
        }

        _viewer.Selecionou(Completa(Pagina(5)));
        await _vm.AnotarSelecaoCommand.ExecuteAsync(null);

        Assert.NotNull(_vm.ErroDeAnotacao);
        Assert.Contains("anotação", _vm.AvisoDeAnotacao!.Completo, StringComparison.OrdinalIgnoreCase);
        Assert.Null(_vm.ErroDeMarcador);
        Assert.Null(_vm.AvisoDeMarcador);
        Assert.True(_vm.TemSelecao); // a selecao continua para tentar de novo
        Assert.Empty(_vm.Notas);
        Assert.Equal(0, LinhasNoBanco("highlight"));

        _vm.ErroDeAnotacao = null;
        Assert.Null(_vm.AvisoDeAnotacao);
    }

    // ---------- editar, autosave, concluir ----------

    [Fact]
    public async Task Digitar_marca_Salvando_o_debounce_de_600_ms_grava_e_volta_a_Salvo()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();

        nota.Corpo = "primeira ideia";
        Assert.Equal(EstadoDeGravacaoDaNota.Salvando, nota.Estado);
        Assert.Equal("Salvando…", nota.TextoDoEstado);
        _relogio.Avancar(TimeSpan.FromMilliseconds(599));
        Assert.Equal("", CorpoNoBanco(nota.Id));

        _relogio.Avancar(TimeSpan.FromMilliseconds(1));
        await EsperarAsync(() => nota.Estado == EstadoDeGravacaoDaNota.Salvo, "o autosave nao gravou");

        Assert.Equal("primeira ideia", CorpoNoBanco(nota.Id));
        Assert.Equal("Salvo", nota.TextoDoEstado);
        Assert.Null(nota.TextoDoApoio);
    }

    [Fact]
    public async Task Pronto_grava_na_hora_fecha_a_edicao_e_a_nota_com_texto_permanece()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "texto";

        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);

        Assert.Equal("texto", CorpoNoBanco(nota.Id));
        Assert.Null(_vm.NotaEmEdicao);
        Assert.False(nota.EmEdicao);
        Assert.Single(_vm.Notas);
    }

    [Fact]
    public async Task Pronto_numa_nota_nova_que_continua_vazia_remove_a_nota_e_mantem_o_destaque()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "   \n ";

        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);

        Assert.Empty(_vm.Notas);
        Assert.Null(_vm.NotaEmEdicao);
        Assert.Equal(0, LinhasNoBanco("note"));
        Assert.Equal(1, LinhasNoBanco("highlight"));
        Assert.Equal(0, _vm.ContagemDeNotas);
        Assert.False(Assert.Single(_vm.DestaquesNoPainel).TemNota);
        Assert.False(_viewer.DestaquesAtualizados.Last().TemNota);
        Assert.Equal("Nota vazia da página 5 descartada.", _vm.AnuncioDoPainel);
    }

    [Fact]
    public async Task Nota_que_tinha_texto_e_foi_esvaziada_permanece_vazia_ao_concluir()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "algo";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        await _vm.EditarNotaCommand.ExecuteAsync(nota);

        nota.Corpo = "";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);

        Assert.Single(_vm.Notas);
        Assert.Equal("", CorpoNoBanco(nota.Id));
    }

    [Fact]
    public async Task Abrir_outra_nota_conclui_e_salva_a_anterior_e_descarta_a_anterior_se_estiver_vazia()
    {
        await AbrirAsync();
        var a = await AnotarAsync(3, "a");
        a.Corpo = "texto da A";
        var b = await AnotarAsync(8, "b");

        Assert.Same(b, _vm.NotaEmEdicao);
        Assert.False(a.EmEdicao);
        Assert.Equal("texto da A", CorpoNoBanco(a.Id));

        await _vm.EditarNotaCommand.ExecuteAsync(a); // b esta vazia e nunca teve texto: sai
        Assert.Same(a, _vm.NotaEmEdicao);
        Assert.DoesNotContain(b, _vm.Notas);
        Assert.Equal(1, LinhasNoBanco("note"));
    }

    [Fact]
    public async Task Texto_acima_do_limite_nunca_e_cortado_mostra_Nao_salvo_com_o_motivo_e_nada_e_gravado()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();

        nota.Corpo = new string('x', LimitesDeNota.CaracteresDoCorpo + 1);

        Assert.Equal(LimitesDeNota.CaracteresDoCorpo + 1, nota.Corpo.Length);
        Assert.Equal(EstadoDeGravacaoDaNota.NaoSalvo, nota.Estado);
        Assert.Contains("limite", nota.TextoDoApoio!, StringComparison.OrdinalIgnoreCase);
        Assert.Null(_vm.ErroDeAnotacao); // E7-5: o bloco "Nao salvo" da nota diz o motivo; sem faixa
        Assert.Equal("", CorpoNoBanco(nota.Id));

        nota.Corpo = "curto";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        Assert.Equal("curto", CorpoNoBanco(nota.Id));
        Assert.Null(_vm.ErroDeAnotacao);
    }

    // ---------- falha de gravacao ----------

    [Fact]
    public async Task Falha_ao_gravar_mantem_o_texto_mostra_Nao_salvo_Pronto_nao_fecha_e_a_nova_tentativa_salva()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        _atualizar.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;

        nota.Corpo = "texto importante";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);

        Assert.Equal("texto importante", nota.Corpo);
        Assert.Equal(EstadoDeGravacaoDaNota.NaoSalvo, nota.Estado);
        Assert.Equal("Não salvo", nota.TextoDoEstado);
        Assert.Equal(TextosDeNotas.ApoioDoNaoSalvo, nota.TextoDoApoio);
        Assert.Same(nota, _vm.NotaEmEdicao); // nao fechou
        Assert.Null(_vm.AvisoDeAnotacao); // E7-5: falhar ao salvar NAO abre faixa; o bloco "Nao salvo" da nota diz tudo
        Assert.False(nota.PodeConcluir); // "Pronto" some em "Nao salvo"
        Assert.Null(_vm.ErroDeMarcador);
        Assert.Equal("", CorpoNoBanco(nota.Id));

        _atualizar.Falha = null;
        await _vm.TentarSalvarNotaCommand.ExecuteAsync(nota);

        Assert.Equal("texto importante", CorpoNoBanco(nota.Id));
        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, nota.Estado);
        Assert.Null(_vm.ErroDeAnotacao);
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        Assert.Null(_vm.NotaEmEdicao);
    }

    [Fact]
    public async Task Voltar_com_texto_nao_salvo_nunca_sai_por_insistencia_e_nao_apaga_o_texto_da_tela()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        _atualizar.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        nota.Corpo = "nao posso perder";

        for (var i = 0; i < 3; i++)
        {
            await _vm.VoltarCommand.ExecuteAsync(null);
            Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado); // E7-5: nem o 2o nem o 3o Voltar saem
        }

        Assert.Equal(TextosDeNotas.AvisoDeSaidaBloqueada(5), _vm.AvisoDeAnotacao);
        Assert.Equal("nao posso perder", nota.Corpo);
    }

    // ---------- excluir nota ----------

    [Fact]
    public async Task Pedir_exclusao_manter_e_Esc_mantem_a_nota_e_confirmar_exclui_so_a_nota()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "vai embora";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);

        _vm.PedirExclusaoDeNotaCommand.Execute(nota);
        Assert.True(nota.PedindoExclusao);
        _vm.ManterNotaCommand.Execute(nota);
        Assert.False(nota.PedindoExclusao);

        _vm.PedirExclusaoDeNotaCommand.Execute(nota);
        _viewer.Atalho("Escape");
        Assert.False(nota.PedindoExclusao);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado); // o Esc so desistiu da pergunta
        Assert.Single(_vm.Notas);

        _vm.PedirExclusaoDeNotaCommand.Execute(nota);
        await _vm.ConfirmarExclusaoDeNotaCommand.ExecuteAsync(nota);

        Assert.Empty(_vm.Notas);
        Assert.Equal(0, LinhasNoBanco("note"));
        Assert.Equal(1, LinhasNoBanco("highlight")); // Q-07
        Assert.Equal(0, _vm.ContagemDeNotas);
        Assert.False(_vm.DestaquesNoPainel.Single().TemNota);
        Assert.False(_viewer.DestaquesAtualizados.Last().TemNota);
        Assert.Equal("Nota da página 5 excluída.", _vm.AnuncioDoPainel);
    }

    [Fact]
    public async Task Excluir_a_nota_em_edicao_nao_regrava_o_texto_dela_depois()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "pendente";

        await _vm.ConfirmarExclusaoDeNotaCommand.ExecuteAsync(nota);
        _relogio.Avancar(TimeSpan.FromSeconds(10));
        await Task.Delay(80);

        Assert.Equal(0, LinhasNoBanco("note"));
        Assert.Null(_vm.NotaEmEdicao);
    }

    // ---------- destaque excluido ----------

    [Fact]
    public async Task Excluir_destaque_com_nota_deixa_a_nota_como_nota_de_pagina_com_aviso_informativo()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "fica";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        var destaque = Assert.Single(_vm.DestaquesNoPainel);
        Assert.Contains("nota", destaque.ConfirmacaoDeExclusao, StringComparison.OrdinalIgnoreCase);

        await _vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(destaque);

        Assert.Empty(_vm.DestaquesNoPainel);
        Assert.Equal(0, _vm.ContagemDeDestaques);
        Assert.Same(nota, Assert.Single(_vm.Notas));
        Assert.True(nota.EhDePagina);
        Assert.Null(nota.Citacao);
        Assert.Equal("Destaque excluído. A nota continua, agora como nota da página 5.", _vm.AvisoInformativoDoPainel);
        Assert.Equal("fica", CorpoNoBanco(nota.Id));
        _vm.DispensarAvisoInformativoCommand.Execute(null);
        Assert.Null(_vm.AvisoInformativoDoPainel);
    }

    [Fact]
    public async Task Excluir_destaque_sem_nota_nao_mostra_aviso_informativo()
    {
        await AbrirAsync();
        _viewer.Selecionou(Completa(Pagina(2)));
        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);

        await _vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(_vm.DestaquesNoPainel.Single());

        Assert.Empty(_vm.DestaquesNoPainel);
        Assert.Null(_vm.AvisoInformativoDoPainel);
    }

    // ---------- viewer: pino e clique ----------

    [Fact]
    public async Task Clique_no_pino_seleciona_o_item_abre_a_nota_em_edicao_e_pede_ao_painel_para_mostrar()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "texto";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        var pedidos = new List<ItemSolicitadoNoPainel>();
        var pinos = new List<Guid>();
        _vm.PainelDeveAbrirItem += (_, i) => pedidos.Add(i);
        _vm.PinoClicado += (_, id) => pinos.Add(id);

        _viewer.ClicouNoPino(nota.DestaqueId!.Value);
        await EsperarAsync(() => pedidos.Count == 1, "o clique no pino nao chegou ao painel");

        Assert.Same(nota, _vm.NotaEmEdicao);
        Assert.Same(nota, _vm.NotaSelecionada);
        Assert.Equal(nota.DestaqueId, _vm.DestaqueSelecionado!.Id);
        Assert.Equal(new ItemSolicitadoNoPainel(OrigemDoItemSolicitado.Pino, nota.DestaqueId.Value, nota.Id), pedidos.Single());
        Assert.Equal([nota.DestaqueId.Value], pinos);
    }

    [Fact]
    public async Task Pino_de_destaque_desconhecido_e_ignorado()
    {
        await AbrirAsync();
        await AnotarAsync();

        _viewer.ClicouNoPino(Guid.NewGuid());
        await Task.Delay(60);

        Assert.Single(_vm.Notas);
    }

    [Fact]
    public async Task Ir_para_a_nota_e_o_destaque_navegam_no_viewer_e_selecionam_o_item()
    {
        await AbrirAsync();
        var nota = await AnotarAsync(40);
        _viewer.PaginasPedidas.Clear();

        await _vm.IrParaNotaCommand.ExecuteAsync(nota);
        await _vm.IrParaDestaqueCommand.ExecuteAsync(_vm.DestaquesNoPainel.Single());

        Assert.Equal([40, 40], _viewer.PaginasPedidas);
        Assert.True(nota.Selecionada);
        Assert.True(_vm.DestaquesNoPainel.Single().Selecionado);
    }

    // ---------- sair, trocar de livro, reabrir ----------

    [Fact]
    public async Task Voltar_salva_o_texto_pendente_e_limpa_notas_e_destaques()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "digitei e voltei";

        await _vm.VoltarCommand.ExecuteAsync(null);

        Assert.Equal("digitei e voltei", CorpoNoBanco(nota.Id));
        Assert.Empty(_vm.Notas);
        Assert.Empty(_vm.DestaquesNoPainel);
        Assert.Null(_vm.NotaEmEdicao);
        Assert.Equal(0, _vm.ContagemDeNotas);
    }

    [Fact]
    public async Task Abrir_outro_livro_salva_o_texto_pendente_do_primeiro_e_nao_mistura_as_notas()
    {
        var primeiro = await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "do primeiro livro";

        var segundo = _abrir.Semear(titulo: "Outro");
        await using (var trabalho = await new FabricaDeUnidadeDeTrabalho(_fabrica).CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.AdicionarAsync(segundo, CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }

        await _vm.AbrirAsync(segundo.Id);

        Assert.Equal("do primeiro livro", CorpoNoBanco(nota.Id));
        Assert.Empty(_vm.Notas);
        Assert.Empty(_vm.DestaquesNoPainel);
        Assert.Equal(segundo.Id, _vm.LivroAtual);
        Assert.NotEqual(primeiro.Id, _vm.LivroAtual);
    }

    [Fact]
    public async Task Reabrir_o_livro_traz_notas_destaques_e_pinos_do_banco_com_o_texto_exato()
    {
        var livro = await AbrirAsync();
        var a = await AnotarAsync(5, "citacao A");
        a.Corpo = "Ação — com acento\ne linha";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        await _vm.CriarNotaDePaginaCommand.ExecuteAsync(null);
        var b = _vm.NotaEmEdicao!;
        b.Corpo = "nota solta";
        await _vm.VoltarCommand.ExecuteAsync(null);

        var viewer2 = new ViewerFalso(_registro);
        await using var vm2 = NovoVm(viewer2);
        await vm2.AbrirAsync(livro.Id);

        Assert.Equal(2, vm2.Notas.Count);
        var lida = vm2.Notas.Single(n => n.Id == a.Id);
        Assert.Equal("Ação — com acento\ne linha", lida.Corpo);
        Assert.Equal("citacao A", lida.Citacao);
        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, lida.Estado);
        Assert.False(lida.EmEdicao);
        Assert.Equal("nota solta", vm2.Notas.Single(n => n.Id == b.Id).Corpo);
        Assert.Equal(2, vm2.ContagemDeNotas);
        Assert.Equal(1, vm2.ContagemDeDestaques);
        Assert.True(Assert.Single(viewer2.DestaquesDesenhados).TemNota);
        Assert.True(vm2.DestaquesNoPainel.Single().TemNota);
    }

    [Fact]
    public async Task Falha_ao_ler_as_notas_nao_derruba_a_leitura()
    {
        var colaboradores = new ColaboradoresDoLeitor { ListarNotas = new ListarNotasFalho() };
        var vm = new LeitorViewModel(_abrir, _salvar, new MarcadoresEmMemoria(_registro), new MarcadoresEmMemoria(_registro), new JanelaFalsa(_registro, _viewer), new ShellFalso(_registro), _relogio, NullLoggerFactory.Instance, colaboradores: colaboradores);

        await vm.AbrirAsync(_abrir.Semear().Id);

        Assert.Equal(EstadoDoLeitor.Lendo, vm.Estado);
        Assert.Empty(vm.Notas);
    }

    [Fact]
    public async Task Sem_os_colaboradores_de_notas_os_comandos_ficam_desabilitados()
    {
        var vm = new LeitorViewModel(_abrir, _salvar, new MarcadoresEmMemoria(_registro), new MarcadoresEmMemoria(_registro), new JanelaFalsa(_registro, _viewer), new ShellFalso(_registro), _relogio, NullLoggerFactory.Instance);
        await vm.AbrirAsync(_abrir.Semear().Id);

        Assert.False(vm.CriarNotaDePaginaCommand.CanExecute(null));
        Assert.False(vm.AnotarSelecaoCommand.CanExecute(null));
    }

    private sealed class AtualizarComFalha(IAtualizarNota interna) : IAtualizarNota
    {
        public CodigoErro? Falha { get; set; }

        public Task<Resultado<NotaDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, string corpo, CancellationToken ct) =>
            Falha is { } codigo
                ? Task.FromResult(Resultado<NotaDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo)))
                : interna.ExecutarAsync(livro, notaId, corpo, ct);
    }

    private sealed class ListarNotasFalho : IListarNotasDoLivro
    {
        public Task<Resultado<NotasDoLivro>> ExecutarAsync(LivroId livro, CancellationToken ct) =>
            Task.FromResult(Resultado<NotasDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer)));
    }
}
