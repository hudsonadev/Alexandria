using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Estante;

public sealed class EdicaoDaEstanteTests
{
    private static async Task<(Cenario Cenario, LivroId Id)> ComUmLivro()
    {
        var c = new Cenario();
        var id = LivroId.Novo();
        await c.CarregarCom(Dados.Estado(Dados.Resumo("Odisseia", "Homero", id: id), Dados.Resumo("Outro")));
        return (c, id);
    }

    [Fact]
    public async Task Editar_abre_o_dialogo_com_titulo_e_autor_atuais()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;

        _ = c.Estante.EditarLivroCommand.ExecuteAsync(c.Estante.Livros[0]);

        var dialogo = Assert.IsType<EdicaoViewModel>(c.Estante.Dialogos.Atual);
        Assert.Equal("Odisseia", dialogo.Titulo);
        Assert.Equal("Homero", dialogo.Autor);
        Assert.Equal("Editar informações", dialogo.NomeAcessivel);
    }

    [Fact]
    public async Task Salvar_chama_o_caso_de_uso_fecha_o_dialogo_e_recarrega_sem_aviso()
    {
        var (c, id) = await ComUmLivro();
        using var _c = c;
        var consultasAntes = c.Consultar.Consultas.Count;
        var tarefa = c.Estante.EditarLivroCommand.ExecuteAsync(c.Estante.Livros[0]);
        var dialogo = (EdicaoViewModel)c.Estante.Dialogos.Atual!;

        dialogo.Titulo = "A Odisseia";
        dialogo.Autor = "Homero (trad.)";
        await dialogo.SalvarCommand.ExecuteAsync(null);
        await tarefa;

        var chamada = Assert.Single(c.Editar.Chamadas);
        Assert.Equal(id, chamada.Id);
        Assert.Equal(new MetadadosEditaveis("A Odisseia", "Homero (trad.)"), chamada.Novos);
        Assert.Null(c.Estante.Dialogos.Atual);
        Assert.Empty(c.Estante.Avisos.Ativos);
        Assert.Equal(consultasAntes + 1, c.Consultar.Consultas.Count);
    }

    [Fact]
    public async Task Titulo_vazio_e_recusado_com_a_mensagem_e_o_dialogo_continua_aberto()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        _ = c.Estante.EditarLivroCommand.ExecuteAsync(c.Estante.Livros[0]);
        var dialogo = (EdicaoViewModel)c.Estante.Dialogos.Atual!;

        dialogo.Titulo = "   ";
        await dialogo.SalvarCommand.ExecuteAsync(null);

        Assert.Equal("Escreva um título.", dialogo.MensagemDoTitulo);
        Assert.True(dialogo.TemMensagemDoTitulo);
        Assert.Empty(c.Editar.Chamadas);
        Assert.Same(dialogo, c.Estante.Dialogos.Atual);

        dialogo.Titulo = "Odisseia";
        Assert.False(dialogo.TemMensagemDoTitulo);
    }

    [Fact]
    public async Task Titulo_longo_demais_diz_o_limite_exato()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        _ = c.Estante.EditarLivroCommand.ExecuteAsync(c.Estante.Livros[0]);
        var dialogo = (EdicaoViewModel)c.Estante.Dialogos.Atual!;
        c.Editar.Resposta = (_, _) => Resultado<Livro>.Falha(Dados.Erro(CodigosDeErro.Metadados.TituloLongoDemais));

        await dialogo.SalvarCommand.ExecuteAsync(null);

        Assert.Equal($"Use até {Alexandria.Application.Catalogo.Metadados.HeuristicaDeMetadados.TamanhoMaximo} caracteres.", dialogo.MensagemDoTitulo);
        Assert.Equal("Use até 500 caracteres.", EdicaoViewModel.MensagemDeLimite);
        Assert.Null(dialogo.MensagemDoAutor);
    }

    [Fact]
    public async Task Recusa_do_caso_de_uso_aparece_junto_do_campo_certo()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        _ = c.Estante.EditarLivroCommand.ExecuteAsync(c.Estante.Livros[0]);
        var dialogo = (EdicaoViewModel)c.Estante.Dialogos.Atual!;
        c.Editar.Resposta = (_, _) => Resultado<Livro>.Falha(Dados.Erro(CodigosDeErro.Metadados.AutorLongoDemais));

        await dialogo.SalvarCommand.ExecuteAsync(null);

        Assert.Equal("Use até 500 caracteres.", dialogo.MensagemDoAutor);
        Assert.Null(dialogo.MensagemDoTitulo);
        Assert.Same(dialogo, c.Estante.Dialogos.Atual);
    }

    [Fact]
    public async Task Falha_de_gravacao_mantem_o_dialogo_com_mensagem_geral()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        _ = c.Estante.EditarLivroCommand.ExecuteAsync(c.Estante.Livros[0]);
        var dialogo = (EdicaoViewModel)c.Estante.Dialogos.Atual!;
        c.Editar.Resposta = (_, _) => Resultado<Livro>.Falha(Dados.Erro(CodigosDeErro.Persistencia.FalhaAoGravar));

        await dialogo.SalvarCommand.ExecuteAsync(null);

        Assert.True(dialogo.TemMensagemGeral);
        Assert.False(dialogo.Salvando);
        Assert.Same(dialogo, c.Estante.Dialogos.Atual);
    }

    [Fact]
    public async Task Livro_que_sumiu_fecha_o_dialogo_avisa_e_recarrega()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        var tarefa = c.Estante.EditarLivroCommand.ExecuteAsync(c.Estante.Livros[0]);
        var dialogo = (EdicaoViewModel)c.Estante.Dialogos.Atual!;
        c.Editar.Resposta = (_, _) => Resultado<Livro>.Falha(Dados.Erro(CodigosDeErro.Catalogo.LivroNaoEncontrado));

        await dialogo.SalvarCommand.ExecuteAsync(null);
        await tarefa;

        Assert.Null(c.Estante.Dialogos.Atual);
        Assert.Contains(c.Estante.Avisos.Ativos, a => a.EhErro && a.Titulo.Contains("não está mais"));
    }

    [Fact]
    public async Task Cancelar_nao_chama_o_caso_de_uso_nem_recarrega()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        var consultasAntes = c.Consultar.Consultas.Count;
        var tarefa = c.Estante.EditarLivroCommand.ExecuteAsync(c.Estante.Livros[0]);

        c.Estante.Dialogos.Atual!.Cancelar();
        await tarefa;

        Assert.Empty(c.Editar.Chamadas);
        Assert.Equal(consultasAntes, c.Consultar.Consultas.Count);
    }

    [Fact]
    public async Task Editar_um_item_pendente_nao_faz_nada()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Vazio());
        var pendente = LivroItemViewModel.Pendente("a.pdf", SituacaoNaGrade.NaFila);

        await c.Estante.EditarLivroCommand.ExecuteAsync(pendente);

        Assert.Null(c.Estante.Dialogos.Atual);
    }
}

public sealed class RemocaoDaEstanteTests
{
    private static async Task<(Cenario Cenario, LivroId Id)> ComUmLivro()
    {
        var c = new Cenario();
        var id = LivroId.Novo();
        await c.CarregarCom(Dados.Estado(Dados.Resumo("Odisseia", "Homero", id: id), Dados.Resumo("Outro")));
        return (c, id);
    }

    private static async Task<(Task Tarefa, RemocaoViewModel Dialogo)> IniciarAsync(Cenario c)
    {
        var tarefa = c.Estante.RemoverLivroCommand.ExecuteAsync(c.Estante.Livros[0]);
        await Cenario.AguardarAsync(() => c.Estante.Dialogos.Atual is RemocaoViewModel, "dialogo de remocao");
        return (tarefa, (RemocaoViewModel)c.Estante.Dialogos.Atual!);
    }

    [Fact]
    public async Task O_dialogo_traz_a_perda_das_anotacoes_com_o_texto_aprovado_e_so_da_biblioteca_marcada()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;

        var (tarefa, dialogo) = await IniciarAsync(c);

        Assert.Equal("Remover “Odisseia”?", dialogo.Titulo);
        Assert.Equal("Nas duas opções, os 2 marcadores, 3 destaques e 1 nota deste livro são apagados de vez.", dialogo.TextoDaPerda);
        Assert.True(dialogo.SoDaBiblioteca);
        Assert.False(dialogo.ApagarOPdf);
        Assert.Equal("Remover", dialogo.TextoDoBotao);
        Assert.False(dialogo.BotaoEhPerigoCheio);

        dialogo.Cancelar();
        await tarefa;
    }

    [Fact]
    public async Task Confirmar_so_da_biblioteca_remove_recarrega_e_avisa_que_o_pdf_continua_na_pasta()
    {
        var (c, id) = await ComUmLivro();
        using var _c = c;
        var (tarefa, dialogo) = await IniciarAsync(c);
        var consultasAntes = c.Consultar.Consultas.Count;

        dialogo.ConfirmarCommand.Execute(null);
        await tarefa;

        Assert.Equal([(id, ModoRemocao.SoDaBiblioteca)], c.Remover.Chamadas);
        Assert.Equal(consultasAntes + 1, c.Consultar.Consultas.Count);
        var aviso = Assert.Single(c.Estante.Avisos.Ativos);
        Assert.Equal("“Odisseia” saiu da biblioteca", aviso.Titulo);
        Assert.Equal("2 marcadores, 3 destaques e 1 nota apagados. O PDF continua na pasta da biblioteca.", aviso.Detalhe);
        Assert.Equal(IconeDoAviso.Lixeira, aviso.Icone);
        Assert.False(aviso.EhErro);
        c.Relogio.Avancar(AvisosViewModel.Duracao);
        Assert.Empty(c.Estante.Avisos.Ativos);
    }

    [Fact]
    public async Task Apagar_tambem_o_pdf_muda_o_botao_para_perigo_e_avisa_da_lixeira()
    {
        var (c, id) = await ComUmLivro();
        using var _c = c;
        c.Remover.Resposta = Resultado<RelatorioRemocao>.Ok(new RelatorioRemocao(
            "Odisseia", new ContagemRemocao(3, 1, 0), ModoRemocao.ApagarTambemOPdf, DestinoDoPdf.EnviadoParaLixeira, null, null));
        var (tarefa, dialogo) = await IniciarAsync(c);

        dialogo.ApagarOPdf = true;

        Assert.False(dialogo.SoDaBiblioteca);
        Assert.Equal("Remover e apagar o PDF", dialogo.TextoDoBotao);
        Assert.True(dialogo.BotaoEhPerigoCheio);

        dialogo.ConfirmarCommand.Execute(null);
        await tarefa;

        Assert.Equal([(id, ModoRemocao.ApagarTambemOPdf)], c.Remover.Chamadas);
        Assert.Equal("3 destaques e 1 nota apagados. O PDF foi para a Lixeira do Windows.", Assert.Single(c.Estante.Avisos.Ativos).Detalhe);
    }

    [Fact]
    public async Task Cancelar_nao_remove_nada()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        var (tarefa, dialogo) = await IniciarAsync(c);

        dialogo.Cancelar();
        await tarefa;

        Assert.Empty(c.Remover.Chamadas);
        Assert.Empty(c.Estante.Avisos.Ativos);
        Assert.Equal(2, c.Estante.Livros.Count);
    }

    [Fact]
    public async Task Lixeira_que_falhou_avisa_e_o_aviso_fica_ate_fechar()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        c.Remover.Resposta = Resultado<RelatorioRemocao>.Ok(new RelatorioRemocao(
            "Odisseia", new ContagemRemocao(0, 0, 0), ModoRemocao.ApagarTambemOPdf, DestinoDoPdf.NaoFoiParaALixeira,
            Dados.Erro(CodigosDeErro.Remocao.PdfNaoFoiParaALixeira), CodigosDeErro.Armazenamento.LixeiraIndisponivel));
        var (tarefa, dialogo) = await IniciarAsync(c);
        dialogo.ApagarOPdf = true;

        dialogo.ConfirmarCommand.Execute(null);
        await tarefa;

        var aviso = Assert.Single(c.Estante.Avisos.Ativos);
        Assert.Equal("O PDF não foi para a Lixeira e continua na pasta da biblioteca.", aviso.Detalhe);
        Assert.True(aviso.FicaAteFechar);
        c.Relogio.Avancar(TimeSpan.FromMinutes(1));
        Assert.Single(c.Estante.Avisos.Ativos);
    }

    [Fact]
    public async Task Falha_ao_remover_avisa_com_erro_e_nada_mudou()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        c.Remover.Resposta = Resultado<RelatorioRemocao>.Falha(Dados.Erro(CodigosDeErro.Remocao.FalhaAoRemover));
        var (tarefa, dialogo) = await IniciarAsync(c);

        dialogo.ConfirmarCommand.Execute(null);
        await tarefa;

        var aviso = Assert.Single(c.Estante.Avisos.Ativos);
        Assert.True(aviso.EhErro);
        Assert.Equal("Não deu para remover “Odisseia”", aviso.Titulo);
        Assert.Equal("O livro e o PDF continuam como estavam.", aviso.Detalhe);
    }

    [Fact]
    public async Task Falha_da_previa_nao_abre_o_dialogo()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        c.Previsao.Resposta = Resultado<PrevisaoDeRemocao>.Falha(Dados.Erro(CodigosDeErro.Persistencia.FalhaAoLer));

        await c.Estante.RemoverLivroCommand.ExecuteAsync(c.Estante.Livros[0]);

        Assert.Null(c.Estante.Dialogos.Atual);
        Assert.Single(c.Estante.Avisos.Ativos);
    }

    [Fact]
    public async Task Livro_que_ja_saiu_recarrega_a_lista()
    {
        var (c, _) = await ComUmLivro();
        using var _c = c;
        c.Previsao.Resposta = Resultado<PrevisaoDeRemocao>.Falha(Dados.Erro(CodigosDeErro.Catalogo.LivroNaoEncontrado));
        var consultasAntes = c.Consultar.Consultas.Count;

        await c.Estante.RemoverLivroCommand.ExecuteAsync(c.Estante.Livros[0]);

        Assert.Equal(consultasAntes + 1, c.Consultar.Consultas.Count);
    }

    [Fact]
    public void Sem_anotacoes_o_aviso_de_remocao_so_fala_do_pdf()
    {
        var aviso = EstanteViewModel.AvisoDeRemocao(new RelatorioRemocao(
            "X", new ContagemRemocao(0, 0, 0), ModoRemocao.SoDaBiblioteca, DestinoDoPdf.ContinuaNaPasta, null, null));

        Assert.Equal("O PDF continua na pasta da biblioteca.", aviso.Detalhe);
    }
}
