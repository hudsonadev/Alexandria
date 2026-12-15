using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Estante;

public sealed class ImportacaoDaEstanteTests
{
    private static readonly string[] DoisPdfs = [@"C:\origem\a.pdf", @"C:\origem\b.pdf"];

    [Fact]
    public async Task O_botao_importar_abre_o_seletor_e_importa_o_que_foi_escolhido()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Seletor.Escolha = DoisPdfs;

        await c.Estante.ImportarCommand.ExecuteAsync(null);

        Assert.Equal(1, c.Seletor.Chamadas);
        Assert.Equal(DoisPdfs, Assert.Single(c.Importar.Chamadas));
    }

    [Fact]
    public async Task Cancelar_o_seletor_nao_importa_nada()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Seletor.Escolha = null;

        await c.Estante.ImportarCommand.ExecuteAsync(null);

        Assert.Empty(c.Importar.Chamadas);
    }

    [Fact]
    public async Task Soltar_arquivos_importa_os_caminhos_soltos()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);

        Assert.Equal(DoisPdfs, Assert.Single(c.Importar.Chamadas));
    }

    [Fact]
    public async Task Soltar_uma_lista_vazia_nao_chama_o_lote()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(Array.Empty<string>());

        Assert.Empty(c.Importar.Chamadas);
    }

    [Fact]
    public async Task O_progresso_aparece_na_barra_e_as_capas_mostram_importando_e_na_fila()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações")));
        c.Explorador.Tamanhos[@"C:\origem\a.pdf"] = 1000;
        var parar = new TaskCompletionSource();
        var viu = new TaskCompletionSource();
        c.Importar.Roteiro = async (_, _, progresso, _) =>
        {
            progresso!.Report(Dados.Progresso(1, 2, "a.pdf", FaseDoItem.Copiando, bytes: 620));
            viu.SetResult();
            await parar.Task;
            return Resultado<ResumoDoLote>.Ok(Dados.Lote(2));
        };

        var tarefa = c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);
        await viu.Task;
        await Cenario.AguardarAsync(() => c.Estante.Livros.Count == 3, "capas pendentes na grade");

        Assert.True(c.Estante.ImportacaoEmAndamento);
        Assert.Equal("Importando 1 de 2", c.Estante.TextoDoProgresso);
        Assert.Equal(0.5, c.Estante.FracaoDoProgresso);
        Assert.Equal("Importando · 62%", c.Estante.Livros[1].Legenda);
        Assert.Equal(SituacaoNaGrade.Importando, c.Estante.Livros[1].Situacao);
        Assert.Equal("Na fila", c.Estante.Livros[2].Legenda);
        Assert.True(c.Estante.Livros[1].EhPendente);
        Assert.True(c.Estante.Livros[2].EhPendente);
        Assert.False(c.Estante.Livros[0].EhPendente);
        Assert.False(c.Estante.Livros[1].EhLivro);

        parar.SetResult();
        await tarefa;

        Assert.False(c.Estante.ImportacaoEmAndamento);
        Assert.Single(c.Estante.Livros);
    }

    [Fact]
    public async Task Importar_numa_biblioteca_vazia_troca_o_alvo_de_soltar_pela_grade_enquanto_importa()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        var parar = new TaskCompletionSource();
        c.Importar.Roteiro = async (_, _, _, _) =>
        {
            await parar.Task;
            return Resultado<ResumoDoLote>.Ok(Dados.Lote(2));
        };

        var tarefa = c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);
        await Cenario.AguardarAsync(() => c.Estante.Modo == ModoDaTela.Lista, "grade durante a importacao");
        Assert.Equal(2, c.Estante.Livros.Count);

        parar.SetResult();
        await tarefa;

        Assert.Equal(ModoDaTela.Vazia, c.Estante.Modo);
    }

    [Fact]
    public async Task Cada_livro_importado_recarrega_a_lista()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        var consultasAntes = c.Consultar.Consultas.Count;
        c.Importar.Roteiro = (_, _, progresso, _) =>
        {
            progresso!.Report(Dados.Progresso(1, 1, "a.pdf", FaseDoItem.Concluido, importados: 1));
            return Task.FromResult(Resultado<ResumoDoLote>.Ok(Dados.Lote(1, importados: [new ItemImportado("a.pdf", Dados.Livro("A"))])));
        };

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(new[] { @"C:\origem\a.pdf" });

        // Uma consulta ao concluir o item e outra ao fim do lote.
        Assert.True(c.Consultar.Consultas.Count >= consultasAntes + 1);
    }

    [Fact]
    public async Task Sem_pulados_nem_falhas_nao_ha_aviso_de_fim_DEC_014()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Importar.Roteiro = (_, _, _, _) => Task.FromResult(Resultado<ResumoDoLote>.Ok(
            Dados.Lote(2, importados: [new ItemImportado("a.pdf", Dados.Livro("A")), new ItemImportado("b.pdf", Dados.Livro("B"))])));

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);

        Assert.Empty(c.Estante.Avisos.Ativos);
    }

    [Fact]
    public async Task Com_pulados_o_aviso_de_fim_traz_a_contagem_e_os_nomes_e_fica_ate_fechar()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Importar.Roteiro = (_, _, _, _) => Task.FromResult(Resultado<ResumoDoLote>.Ok(Dados.Lote(
            5,
            importados: [new ItemImportado("a.pdf", Dados.Livro("A")), new ItemImportado("b.pdf", Dados.Livro("B"))],
            pulados:
            [
                new ItemPulado("meditacoes-2ed.pdf", "Meditações"),
                new ItemPulado("republica.pdf", "A República"),
                new ItemPulado("odisseia-trad.pdf", "Odisseia"),
            ])));

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);

        var aviso = Assert.Single(c.Estante.Avisos.Ativos);
        Assert.Equal("Importação concluída: 2 entraram, 3 pulados", aviso.Titulo);
        Assert.Equal("Pulados (já estavam na biblioteca): meditacoes-2ed.pdf, republica.pdf, odisseia-trad.pdf", aviso.Detalhe);
        Assert.True(aviso.FicaAteFechar);
        Assert.True(aviso.PodeFechar);
        c.Relogio.Avancar(TimeSpan.FromMinutes(5));
        Assert.Single(c.Estante.Avisos.Ativos);
        aviso.FecharCommand.Execute(null);
        Assert.Empty(c.Estante.Avisos.Ativos);
    }

    [Fact]
    public async Task Com_falhas_o_aviso_de_fim_conta_e_lista_o_que_nao_entrou()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Importar.Roteiro = (_, _, _, _) => Task.FromResult(Resultado<ResumoDoLote>.Ok(Dados.Lote(
            2,
            importados: [new ItemImportado("a.pdf", Dados.Livro("A"))],
            falhas: [new FalhaDoItem("b.pdf", CodigosDeErro.Importacao.PdfDanificado)])));

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);

        var aviso = Assert.Single(c.Estante.Avisos.Ativos);
        Assert.Equal("Importação concluída: 1 entrou, 1 falhou", aviso.Titulo);
        Assert.Equal("Falharam: b.pdf", aviso.Detalhe);
    }

    [Fact]
    public async Task O_resumo_corta_a_lista_longa_de_nomes()
    {
        var pulados = Enumerable.Range(1, 8).Select(i => new ItemPulado($"l{i}.pdf", "X")).ToList();

        var aviso = EstanteViewModel.AvisoDeResumo(Dados.Lote(8, pulados: pulados));

        Assert.Equal("Pulados (já estavam na biblioteca): l1.pdf, l2.pdf, l3.pdf, l4.pdf, l5.pdf e mais 3", aviso.Detalhe);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task PDF_digitalizado_importado_gera_aviso_proprio_e_pede_foco_na_capa()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        var apostila = Dados.Livro("Estatística — apostila", SituacaoTexto.SemCamadaDeTexto);
        c.Importar.Roteiro = (_, _, _, _) => Task.FromResult(Resultado<ResumoDoLote>.Ok(
            Dados.Lote(1, importados: [new ItemImportado("apostila.pdf", apostila)])));
        LivroId? focado = null;
        c.Estante.FocoNoLivroSolicitado += (_, id) => focado = id;

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(new[] { @"C:\origem\apostila.pdf" });

        var aviso = Assert.Single(c.Estante.Avisos.Ativos);
        Assert.Equal("“Estatística — apostila” entrou como PDF digitalizado", aviso.Titulo);
        Assert.Equal(EstanteViewModel.TextoDoAvisoDeDigitalizado, aviso.Detalhe);
        Assert.Equal(IconeDoAviso.SemBusca, aviso.Icone);
        Assert.Equal(apostila.Id, focado);
        c.Relogio.Avancar(AvisosViewModel.Duracao);
        Assert.Empty(c.Estante.Avisos.Ativos);
    }

    [Fact]
    public async Task Duplicata_pergunta_com_o_dialogo_e_o_lote_recebe_a_decisao()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        DecisaoDeDuplicata? decisao = null;
        c.Importar.Roteiro = async (_, resolvedor, _, ct) =>
        {
            decisao = await resolvedor!.ResolverAsync(Dados.Livro("Meditações"), @"C:\origem\meditacoes-2ed.pdf", 3, ct);
            return Resultado<ResumoDoLote>.Ok(Dados.Lote(4));
        };

        var tarefa = c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);
        await Cenario.AguardarAsync(() => c.Estante.Dialogos.Atual is DuplicataViewModel, "dialogo de duplicata");
        var dialogo = (DuplicataViewModel)c.Estante.Dialogos.Atual!;

        Assert.Equal("“Meditações” já está na biblioteca", dialogo.Titulo);
        Assert.Equal("meditacoes-2ed.pdf", dialogo.NomeDoArquivo);
        Assert.Equal("tem o mesmo conteúdo de um livro importado em 3 nov. Os outros arquivos esperam sua resposta.", dialogo.Explicacao);
        Assert.True(dialogo.MostrarCaixa);
        Assert.False(c.Estante.ImportarCommand.CanExecute(null));

        dialogo.AplicarAosDemais = true;
        dialogo.ImportarOutraCopiaCommand.Execute(null);
        await tarefa;

        Assert.Equal(new DecisaoDeDuplicata(AcaoDeDuplicata.ImportarOutraCopia, true), decisao);
        Assert.Null(c.Estante.Dialogos.Atual);
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, true, false)]
    [InlineData(2, true, true)]
    [InlineData(5, true, true)]
    public void A_frase_e_a_caixa_da_duplicata_seguem_os_arquivos_que_faltam(int faltam, bool temFrase, bool temCaixa)
    {
        var dialogo = new DuplicataViewModel("Odisseia", "odisseia-trad.pdf", "3 nov", faltam);

        Assert.Equal(temFrase, dialogo.Explicacao.Contains(DuplicataViewModel.TextoDosOutros, StringComparison.Ordinal));
        Assert.Equal(temCaixa, dialogo.MostrarCaixa);
    }

    [Fact]
    public void O_texto_da_caixa_e_o_aprovado_na_DEC_023()
    {
        Assert.Equal("Fazer o mesmo com os próximos repetidos desta importação", DuplicataViewModel.TextoDaCaixa);
    }

    [Fact]
    public void Pular_e_o_padrao_e_Esc_pula()
    {
        var dialogo = new DuplicataViewModel("Odisseia", "o.pdf", "3 nov", 4);
        dialogo.AplicarAosDemais = true;

        dialogo.Cancelar();

        Assert.Equal(AcaoDeDuplicata.Pular, dialogo.Decisao.Acao);
        Assert.True(dialogo.Decisao.AplicarAosDemais);
        Assert.True(dialogo.Fechado.IsCompleted);
    }

    [Fact]
    public void Sem_caixa_visivel_o_para_todos_nunca_vai_na_decisao()
    {
        var dialogo = new DuplicataViewModel("Odisseia", "o.pdf", "3 nov", 1);
        dialogo.AplicarAosDemais = true;

        dialogo.PularCommand.Execute(null);

        Assert.False(dialogo.Decisao.AplicarAosDemais);
    }

    [Fact]
    public async Task Parar_a_importacao_com_a_pergunta_aberta_fecha_o_dialogo_e_encerra_o_lote()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Importar.Roteiro = async (_, resolvedor, _, ct) =>
        {
            var decisao = await resolvedor!.ResolverAsync(Dados.Livro("Meditações"), @"C:\origem\m.pdf", 0, ct);
            Assert.Equal(AcaoDeDuplicata.Pular, decisao.Acao);
            return Resultado<ResumoDoLote>.Ok(Dados.Lote(2, cancelados: ["m.pdf", "b.pdf"]));
        };

        var tarefa = c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);
        await Cenario.AguardarAsync(() => c.Estante.Dialogos.Atual is DuplicataViewModel, "dialogo de duplicata");
        c.Estante.PararImportacaoCommand.Execute(null);
        await tarefa;

        Assert.Null(c.Estante.Dialogos.Atual);
        Assert.False(c.Estante.ImportacaoEmAndamento);
    }

    [Fact]
    public async Task Parar_pede_o_cancelamento_e_mostra_parando()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        var iniciou = new TaskCompletionSource();
        var cancelado = false;
        c.Importar.Roteiro = async (_, _, progresso, ct) =>
        {
            progresso!.Report(Dados.Progresso(1, 2, "a.pdf", FaseDoItem.Copiando));
            iniciou.SetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException)
            {
                cancelado = true;
            }

            return Resultado<ResumoDoLote>.Ok(Dados.Lote(2, cancelados: ["a.pdf", "b.pdf"]));
        };

        var tarefa = c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);
        await iniciou.Task;
        Assert.True(c.Estante.PararImportacaoCommand.CanExecute(null));
        c.Estante.PararImportacaoCommand.Execute(null);

        Assert.Equal("Parando…", c.Estante.TextoDoProgresso);
        Assert.False(c.Estante.PararImportacaoCommand.CanExecute(null));
        await tarefa;

        Assert.True(cancelado);
        Assert.False(c.Estante.ImportacaoEmAndamento);
        Assert.Empty(c.Estante.Avisos.Ativos);
    }

    [Fact]
    public async Task Parar_com_pulados_ja_feitos_avisa_que_a_importacao_parou()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Importar.Roteiro = (_, _, _, _) => Task.FromResult(Resultado<ResumoDoLote>.Ok(Dados.Lote(
            3, pulados: [new ItemPulado("a.pdf", "A")], cancelados: ["b.pdf", "c.pdf"])));

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);

        var aviso = Assert.Single(c.Estante.Avisos.Ativos);
        Assert.StartsWith("Importação parada: 0 entraram, 1 pulado", aviso.Titulo);
    }

    [Fact]
    public async Task Falha_de_um_item_mostra_o_dialogo_de_erro_com_o_texto_do_design_e_mostrar_na_pasta()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        var falha = new FalhaDoItem("relatorio-2019.pdf", CodigosDeErro.Importacao.PdfDanificado);
        c.Importar.Roteiro = (_, _, progresso, _) =>
        {
            progresso!.Report(Dados.Progresso(1, 1, "relatorio-2019.pdf", FaseDoItem.Concluido, falhas: 1, ultima: falha));
            return Task.FromResult(Resultado<ResumoDoLote>.Ok(Dados.Lote(1, falhas: [falha])));
        };

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(new[] { @"C:\origem\relatorio-2019.pdf" });

        var dialogo = Assert.IsType<ErroDeImportacaoViewModel>(c.Estante.Dialogos.Atual);
        Assert.Equal("Não deu para importar “relatorio-2019.pdf”", dialogo.Titulo);
        Assert.Equal(
            "O arquivo está danificado. Ele não entrou na biblioteca. Baixe ou copie o arquivo de novo e importe outra vez.", dialogo.Texto);
        Assert.True(dialogo.PodeMostrarNaPasta);

        dialogo.MostrarNaPastaCommand.Execute(null);
        Assert.Equal([@"C:\origem\relatorio-2019.pdf"], c.Explorador.Mostrados);

        dialogo.OkCommand.Execute(null);
        Assert.Null(c.Estante.Dialogos.Atual);
    }

    [Fact]
    public async Task Varias_falhas_viram_dialogos_em_fila_um_por_vez()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        var f1 = new FalhaDoItem("a.pdf", CodigosDeErro.Importacao.NaoEPdf);
        var f2 = new FalhaDoItem("b.pdf", CodigosDeErro.Importacao.PdfProtegidoPorSenha);
        c.Importar.Roteiro = (_, _, progresso, _) =>
        {
            progresso!.Report(Dados.Progresso(1, 2, "a.pdf", FaseDoItem.Concluido, falhas: 1, ultima: f1));
            progresso.Report(Dados.Progresso(2, 2, "b.pdf", FaseDoItem.Concluido, falhas: 2, ultima: f2));
            return Task.FromResult(Resultado<ResumoDoLote>.Ok(Dados.Lote(2, falhas: [f1, f2])));
        };

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);

        var primeiro = Assert.IsType<ErroDeImportacaoViewModel>(c.Estante.Dialogos.Atual);
        Assert.Contains("a.pdf", primeiro.Titulo);
        primeiro.OkCommand.Execute(null);
        var segundo = Assert.IsType<ErroDeImportacaoViewModel>(c.Estante.Dialogos.Atual);
        Assert.Contains("b.pdf", segundo.Titulo);
        Assert.Contains("O PDF tem senha", segundo.Texto);
    }

    [Fact]
    public async Task Item_de_pasta_acha_o_arquivo_pela_pasta_solta()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Explorador.Tamanhos[@"C:\pasta\x.pdf"] = 10;
        var falha = new FalhaDoItem("x.pdf", CodigosDeErro.Importacao.ArquivoVazio);
        c.Importar.Roteiro = (_, _, progresso, _) =>
        {
            progresso!.Report(Dados.Progresso(1, 1, "x.pdf", FaseDoItem.Concluido, falhas: 1, ultima: falha));
            return Task.FromResult(Resultado<ResumoDoLote>.Ok(Dados.Lote(1, falhas: [falha])));
        };

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(new[] { @"C:\pasta" });

        var dialogo = Assert.IsType<ErroDeImportacaoViewModel>(c.Estante.Dialogos.Atual);
        dialogo.MostrarNaPastaCommand.Execute(null);
        Assert.Equal([@"C:\pasta\x.pdf"], c.Explorador.Mostrados);
    }

    [Fact]
    public async Task Lote_em_andamento_vira_aviso_de_erro()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Importar.Roteiro = (_, _, _, _) => Task.FromResult(
            Resultado<ResumoDoLote>.Falha(Dados.Erro(CodigosDeErro.Lote.LoteEmAndamento)));

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);

        var aviso = Assert.Single(c.Estante.Avisos.Ativos);
        Assert.True(aviso.EhErro);
        Assert.Equal("Já há uma importação em andamento", aviso.Titulo);
        Assert.False(c.Estante.ImportacaoEmAndamento);
    }

    [Fact]
    public async Task Excecao_no_lote_nao_derruba_e_deixa_a_tela_de_volta()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Importar.Roteiro = (_, _, _, _) => throw new InvalidOperationException("defeito");

        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);

        Assert.False(c.Estante.ImportacaoEmAndamento);
        Assert.Contains(c.Estante.Avisos.Ativos, a => a.EhErro);
        Assert.Equal(ModoDaTela.Vazia, c.Estante.Modo);
    }

    [Fact]
    public async Task Nao_importa_duas_vezes_ao_mesmo_tempo()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        var liberar = new TaskCompletionSource();
        c.Importar.Roteiro = async (_, _, _, _) =>
        {
            await liberar.Task;
            return Resultado<ResumoDoLote>.Ok(Dados.Lote(2));
        };

        var primeira = c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);
        await Cenario.AguardarAsync(() => c.Estante.ImportacaoEmAndamento, "importacao em andamento");
        Assert.False(c.Estante.ImportarCommand.CanExecute(null));
        await c.Estante.ImportarCaminhosCommand.ExecuteAsync(DoisPdfs);
        liberar.SetResult();
        await primeira;

        Assert.Single(c.Importar.Chamadas);
    }

    // ---------- importacao com o Leitor aberto (E3-5, LEITOR-ERROS 13.1) ----------

    [Fact]
    public async Task ImportarArquivos_e_o_caminho_do_Ctrl_O_do_Leitor_sem_abrir_o_seletor()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());

        await c.Estante.ImportarArquivosAsync(DoisPdfs);

        Assert.Equal(0, c.Seletor.Chamadas);
        Assert.Equal(DoisPdfs, Assert.Single(c.Importar.Chamadas));
    }

    [Fact]
    public async Task Com_o_Leitor_aberto_a_duplicata_espera_e_o_dialogo_so_aparece_quando_a_Estante_volta()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        DecisaoDeDuplicata? decisao = null;
        c.Importar.Roteiro = async (_, resolvedor, _, ct) =>
        {
            decisao = await resolvedor!.ResolverAsync(Dados.Livro("Meditações"), @"C:\origem\m.pdf", 1, ct);
            return Resultado<ResumoDoLote>.Ok(Dados.Lote(1));
        };
        c.Estante.DefinirVisivel(false); // o Leitor esta na tela

        var tarefa = c.Estante.ImportarArquivosAsync(DoisPdfs);
        await Task.Delay(100);
        Assert.Null(c.Estante.Dialogos.Atual);
        Assert.Null(decisao);

        c.Estante.DefinirVisivel(true);
        await Cenario.AguardarAsync(() => c.Estante.Dialogos.Atual is DuplicataViewModel, "dialogo de duplicata ao voltar");
        ((DuplicataViewModel)c.Estante.Dialogos.Atual!).PularCommand.Execute(null);
        await tarefa;

        Assert.Equal(AcaoDeDuplicata.Pular, decisao!.Value.Acao);
    }

    [Fact]
    public async Task Com_o_Leitor_aberto_avisos_e_resumo_do_fim_ficam_guardados_ate_a_Estante_voltar()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        c.Importar.Roteiro = (_, _, _, _) => Task.FromResult(Resultado<ResumoDoLote>.Ok(Dados.Lote(
            2, importados: [new ItemImportado("a.pdf", Dados.Livro("A"))], pulados: [new ItemPulado("b.pdf", "Meditações")])));
        c.Estante.DefinirVisivel(false);

        await c.Estante.ImportarArquivosAsync(DoisPdfs);

        var guardados = c.Estante.AvisosRetidos;
        Assert.True(guardados > 0, "o resumo do fim deveria ter ficado guardado");
        Assert.Empty(c.Estante.Avisos.Ativos);

        c.Estante.DefinirVisivel(true);

        Assert.Equal(0, c.Estante.AvisosRetidos);
        Assert.NotEmpty(c.Estante.Avisos.Ativos);
    }
}
