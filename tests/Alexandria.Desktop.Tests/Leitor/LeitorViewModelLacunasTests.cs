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
/// Lacunas do E7-5 no LeitorViewModel (DEC-049): arquivo alterado (faixa, dispensa, cancelamento), desfazer da exclusao de destaque sem nota (5 s, pausa, falha, pagina nova),
/// nota que nao salva (copiar, descartar, regra de saida, voltar/outro livro) e o fechamento do app. SQLite REAL numa pasta temporaria, relogio manual, viewer e area de
/// transferencia falsos; nada em %LocalAppData%.
/// </summary>
public sealed class LeitorViewModelLacunasTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "alexandria-lacunas-vm-" + Guid.NewGuid().ToString("N"));
    private readonly FabricaDeConexaoSqlite _fabrica;
    private readonly Registro _registro = new();
    private readonly RelogioManual _relogio = new();
    private readonly ViewerFalso _viewer;
    private readonly AbrirEmMemoria _abrir;
    private readonly SalvarEmMemoria _salvar;
    private readonly AtualizarComFalha _atualizar;
    private readonly DesfazerExclusaoQueFalha _desfazer;
    private readonly ConferirArquivoFalso _conferir = new();
    private readonly DispensarAvisoFalso _dispensar = new();
    private readonly AreaFalsa _area = new();
    private readonly LeitorViewModel _vm;

    public LeitorViewModelLacunasTests()
    {
        Directory.CreateDirectory(_pasta);
        _fabrica = new FabricaDeConexaoSqlite(Path.Combine(_pasta, "alexandria.db"));
        new MigradorDeBanco(_fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();
        _salvar = new SalvarEmMemoria(_registro);
        _abrir = new AbrirEmMemoria(_salvar, new MarcadoresEmMemoria(_registro));
        _viewer = new ViewerFalso(_registro);
        var escrita = new FabricaDeUnidadeDeTrabalho(_fabrica);
        _atualizar = new AtualizarComFalha(new AtualizarNota(escrita, TimeProvider.System, NullLogger<AtualizarNota>.Instance));
        _desfazer = new DesfazerExclusaoQueFalha(new DesfazerExclusaoDeDestaque(escrita, NullLogger<DesfazerExclusaoDeDestaque>.Instance));
        var excluir = new ExcluirDestaque(escrita, NullLogger<ExcluirDestaque>.Instance);
        var colaboradores = new ColaboradoresDoLeitor
        {
            CriarDestaque = new CriarDestaque(escrita, TimeProvider.System, NullLogger<CriarDestaque>.Instance),
            ListarDestaques = new ListarDestaquesDoLivro(new ConsultasDeLivros(_fabrica), new ConsultasDeDestaques(_fabrica), NullLogger<ListarDestaquesDoLivro>.Instance),
            ExcluirDestaque = excluir,
            ExcluirDestaqueComDesfazer = excluir,
            DesfazerExclusaoDeDestaque = _desfazer,
            CriarNota = new CriarNota(escrita, TimeProvider.System, NullLogger<CriarNota>.Instance),
            AtualizarNota = _atualizar,
            ExcluirNota = new ExcluirNota(escrita, NullLogger<ExcluirNota>.Instance),
            ListarNotas = new ListarNotasDoLivro(new ConsultasDeLivros(_fabrica), new ConsultasDeNotas(_fabrica), NullLogger<ListarNotasDoLivro>.Instance),
            ConferirArquivo = _conferir,
            DispensarAvisoDeArquivoAlterado = _dispensar,
            Area = _area,
        };
        _vm = new LeitorViewModel(_abrir, _salvar, new MarcadoresEmMemoria(_registro), new MarcadoresEmMemoria(_registro), new JanelaFalsa(_registro, _viewer), new ShellFalso(_registro), _relogio, NullLoggerFactory.Instance, colaboradores: colaboradores);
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

    private async Task<DestaqueDoPainel> DestacarAsync(int pagina = 5, string citacao = "trecho")
    {
        _viewer.Selecionou(Completa(Pagina(pagina, citacao)));
        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);
        return Assert.Single(_vm.DestaquesNoPainel, d => d.Pagina == pagina);
    }

    private async Task<NotaDoPainel> AnotarAsync(int pagina = 5)
    {
        _viewer.Selecionou(Completa(Pagina(pagina, "trecho")));
        await _vm.AnotarSelecaoCommand.ExecuteAsync(null);
        return Assert.Single(_vm.Notas, n => n.Pagina == pagina);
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

    /// <summary>Uma nota com texto digitado cujo salvamento falha (o gravador esta tentando de novo sozinho).</summary>
    private async Task<NotaDoPainel> NotaNaoSalvaAsync(string texto = "nao posso perder")
    {
        var nota = await AnotarAsync();
        _atualizar.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        nota.Corpo = texto;
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        Assert.Equal(EstadoDeGravacaoDaNota.NaoSalvo, nota.Estado);
        return nota;
    }

    // ================= ARQUIVO ALTERADO =================

    [Fact]
    public async Task Faixa_de_arquivo_alterado_aparece_depois_da_conferencia_em_segundo_plano_sem_atrasar_a_abertura()
    {
        var segurar = new TaskCompletionSource<Resultado<ResultadoDaConferencia>>();
        _conferir.Resposta = _ => segurar.Task;

        await AbrirAsync();

        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado); // a leitura nao esperou a conferencia
        Assert.Null(_vm.AvisoDeArquivoAlterado);

        segurar.SetResult(Resultado<ResultadoDaConferencia>.Ok(new ResultadoDaConferencia(ArquivoAlterado.Sim, new HashSha256(new string('b', 64)), false)));
        await _vm.ConferenciaDoArquivo;

        var aviso = Assert.IsType<AvisoDeArquivoAlterado>(_vm.AvisoDeArquivoAlterado);
        Assert.Equal("Este PDF mudou desde que entrou na biblioteca.", aviso.Linha1);
        Assert.Equal("Os marcadores, destaques e notas continuam salvos, mas podem não cair mais no lugar certo da página.", aviso.Linha2);
    }

    [Theory]
    [InlineData(ArquivoAlterado.Nao, false)]
    [InlineData(ArquivoAlterado.NaoConferido, false)]
    [InlineData(ArquivoAlterado.Sim, true)] // Dispensado: nao mostra
    public async Task Faixa_nao_aparece_se_igual_nao_conferido_ou_dispensado_para_esta_versao(ArquivoAlterado alterado, bool dispensado)
    {
        _conferir.Resposta = _ => Task.FromResult(Resultado<ResultadoDaConferencia>.Ok(new ResultadoDaConferencia(alterado, new HashSha256(new string('b', 64)), dispensado)));

        await AbrirAsync();
        await _vm.ConferenciaDoArquivo;

        Assert.Null(_vm.AvisoDeArquivoAlterado);
    }

    [Fact]
    public async Task Falha_da_conferencia_nao_mostra_nada_nem_erro()
    {
        _conferir.Resposta = _ => Task.FromResult(Resultado<ResultadoDaConferencia>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoLer)));

        await AbrirAsync();
        await _vm.ConferenciaDoArquivo;

        Assert.Null(_vm.AvisoDeArquivoAlterado);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    [Fact]
    public async Task Conferencia_e_cancelada_ao_voltar_e_o_resultado_tardio_nao_aparece()
    {
        CancellationToken recebido = default;
        var segurar = new TaskCompletionSource<Resultado<ResultadoDaConferencia>>();
        _conferir.Resposta = ct =>
        {
            recebido = ct;
            return segurar.Task;
        };
        await AbrirAsync();

        await _vm.VoltarCommand.ExecuteAsync(null);

        Assert.True(recebido.IsCancellationRequested);
        segurar.SetResult(Resultado<ResultadoDaConferencia>.Ok(new ResultadoDaConferencia(ArquivoAlterado.Sim, new HashSha256(new string('b', 64)), false)));
        await _vm.ConferenciaDoArquivo;
        Assert.Null(_vm.AvisoDeArquivoAlterado);
    }

    [Fact]
    public async Task Conferencia_e_cancelada_ao_trocar_de_livro()
    {
        var tokens = new List<CancellationToken>();
        var segurar = new TaskCompletionSource<Resultado<ResultadoDaConferencia>>();
        _conferir.Resposta = ct =>
        {
            tokens.Add(ct);
            return tokens.Count == 1 ? segurar.Task : Task.FromResult(Resultado<ResultadoDaConferencia>.Ok(ResultadoDaConferencia.Igual));
        };
        await AbrirAsync();
        var outro = _abrir.Semear(titulo: "Outro");

        await _vm.AbrirAsync(outro.Id);

        Assert.True(tokens[0].IsCancellationRequested);
        segurar.SetResult(Resultado<ResultadoDaConferencia>.Ok(new ResultadoDaConferencia(ArquivoAlterado.Sim, new HashSha256(new string('b', 64)), false)));
        await _vm.ConferenciaDoArquivo;
        Assert.Null(_vm.AvisoDeArquivoAlterado);
    }

    [Fact]
    public async Task Dispensar_some_na_hora_e_grava_a_versao_do_arquivo_que_a_conferencia_devolveu()
    {
        var hash = new HashSha256(new string('c', 64));
        _conferir.Resposta = _ => Task.FromResult(Resultado<ResultadoDaConferencia>.Ok(new ResultadoDaConferencia(ArquivoAlterado.Sim, hash, false)));
        var livro = await AbrirAsync();
        await _vm.ConferenciaDoArquivo;
        Assert.NotNull(_vm.AvisoDeArquivoAlterado);

        await _vm.DispensarAvisoDeArquivoAlteradoCommand.ExecuteAsync(null);

        Assert.Null(_vm.AvisoDeArquivoAlterado);
        Assert.Equal((livro.Id, hash), Assert.Single(_dispensar.Chamadas));
    }

    [Fact]
    public async Task Falha_ao_gravar_a_dispensa_so_esconde_a_faixa_desta_leitura()
    {
        _conferir.Resposta = _ => Task.FromResult(Resultado<ResultadoDaConferencia>.Ok(new ResultadoDaConferencia(ArquivoAlterado.Sim, new HashSha256(new string('c', 64)), false)));
        _dispensar.Falha = true;
        await AbrirAsync();
        await _vm.ConferenciaDoArquivo;

        await _vm.DispensarAvisoDeArquivoAlteradoCommand.ExecuteAsync(null);

        Assert.Null(_vm.AvisoDeArquivoAlterado);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    // ================= DESFAZER EXCLUSAO DE DESTAQUE =================

    [Fact]
    public async Task Excluir_destaque_sem_nota_oferece_desfazer_por_5_s_com_a_linha_no_lugar_e_tira_o_desenho_da_pagina()
    {
        await AbrirAsync();
        var destaque = await DestacarAsync(5);

        await _vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(destaque);

        Assert.True(destaque.ExclusaoRecente);
        Assert.Same(destaque, Assert.Single(_vm.DestaquesNoPainel)); // a linha continua no lugar
        Assert.Equal("Destaque excluído", destaque.TextoDaExclusao);
        Assert.Equal("Desfazer", destaque.RotuloDoDesfazer);
        Assert.Equal("Desfazer a exclusão do destaque da página 5", destaque.NomeParaDesfazer);
        Assert.Equal(0, _vm.ContagemDeDestaques);
        Assert.Empty(_viewer.DestaquesDesenhados);
        Assert.Equal(0, LinhasNoBanco("highlight"));
        Assert.Equal("Destaque da página 5 excluído.", _vm.AnuncioDoPainel);

        _relogio.Avancar(TimeSpan.FromSeconds(4.9));
        Assert.True(destaque.ExclusaoRecente);
        _relogio.Avancar(TimeSpan.FromSeconds(0.2));
        Assert.Empty(_vm.DestaquesNoPainel);
        Assert.False(destaque.ExclusaoRecente);
    }

    [Fact]
    public async Task Desfazer_reinsere_o_mesmo_destaque_e_o_viewer_redesenha()
    {
        await AbrirAsync();
        var destaque = await DestacarAsync(5, "citacao do destaque");
        await _vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(destaque);

        await _vm.DesfazerExclusaoDeDestaqueCommand.ExecuteAsync(destaque);

        Assert.False(destaque.ExclusaoRecente);
        Assert.Same(destaque, Assert.Single(_vm.DestaquesNoPainel));
        Assert.Equal(1, _vm.ContagemDeDestaques);
        Assert.Equal(1, LinhasNoBanco("highlight"));
        Assert.Equal(destaque.Id, Assert.Single(_viewer.DestaquesDesenhados).Id);
        Assert.Equal("Destaque da página 5 de volta.", _vm.AnuncioDoPainel);
        _relogio.Avancar(TimeSpan.FromSeconds(10));
        Assert.Single(_vm.DestaquesNoPainel); // o tempo nao apaga o que voltou
    }

    [Fact]
    public async Task Pausar_para_o_tempo_e_retomar_recomeca_com_5_s_inteiros()
    {
        await AbrirAsync();
        var destaque = await DestacarAsync();
        await _vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(destaque);

        _relogio.Avancar(TimeSpan.FromSeconds(3));
        _vm.PausarDesfazerDeDestaque(destaque);
        _relogio.Avancar(TimeSpan.FromSeconds(30));
        Assert.True(destaque.ExclusaoRecente);

        _vm.RetomarDesfazerDeDestaque(destaque);
        _relogio.Avancar(TimeSpan.FromSeconds(4.9));
        Assert.True(destaque.ExclusaoRecente);
        _relogio.Avancar(TimeSpan.FromSeconds(0.2));
        Assert.Empty(_vm.DestaquesNoPainel);
    }

    [Fact]
    public async Task Falha_ao_desfazer_mostra_a_faixa_a_linha_continua_e_nova_tentativa_funciona()
    {
        await AbrirAsync();
        var destaque = await DestacarAsync(7);
        await _vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(destaque);
        _desfazer.Falha = true;

        await _vm.DesfazerExclusaoDeDestaqueCommand.ExecuteAsync(destaque);

        Assert.True(destaque.ExclusaoRecente);
        Assert.Equal("Não deu para desfazer. O destaque da p. 7 continua excluído.", _vm.AvisoDeAnotacao!.Completo);
        Assert.Equal(0, LinhasNoBanco("highlight"));

        _desfazer.Falha = false;
        await _vm.DesfazerExclusaoDeDestaqueCommand.ExecuteAsync(destaque);
        Assert.False(destaque.ExclusaoRecente);
        Assert.Equal(1, LinhasNoBanco("highlight"));
    }

    [Fact]
    public async Task Destaque_novo_na_mesma_pagina_fecha_o_desfazer_daquela_pagina()
    {
        await AbrirAsync();
        var antigo = await DestacarAsync(5);
        await _vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(antigo);
        Assert.True(antigo.ExclusaoRecente);

        _viewer.Selecionou(Completa(Pagina(5, "outro")));
        await _vm.DestacarSelecaoCommand.ExecuteAsync(null);

        Assert.False(antigo.ExclusaoRecente);
        Assert.DoesNotContain(antigo, _vm.DestaquesNoPainel);
        Assert.Single(_vm.DestaquesNoPainel);
    }

    [Fact]
    public async Task Destaque_com_nota_nao_oferece_desfazer_a_confirmacao_da_tela_continua()
    {
        await AbrirAsync();
        var nota = await AnotarAsync(5);
        nota.Corpo = "uma nota";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        var destaque = Assert.Single(_vm.DestaquesNoPainel);
        Assert.True(destaque.TemNota);

        await _vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(destaque);

        Assert.False(destaque.ExclusaoRecente);
        Assert.Empty(_vm.DestaquesNoPainel);
        Assert.Contains(nota, _vm.Notas); // a nota fica como nota de pagina
    }

    [Fact]
    public async Task Falha_do_viewer_ao_remover_o_desenho_e_registrada_e_a_pagina_e_redesenhada()
    {
        await AbrirAsync();
        var destaque = await DestacarAsync(5);
        _viewer.OperacoesDeDestaque.Clear();
        _viewer.RecusarDestaques = true;

        await _vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(destaque);

        Assert.Equal(["remover", "definir:0"], _viewer.OperacoesDeDestaque);
    }

    [Fact]
    public async Task Voltar_dentro_dos_5_s_encerra_a_janela_sem_aviso_e_a_exclusao_vale()
    {
        await AbrirAsync();
        var destaque = await DestacarAsync();
        await _vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(destaque);

        await _vm.VoltarCommand.ExecuteAsync(null);

        Assert.False(destaque.ExclusaoRecente);
        Assert.Equal(0, LinhasNoBanco("highlight"));
        Assert.Null(_vm.AvisoDeAnotacao);
    }

    // ================= NOTA NAO SALVA =================

    [Fact]
    public async Task Nao_salvo_enquanto_o_gravador_tenta_sozinho_usa_o_apoio_dos_5_segundos_e_anuncia_uma_vez()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();

        Assert.True(nota.VaiTentarDeNovo);
        Assert.Equal("O texto continua aqui. O ALEXANDRIA tenta salvar de novo a cada 5 segundos.", nota.TextoDoApoio);
        Assert.False(nota.PodeConcluir);
        Assert.Null(_vm.AvisoDeAnotacao); // sem faixa na falha de salvar
        Assert.Equal("Não salvo. O texto continua aqui. O ALEXANDRIA tenta salvar de novo a cada 5 segundos.", _vm.AnuncioUrgenteDaNota);
    }

    [Fact]
    public async Task Depois_das_tentativas_automaticas_o_apoio_troca_para_parou_e_anuncia_em_Polite()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();

        for (var i = 0; i < 8 && nota.VaiTentarDeNovo; i++)
        {
            _relogio.Avancar(TimeSpan.FromSeconds(5));
            await Task.Delay(50);
        }

        await EsperarAsync(() => !nota.VaiTentarDeNovo, "o gravador nao parou de tentar");
        Assert.Equal("O ALEXANDRIA parou de tentar sozinho. O texto continua aqui: tente de novo ou copie-o.", nota.TextoDoApoio);
        Assert.Equal(nota.TextoDoApoio, _vm.AnuncioDoPainel);
    }

    [Fact]
    public async Task Copiar_poe_so_o_corpo_na_area_vira_Copiado_por_2_s_e_troca_o_apoio()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync("texto da nota");

        _vm.CopiarTextoDaNotaCommand.Execute(nota);

        Assert.Equal(["texto da nota"], _area.Textos);
        Assert.True(nota.CopiadoAgora);
        Assert.Equal("O texto foi copiado. Cole-o em outro lugar antes de copiar outra coisa.", nota.TextoDoApoio);
        _relogio.Avancar(TimeSpan.FromSeconds(1.9));
        Assert.True(nota.CopiadoAgora);
        _relogio.Avancar(TimeSpan.FromSeconds(0.2));
        Assert.False(nota.CopiadoAgora);
    }

    [Fact]
    public async Task Copiar_com_a_area_recusando_mostra_a_falha_e_nada_destrava()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();
        _area.Recusa = true;

        _vm.CopiarTextoDaNotaCommand.Execute(nota);

        Assert.True(nota.FalhouAoCopiar);
        Assert.False(nota.CopiadoAgora);
        Assert.False(nota.EstaCopiada);
        await _vm.VoltarCommand.ExecuteAsync(null);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    [Fact]
    public async Task Descartar_pede_confirmacao_Manter_desiste_e_Descartar_volta_ao_texto_salvo_sem_apagar_o_resto()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "salvo";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        await _vm.EditarNotaCommand.ExecuteAsync(nota);
        _atualizar.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        nota.Corpo = "salvo mais o que nao gravou";
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        Assert.Equal(EstadoDeGravacaoDaNota.NaoSalvo, nota.Estado);

        _vm.PedirDescarteCommand.Execute(nota);
        Assert.True(nota.PedindoDescarte);
        Assert.Equal("Perde-se o que foi escrito desde a última vez que a nota foi salva. O resto da nota fica.", nota.ExplicacaoDoDescarte);
        _vm.ManterTextoCommand.Execute(nota);
        Assert.False(nota.PedindoDescarte);
        Assert.Equal("salvo mais o que nao gravou", nota.Corpo);

        _vm.PedirDescarteCommand.Execute(nota);
        await _vm.ConfirmarDescarteCommand.ExecuteAsync(nota);

        Assert.Equal("salvo", nota.Corpo);
        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, nota.Estado);
        Assert.Equal("salvo", CorpoNoBanco(nota.Id));
        Assert.Equal("Texto não salvo da nota da página 5 descartado.", _vm.AnuncioDoPainel);
        Assert.Contains(nota, _vm.Notas);
        _atualizar.Falha = null;
        _relogio.Avancar(TimeSpan.FromSeconds(20));
        await Task.Delay(100);
        Assert.Equal("salvo", CorpoNoBanco(nota.Id)); // o texto descartado nao volta por uma nova tentativa
    }

    [Fact]
    public async Task Nota_nova_que_nunca_teve_texto_salvo_usa_a_variante_da_explicacao()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();

        Assert.Equal("A nota fica sem texto.", nota.ExplicacaoDoDescarte);
    }

    [Fact]
    public async Task Esc_na_pergunta_de_descarte_mantem_o_texto_e_nao_volta_a_Estante()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();
        _vm.PedirDescarteCommand.Execute(nota);

        _viewer.Atalho("Escape");

        Assert.False(nota.PedindoDescarte);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        Assert.Equal("nao posso perder", nota.Corpo);
    }

    // ---- regra de saida ----

    [Fact]
    public async Task Voltar_bloqueado_mostra_a_faixa_pede_o_foco_em_Copiar_e_nao_sai_nem_na_2a_vez()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();
        PedidoDeNotaNaoSalva? pedido = null;
        _vm.SaidaBloqueadaPelaNota += (_, p) => pedido = p;

        await _vm.VoltarCommand.ExecuteAsync(null);
        await _vm.VoltarCommand.ExecuteAsync(null);

        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        Assert.Equal("A nota da p. 5 não foi salva. Para sair, copie o texto ou descarte-o.", _vm.AvisoDeAnotacao!.Completo);
        Assert.Equal(new PedidoDeNotaNaoSalva(nota, true), pedido);
    }

    [Fact]
    public async Task Abrir_outro_livro_com_nota_nao_salva_tambem_e_recusado()
    {
        var livro = await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();
        var outro = _abrir.Semear(titulo: "Outro");

        await _vm.AbrirAsync(outro.Id);

        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        Assert.Equal(livro.Id, _vm.LivroAtual);
        Assert.Equal("nao posso perder", nota.Corpo);
        Assert.NotNull(_vm.AvisoDeAnotacao);
    }

    [Fact]
    public async Task Editar_outra_nota_com_a_atual_nao_salva_e_recusado()
    {
        await AbrirAsync();
        var outra = await AnotarAsync(9);
        await _vm.ConcluirEdicaoCommand.ExecuteAsync(null);
        var nota = await AnotarAsync(5);
        _atualizar.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        nota.Corpo = "pendente";

        await _vm.EditarNotaCommand.ExecuteAsync(outra);

        Assert.Same(nota, _vm.NotaEmEdicao);
        Assert.False(outra.EmEdicao);
    }

    [Fact]
    public async Task Copiado_libera_a_saida_e_editar_depois_de_copiar_trava_de_novo()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync("texto");
        await _vm.VoltarCommand.ExecuteAsync(null); // abre a faixa de saida bloqueada
        _vm.CopiarTextoDaNotaCommand.Execute(nota);

        Assert.Equal("A nota da p. 5 não foi salva. O texto foi copiado; agora dá para sair.", _vm.AvisoDeAnotacao!.Completo);

        nota.Corpo = "texto editado";
        Assert.Equal("A nota da p. 5 não foi salva. Para sair, copie o texto ou descarte-o.", _vm.AvisoDeAnotacao!.Completo);
        await _vm.VoltarCommand.ExecuteAsync(null);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);

        _vm.CopiarTextoDaNotaCommand.Execute(nota);
        await _vm.VoltarCommand.ExecuteAsync(null);
        Assert.Equal(EstadoDoLeitor.Ocioso, _vm.Estado);
    }

    [Fact]
    public async Task Descartar_libera_a_saida_e_salvar_tira_a_faixa()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();
        await _vm.VoltarCommand.ExecuteAsync(null);
        Assert.NotNull(_vm.AvisoDeAnotacao);

        _atualizar.Falha = null;
        await _vm.TentarSalvarNotaCommand.ExecuteAsync(nota);

        Assert.Equal(EstadoDeGravacaoDaNota.Salvo, nota.Estado);
        Assert.Null(_vm.AvisoDeAnotacao);
        await _vm.VoltarCommand.ExecuteAsync(null);
        Assert.Equal(EstadoDoLeitor.Ocioso, _vm.Estado);
    }

    [Fact]
    public async Task Descartar_depois_do_bloqueio_libera_a_saida()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();
        await _vm.VoltarCommand.ExecuteAsync(null);

        _vm.PedirDescarteCommand.Execute(nota);
        await _vm.ConfirmarDescarteCommand.ExecuteAsync(nota);
        await _vm.VoltarCommand.ExecuteAsync(null);

        Assert.Equal(EstadoDoLeitor.Ocioso, _vm.Estado);
    }

    // ---- fechar o app ----

    [Fact]
    public async Task Ao_fechar_com_a_nota_gravavel_nada_e_perguntado()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "vai gravar";

        var pendente = await _vm.UltimaTentativaDeSalvarAsync();

        Assert.Null(pendente);
        Assert.Equal("vai gravar", CorpoNoBanco(nota.Id));
    }

    [Fact]
    public async Task Ao_fechar_com_a_nota_que_continua_sem_gravar_devolve_o_que_a_janela_precisa()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();

        var pendente = await _vm.UltimaTentativaDeSalvarAsync();

        Assert.NotNull(pendente);
        Assert.Same(nota, pendente.Nota);
        Assert.Equal(5, pendente.Pagina);
        Assert.Equal("Meditações", pendente.TituloDoLivro);
        Assert.True(_vm.CopiarOTextoParaFechar(nota));
        Assert.Equal(["nao posso perder"], _area.Textos);
    }

    [Fact]
    public async Task Encerramento_da_sessao_do_Windows_tenta_gravar_sem_janela_e_sem_travar()
    {
        await AbrirAsync();
        var nota = await AnotarAsync();
        nota.Corpo = "grava no desligamento";

        var ok = _vm.TentarGravarNotasAoEncerrarASessao(TimeSpan.FromSeconds(2));

        Assert.True(ok);
        Assert.Equal("grava no desligamento", CorpoNoBanco(nota.Id));
    }

    [Fact]
    public async Task Encerramento_da_sessao_com_falha_devolve_falso_e_nao_lanca()
    {
        await AbrirAsync();
        var nota = await NotaNaoSalvaAsync();

        Assert.False(_vm.TentarGravarNotasAoEncerrarASessao(TimeSpan.FromSeconds(2)));
        Assert.Equal("nao posso perder", nota.Corpo);
    }

    // ================= duplas =================

    private sealed class AtualizarComFalha(IAtualizarNota interna) : IAtualizarNota
    {
        public CodigoErro? Falha { get; set; }

        public Task<Resultado<NotaDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, string corpo, CancellationToken ct) =>
            Falha is { } codigo
                ? Task.FromResult(Resultado<NotaDoLivro>.Falha(CodigosDeErro.ErroPadrao(codigo)))
                : interna.ExecutarAsync(livro, notaId, corpo, ct);
    }
}
