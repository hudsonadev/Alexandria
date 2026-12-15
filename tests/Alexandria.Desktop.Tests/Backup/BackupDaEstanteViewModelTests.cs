using Alexandria.Application.Backup;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Backup;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Backup;

/// <summary>E6-5 parte 2: os estados do desenho (menu, barra, avisos, bloqueios, restauracao) contra um servico de backup falso.</summary>
public sealed class BackupDaEstanteViewModelTests
{
    private static ProgressoDaOperacao Progresso(EtapaDaOperacao etapa, int atual, int total) =>
        new(TipoDeOperacaoDeBackup.Backup, etapa, atual, total, atual, total);

    private static CodigoErro Codigo(string valor) => new(valor);

    /// <summary>Erro da logica: os codigos do catalogo usam a mensagem padrao; os que a tela nao conhece (nao ha no catalogo) levam uma mensagem ASCII qualquer.</summary>
    private static Erro Erro(string codigo, DetalheDoErro? detalhe = null)
    {
        var c = Codigo(codigo);
        try
        {
            return detalhe is null ? CodigosDeErro.ErroPadrao(c) : CodigosDeErro.ErroPadrao(c, detalhe);
        }
        catch (ArgumentException)
        {
            return new Erro(c, "Mensagem da logica sem acento que nao deve aparecer", detalhe);
        }
    }

    // ---- menu ----

    [Fact]
    public void Menu_sem_pasta_lembrada_pergunta_a_pasta_e_diz_que_nao_ha_backup()
    {
        using var c = new CenarioDeBackup();
        var menu = c.Backup.CriarMenu();
        Assert.Equal(["Fazer backup…", "Restaurar backup…", "Abrir pasta da biblioteca"], menu.Itens.Select(i => i.Rotulo));
        Assert.All(menu.Itens, i => Assert.True(i.Habilitado));
        Assert.Null(menu.Itens[0].Subtitulo);
        Assert.Equal("Nenhum backup ainda", menu.LinhaMeta);
    }

    [Fact]
    public void Menu_com_pasta_lembrada_mostra_a_pasta_e_o_ultimo_backup()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        c.Servico.UltimoBackup = new UltimoBackup(new DateTimeOffset(2026, 12, 12, 14, 2, 0, TimeSpan.Zero), "x.alexandria-backup", 11, false);
        var menu = c.Backup.CriarMenu();
        Assert.Equal(["Fazer backup", "Fazer backup em outra pasta…", "Restaurar backup…", "Abrir pasta da biblioteca"], menu.Itens.Select(i => i.Rotulo));
        Assert.Equal(@"em D:\Backups", menu.Itens[0].Subtitulo);
        Assert.Equal("Último backup: hoje, 14:02", menu.LinhaMeta);
    }

    [Fact]
    public void Menu_durante_importacao_desabilita_backup_e_restaurar_com_o_motivo_escrito_e_mantem_abrir_pasta()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        c.Servico.ImportacaoEmAndamento = true;
        var menu = c.Backup.CriarMenu();
        Assert.False(menu.Itens[0].Habilitado);
        Assert.False(menu.Itens[1].Habilitado);
        Assert.False(menu.Itens[2].Habilitado);
        Assert.True(menu.Itens[3].Habilitado);
        Assert.Equal("Backup e restauração indisponíveis até a importação terminar", menu.LinhaMeta);
        Assert.Contains("indisponível", menu.Itens[0].NomeAcessivel);
        Assert.Equal(menu.LinhaMeta, menu.Itens[2].Dica);
        Assert.Equal(@"em D:\Backups", menu.Itens[0].Subtitulo); // o subtitulo continua escrito; so o item fica tinta3
    }

    [Theory]
    [InlineData(EstadoDoBackup.FazendoBackup, "Backup e restauração indisponíveis até o backup terminar")]
    [InlineData(EstadoDoBackup.PreparandoRestauracao, "Backup e restauração indisponíveis até a restauração ser preparada")]
    public void Menu_depois_de_iniciar_uma_operacao_escreve_o_motivo_da_operacao(EstadoDoBackup estado, string esperado)
    {
        using var c = new CenarioDeBackup();
        c.Servico.MudarEstado(estado);
        Assert.Equal(esperado, c.Backup.CriarMenu().LinhaMeta);
    }

    [Fact]
    public void Abrir_pasta_da_biblioteca_usa_o_explorador_falso()
    {
        using var c = new CenarioDeBackup();
        c.Backup.AbrirPastaDaBibliotecaCommand.Execute(null);
        Assert.Equal([@"C:\ALEXANDRIA-teste\dados\livros"], c.Explorador.PastasAbertas);
    }

    // ---- fazer backup ----

    [Fact]
    public async Task Fazer_backup_sem_pasta_abre_o_seletor_e_cancelar_o_seletor_nao_faz_nada()
    {
        using var c = new CenarioDeBackup();
        c.Escolhedor.Pasta = null;
        await c.Backup.FazerBackupCommand.ExecuteAsync(null);
        Assert.Equal(1, c.Escolhedor.Pedidos);
        Assert.Empty(c.Servico.PastasDoBackup);
        Assert.Empty(c.Avisos);
        Assert.False(c.Backup.MostrarBackupNaBarra);
    }

    [Fact]
    public async Task Fazer_backup_com_pasta_lembrada_nao_abre_seletor_e_mostra_a_barra_ate_terminar()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        var tarefa = c.Backup.FazerBackupCommand.ExecuteAsync(null);
        await CenarioDeBackup.EsperarAsync(() => c.Backup.MostrarBackupNaBarra, "barra de backup");
        Assert.Equal(0, c.Escolhedor.Pedidos);
        Assert.Equal("Preparando a cópia", c.Backup.TextoDoBackup);
        Assert.True(c.Backup.PodeCancelarOBackup);
        c.Servico.LiberarBackup();
        await tarefa;
        Assert.False(c.Backup.MostrarBackupNaBarra);
    }

    [Theory]
    [InlineData(EtapaDaOperacao.Snapshot, 0, 0, "Preparando a cópia", "Preparando a cópia", true)]
    [InlineData(EtapaDaOperacao.Empacotando, 5, 13, "Copiando 5 de 13 arquivos", "Copiando 5 de 13", true)]
    [InlineData(EtapaDaOperacao.Verificando, 9, 13, "Conferindo 9 de 13 arquivos", "Conferindo 9 de 13", true)]
    [InlineData(EtapaDaOperacao.Concluindo, 0, 0, "Concluindo", "Concluindo", false)]
    public async Task Barra_mostra_cada_etapa_com_N_de_M_e_o_Cancelar_some_em_Concluindo(
        EtapaDaOperacao etapa, int atual, int total, string texto, string curto, bool podeCancelar)
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        c.Servico.ProgressoParaEmitir.Add(Progresso(etapa, atual, total));
        var tarefa = c.Backup.FazerBackupCommand.ExecuteAsync(null);
        await CenarioDeBackup.EsperarAsync(() => c.Backup.EtapaDoBackup == etapa && c.Backup.MostrarBackupNaBarra, "etapa " + etapa);
        Assert.Equal(texto, c.Backup.TextoDoBackup);
        Assert.Equal(curto, c.Backup.TextoCurtoDoBackup);
        Assert.Equal(podeCancelar, c.Backup.PodeCancelarOBackup);
        Assert.Equal(podeCancelar, c.Backup.CancelarBackupCommand.CanExecute(null));
        c.Servico.LiberarBackup();
        await tarefa;
    }

    [Fact]
    public async Task Barra_so_avanca_e_o_anuncio_nunca_leva_o_numero_do_arquivo()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        c.Servico.ProgressoParaEmitir.Add(Progresso(EtapaDaOperacao.Empacotando, 9, 13));
        c.Servico.ProgressoParaEmitir.Add(Progresso(EtapaDaOperacao.Empacotando, 10, 13));
        var tarefa = c.Backup.FazerBackupCommand.ExecuteAsync(null);
        await CenarioDeBackup.EsperarAsync(() => c.Backup.ArquivoAtual == 10, "progresso");
        Assert.DoesNotContain("10", c.Backup.AnuncioDoBackup);
        Assert.True(c.Backup.FracaoDoBackup is > 0 and < 1);
        c.Servico.LiberarBackup();
        await tarefa;
    }

    [Fact]
    public async Task Cancelar_o_backup_para_sem_aviso_sem_erro_e_a_barra_some()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        var tarefa = c.Backup.FazerBackupCommand.ExecuteAsync(null);
        await CenarioDeBackup.EsperarAsync(() => c.Backup.PodeCancelarOBackup, "cancelavel");
        c.Backup.CancelarBackupCommand.Execute(null);
        await tarefa;
        Assert.False(c.Backup.MostrarBackupNaBarra);
        Assert.Empty(c.Avisos);
        Assert.Equal("Para o backup e apaga o arquivo incompleto", c.Backup.DicaDoCancelar);
    }

    [Fact]
    public async Task Backup_concluido_publica_o_aviso_que_fica_ate_fechar_com_caminho_e_resumo_e_mostrar_na_pasta()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        c.Servico.RespostaDoBackup = Resultado<InfoBackup>.Ok(ServicoDeBackupFalso.InfoDeTeste());
        await c.Backup.FazerBackupCommand.ExecuteAsync(null);
        var aviso = Assert.Single(c.Avisos);
        Assert.Equal("Backup salvo", aviso.Titulo);
        Assert.True(aviso.FicaAteFechar);
        Assert.Equal(IconeDoAviso.Importar, aviso.Icone);
        Assert.Equal(@"D:\Backups\ALEXANDRIA-2026-12-05-0930.alexandria-backup", aviso.Rodape[0]);
        Assert.Contains("11 livros · 1,2 GB", aviso.Rodape[1]);
        Assert.Equal(["Mostrar na pasta"], aviso.Acoes.Select(a => a.Rotulo));
        aviso.Acoes[0].Comando.Execute(null);
        Assert.Equal([@"D:\Backups\ALEXANDRIA-2026-12-05-0930.alexandria-backup"], c.Explorador.Mostrados);
    }

    [Fact]
    public async Task Backup_concluido_com_ausentes_resolve_os_titulos_pelo_id_e_oferece_Ver_quais()
    {
        using var c = new CenarioDeBackup();
        var odisseia = Dados.Resumo("Odisseia", "Homero");
        var iliada = Dados.Resumo("Ilíada", "Homero");
        await c.CarregarLivrosAsync(odisseia, iliada);
        c.Servico.PastaLembrada = @"D:\Backups";
        c.Servico.RespostaDoBackup = Resultado<InfoBackup>.Ok(ServicoDeBackupFalso.InfoDeTeste(
            ausentes: [$"livros/{odisseia.Id}/odisseia.pdf"], divergentes: [$"livros/{iliada.Id}/iliada.pdf"]));
        await c.Backup.FazerBackupCommand.ExecuteAsync(null);
        var aviso = Assert.Single(c.Avisos);
        Assert.Equal("Backup salvo, mas 1 PDF não estava na pasta", aviso.Titulo);
        Assert.StartsWith("Odisseia entrou com as anotações, sem o PDF.", aviso.Detalhe);
        Assert.Contains("Ilíada mudou desde a importação e entrou como está hoje.", aviso.Detalhe);
        Assert.Equal(["Ver quais", "Mostrar na pasta"], aviso.Acoes.Select(a => a.Rotulo));
        aviso.Acoes[0].Comando.Execute(null);
        var lista = await c.EsperarDialogoAsync<AusentesViewModel>();
        Assert.Equal("PDFs que ficaram fora do backup", lista.Titulo);
        Assert.Equal("Odisseia", Assert.Single(lista.Ausentes).Titulo);
        Assert.Equal("odisseia.pdf", lista.Ausentes[0].Arquivo);
        Assert.Equal("Ilíada", Assert.Single(lista.Divergentes).Titulo);
        lista.Cancelar();
    }

    [Fact]
    public async Task Titulos_fora_da_estante_vem_da_consulta_e_quando_nem_todos_se_resolvem_o_aviso_nao_cita_nomes()
    {
        using var c = new CenarioDeBackup();
        var id = LivroId.Novo();
        c.Servico.LivrosSemPdf = new LivrosSemPdf(1, [new LivroSemPdf(id, "Fora da lista")]);
        c.Servico.PastaLembrada = @"D:\Backups";
        c.Servico.RespostaDoBackup = Resultado<InfoBackup>.Ok(ServicoDeBackupFalso.InfoDeTeste(ausentes: [$"livros/{id}/a.pdf", $"livros/{LivroId.Novo()}/b.pdf"]));
        await c.Backup.FazerBackupCommand.ExecuteAsync(null);
        var aviso = Assert.Single(c.Avisos);
        Assert.Equal("Backup salvo, mas 2 PDFs não estavam na pasta", aviso.Titulo);
        Assert.StartsWith("Eles entraram com as anotações, sem o PDF.", aviso.Detalhe);
    }

    // ---- erros do backup ----

    public static TheoryData<string, SubcausaDoErro, string> ErrosDeBackup => new()
    {
        { "backup_destino_invalido", SubcausaDoErro.PastaInexistente, "Tentar de novo|Escolher outra pasta…" },
        { "backup_destino_invalido", SubcausaDoErro.SemPermissao, "Escolher outra pasta…" },
        { "backup_destino_invalido", SubcausaDoErro.DentroDoAplicativo, "Escolher outra pasta…" },
        { "backup_sem_espaco", SubcausaDoErro.EspacoInsuficienteNoDestino, "Tentar de novo|Escolher outra pasta…" },
        { "backup_sem_espaco", SubcausaDoErro.EspacoInsuficienteNaPastaDoAplicativo, "Tentar de novo" },
        { "backup_sem_espaco", SubcausaDoErro.DiscoCheioDuranteAGravacao, "Tentar de novo|Escolher outra pasta…" },
        { "backup_falha_snapshot", SubcausaDoErro.Nenhuma, "Tentar de novo" },
        { "backup_falha_empacotar", SubcausaDoErro.Nenhuma, "Tentar de novo|Escolher outra pasta…" },
        { "backup_verificacao_falhou", SubcausaDoErro.Nenhuma, "Tentar de novo|Escolher outra pasta…" },
        { "backup_destino_invalido", (SubcausaDoErro)9999, "Tentar de novo|Escolher outra pasta…" },
        { "codigo_que_a_tela_nao_conhece", SubcausaDoErro.Nenhuma, "Tentar de novo|Escolher outra pasta…" },
    };

    [Theory]
    [MemberData(nameof(ErrosDeBackup))]
    public async Task Cada_erro_de_backup_mostra_texto_do_desenho_nunca_o_da_logica_e_o_generico_cobre_o_desconhecido(
        string codigo, SubcausaDoErro subcausa, string acoesEsperadas)
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        var erro = Erro(codigo, subcausa == SubcausaDoErro.Nenhuma ? null : new DetalheDoErro(subcausa, 3_000_000_000, 1_000_000_000));
        c.Servico.RespostaDoBackup = Resultado<InfoBackup>.Falha(erro);
        await c.Backup.FazerBackupCommand.ExecuteAsync(null);
        var aviso = Assert.Single(c.Avisos);
        Assert.True(aviso.EhErro);
        Assert.True(aviso.FicaAteFechar);
        Assert.NotEqual(IconeDoAviso.Importar, aviso.Icone);
        Assert.False(string.IsNullOrWhiteSpace(aviso.Titulo));
        if (!string.IsNullOrEmpty(erro.Mensagem))
        {
            Assert.DoesNotContain(erro.Mensagem, aviso.Titulo + " " + aviso.Detalhe);
        }

        Assert.Equal(acoesEsperadas, string.Join("|", aviso.Acoes.Select(a => a.Rotulo)));
    }

    [Fact]
    public async Task Erro_de_backup_Tentar_de_novo_refaz_o_backup_na_mesma_pasta_e_o_aviso_some()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        c.Servico.RespostaDoBackup = Resultado<InfoBackup>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Backup.FalhaNoSnapshot));
        await c.Backup.FazerBackupCommand.ExecuteAsync(null);
        var aviso = Assert.Single(c.Avisos);
        c.Servico.RespostaDoBackup = Resultado<InfoBackup>.Ok(ServicoDeBackupFalso.InfoDeTeste());
        aviso.Acoes.First(a => a.Rotulo == "Tentar de novo").Comando.Execute(null);
        await CenarioDeBackup.EsperarAsync(() => c.Avisos.Any(a => a.Titulo == "Backup salvo"), "segundo backup");
        Assert.DoesNotContain(aviso, c.Avisos);
        Assert.Equal(2, c.Servico.PastasDoBackup.Count);
    }

    [Fact]
    public async Task Erro_de_backup_Escolher_outra_pasta_cancelada_no_seletor_mantem_o_aviso()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        c.Servico.RespostaDoBackup = Resultado<InfoBackup>.Falha(
            CodigosDeErro.ErroPadrao(CodigosDeErro.Backup.DestinoInvalido, new DetalheDoErro(SubcausaDoErro.SemPermissao)));
        await c.Backup.FazerBackupCommand.ExecuteAsync(null);
        var aviso = Assert.Single(c.Avisos);
        c.Escolhedor.Pasta = null;
        aviso.Acoes.First(a => a.Rotulo == "Escolher outra pasta…").Comando.Execute(null);
        await CenarioDeBackup.EsperarAsync(() => c.Escolhedor.Pedidos == 1, "seletor");
        Assert.Contains(aviso, c.Avisos);
        Assert.Single(c.Servico.PastasDoBackup);
    }

    // ---- bloqueios ----

    [Fact]
    public async Task Durante_o_backup_importar_remover_e_editar_ficam_indisponiveis_com_o_motivo_e_voltam_depois()
    {
        using var c = new CenarioDeBackup();
        await c.CarregarLivrosAsync(Dados.Resumo("Odisseia", "Homero"));
        var item = c.Estante.Livros.First(l => l.EhLivro);
        Assert.True(c.Estante.ImportarCommand.CanExecute(null));
        Assert.True(item.RemoverCommand.CanExecute(null));

        c.Servico.PastaLembrada = @"D:\Backups";
        var tarefa = c.Backup.FazerBackupCommand.ExecuteAsync(null);
        await CenarioDeBackup.EsperarAsync(() => c.Estante.BloqueadoPorBackup, "bloqueio");
        Assert.False(c.Estante.ImportarCommand.CanExecute(null));
        Assert.False(item.RemoverCommand.CanExecute(null));
        Assert.False(item.EditarCommand.CanExecute(null));
        Assert.True(item.AbrirCommand.CanExecute(null)); // ler continua
        Assert.Equal("Indisponível até o backup terminar", item.MotivoDoBloqueio);
        Assert.Equal("Remover indisponível até o backup terminar", c.Estante.AnuncioDeRemocaoIndisponivel);
        Assert.Equal("Espere o backup terminar para importar", c.Estante.TextoDoVeuBloqueado);

        c.Servico.LiberarBackup();
        await tarefa;
        Assert.False(c.Estante.BloqueadoPorBackup);
        Assert.True(c.Estante.ImportarCommand.CanExecute(null));
        Assert.True(item.RemoverCommand.CanExecute(null));
        Assert.Null(item.MotivoDoBloqueio);
    }

    [Fact]
    public async Task Importar_caminhos_arrastados_durante_o_backup_nao_chama_o_caso_de_uso()
    {
        using var c = new CenarioDeBackup();
        c.Servico.MudarEstado(EstadoDoBackup.FazendoBackup);
        await c.Estante.ImportarArquivosAsync(["C:\\x.pdf"]);
        Assert.Empty(c.Base.Importar.Chamadas);
    }

    [Fact]
    public async Task Livro_que_chega_durante_o_bloqueio_ja_nasce_bloqueado()
    {
        using var c = new CenarioDeBackup();
        c.Servico.MudarEstado(EstadoDoBackup.PreparandoRestauracao);
        await c.CarregarLivrosAsync(Dados.Resumo("Novo", "A"));
        Assert.Equal("Indisponível até a restauração ser preparada", c.Estante.Livros.First(l => l.EhLivro).MotivoDoBloqueio);
    }

    // ---- legenda "Sem o PDF" ----

    [Fact]
    public async Task Livro_sem_o_PDF_mostra_a_legenda_Sem_o_PDF_e_abrir_continua_pedindo_a_abertura()
    {
        using var c = new CenarioDeBackup();
        var resumo = Dados.Resumo("Odisseia", "Homero") with { PdfAusente = true };
        await c.CarregarLivrosAsync(resumo);
        var item = c.Estante.Livros.First(l => l.EhLivro);
        Assert.True(item.PdfAusente);
        Assert.True(item.MostrarSemOPdf);
        Assert.False(item.MostrarAvisoDigitalizado);
        Assert.Equal("Sem o PDF", LivroItemViewModel.TextoSemOPdf);
        Assert.Contains("sem o PDF", item.NomeAcessivel);
        LivroId? aberto = null;
        c.Estante.AbrirLivroSolicitado += (_, id) => aberto = id;
        item.AbrirCommand.Execute(null);
        Assert.Equal(resumo.Id, aberto); // a abertura cai no erro A-01 ja aprovado
    }

    [Fact]
    public async Task Livro_com_o_PDF_nao_mostra_a_legenda()
    {
        using var c = new CenarioDeBackup();
        await c.CarregarLivrosAsync(Dados.Resumo("Odisseia", "Homero"));
        var item = c.Estante.Livros.First(l => l.EhLivro);
        Assert.False(item.MostrarSemOPdf);
        Assert.DoesNotContain("sem o PDF", item.NomeAcessivel);
    }

    // ---- restaurar ----

    private static async Task<RestaurarViewModel> AbrirPerguntaAsync(CenarioDeBackup c, string arquivo = @"D:\Backups\a.alexandria-backup")
    {
        c.Escolhedor.Arquivo = arquivo;
        _ = c.Backup.RestaurarCommand.ExecuteAsync(null);
        return await c.EsperarDialogoAsync<RestaurarViewModel>();
    }

    [Fact]
    public async Task Pergunta_mostra_a_tabela_Agora_x_No_backup_e_Cancelar_e_a_saida_segura()
    {
        using var c = new CenarioDeBackup();
        var pergunta = await AbrirPerguntaAsync(c);
        Assert.Equal("Restaurar o backup de 5 dez, 09:30?", pergunta.Titulo);
        Assert.Equal(
            ["Livros: agora 12, no backup 11", "Marcadores: agora 5, no backup 4", "Destaques: agora 8, no backup 6", "Notas: agora 9, no backup 7"],
            pergunta.Tabela.Select(l => l.NomeAcessivel));
        Assert.Equal("Isso não pode ser desfeito.", pergunta.NaoPodeSerDesfeito);
        Assert.False(pergunta.TemAvisoDeVersao);
        Assert.False(pergunta.TemAvisoDeAusentes);
        pergunta.Cancelar(); // Esc
        await pergunta.Fechado;
        Assert.Equal(DecisaoDaPergunta.Cancelar, pergunta.Decisao);
        Assert.Empty(c.Servico.ArquivosRestaurados);
    }

    [Fact]
    public async Task Pergunta_com_versao_antiga_e_ausentes_mostra_os_dois_avisos_com_plural_certo()
    {
        using var c = new CenarioDeBackup();
        c.Servico.RespostaDaInspecao = Resultado<InfoBackup>.Ok(ServicoDeBackupFalso.InfoDeTeste(
            ausentes: ["livros/a/x.pdf", "livros/b/y.pdf"], esquema: 2, esquemaDoApp: 3));
        var pergunta = await AbrirPerguntaAsync(c);
        Assert.True(pergunta.TemAvisoDeVersao);
        Assert.Contains("versão anterior do ALEXANDRIA (1.0.0)", pergunta.AvisoDeVersao);
        Assert.Equal("2 livros do backup estão sem o PDF. Eles voltam com as anotações, mas sem as páginas.", pergunta.AvisoDeAusentes);
        pergunta.Cancelar();
    }

    [Fact]
    public async Task Pergunta_com_um_so_ausente_usa_o_singular()
    {
        using var c = new CenarioDeBackup();
        c.Servico.RespostaDaInspecao = Resultado<InfoBackup>.Ok(ServicoDeBackupFalso.InfoDeTeste(ausentes: ["livros/a/x.pdf"]));
        var pergunta = await AbrirPerguntaAsync(c);
        Assert.Equal("1 livro do backup está sem o PDF. Ele volta com as anotações, mas sem as páginas.", pergunta.AvisoDeAusentes);
        pergunta.Cancelar();
    }

    [Fact]
    public async Task Cancelar_o_seletor_de_arquivo_nao_inspeciona_nada()
    {
        using var c = new CenarioDeBackup();
        c.Escolhedor.Arquivo = null;
        await c.Backup.RestaurarCommand.ExecuteAsync(null);
        Assert.Empty(c.Servico.ArquivosInspecionados);
        Assert.False(c.Estante.Dialogos.TemDialogo);
    }

    [Fact]
    public async Task Conferindo_so_aparece_depois_de_300_ms()
    {
        using var c = new CenarioDeBackup();
        c.Servico.EsperarNaInspecao = true;
        c.Escolhedor.Arquivo = @"D:\Backups\a.alexandria-backup";
        var fluxo = c.Backup.RestaurarCommand.ExecuteAsync(null);
        await CenarioDeBackup.EsperarAsync(() => c.Servico.ArquivosInspecionados.Count == 1, "inspecao");
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(299));
        await Task.Delay(30);
        Assert.False(c.Estante.Dialogos.TemDialogo);
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(2));
        var conferindo = await c.EsperarDialogoAsync<ConferindoViewModel>();
        Assert.Equal("Conferindo o backup…", conferindo.Titulo);
        c.Servico.LiberarBackup();
        var pergunta = await c.EsperarDialogoAsync<RestaurarViewModel>();
        pergunta.Cancelar();
        await fluxo;
    }

    [Fact]
    public async Task Inspecao_rapida_nunca_mostra_o_Conferindo()
    {
        using var c = new CenarioDeBackup();
        var pergunta = await AbrirPerguntaAsync(c);
        Assert.IsType<RestaurarViewModel>(c.Estante.Dialogos.Atual);
        pergunta.Cancelar();
    }

    [Fact]
    public async Task Cancelar_o_Conferindo_cancela_a_inspecao_e_nao_pergunta_nada()
    {
        using var c = new CenarioDeBackup();
        c.Servico.EsperarNaInspecao = true;
        c.Escolhedor.Arquivo = @"D:\Backups\a.alexandria-backup";
        var fluxo = c.Backup.RestaurarCommand.ExecuteAsync(null);
        await CenarioDeBackup.EsperarAsync(() => c.Servico.ArquivosInspecionados.Count == 1, "inspecao");
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(350));
        var conferindo = await c.EsperarDialogoAsync<ConferindoViewModel>();
        conferindo.Cancelar();
        await fluxo;
        Assert.False(c.Estante.Dialogos.TemDialogo);
        Assert.Empty(c.Servico.ArquivosRestaurados);
    }

    public static TheoryData<string> Recusas => new()
    {
        "restauracao_arquivo_inacessivel",
        "restauracao_nao_e_backup",
        "restauracao_arquivo_vazio",
        "restauracao_manifesto_invalido",
        "restauracao_formato_desconhecido",
        "restauracao_backup_mais_novo",
        "restauracao_pacote_hostil",
        "restauracao_anterior_pendente",
        "restauracao_codigo_que_a_tela_nao_conhece",
    };

    [Theory]
    [MemberData(nameof(Recusas))]
    public async Task Cada_recusa_da_inspecao_mostra_titulo_causa_Nada_foi_alterado_e_o_botao_certo(string codigo)
    {
        using var c = new CenarioDeBackup();
        var erro = Erro(codigo, codigo == "restauracao_anterior_pendente" ? new DetalheDoErro(SubcausaDoErro.CopiaAnteriorPendente) : null);
        c.Servico.RespostaDaInspecao = Resultado<InfoBackup>.Falha(erro);
        c.Escolhedor.Arquivo = @"D:\Backups\a.alexandria-backup";
        _ = c.Backup.RestaurarCommand.ExecuteAsync(null);
        var recusa = await c.EsperarDialogoAsync<RecusaDaInspecaoViewModel>();
        Assert.False(string.IsNullOrWhiteSpace(recusa.Titulo));
        Assert.False(string.IsNullOrWhiteSpace(recusa.Causa));
        Assert.Equal("Nada foi alterado.", recusa.NadaFoiAlterado);
        if (!string.IsNullOrEmpty(erro.Mensagem))
        {
            Assert.DoesNotContain(erro.Mensagem, recusa.Titulo + recusa.Causa);
        }

        if (codigo == "restauracao_anterior_pendente")
        {
            Assert.True(recusa.OferecerMostrarNaPasta);
            Assert.False(recusa.OferecerEscolherOutro);
            Assert.True(recusa.TemPasso);
            recusa.MostrarNaPastaCommand.Execute(null);
            Assert.Equal([@"C:\ALEXANDRIA-teste\dados.anterior"], c.Explorador.Mostrados);
        }
        else
        {
            Assert.False(recusa.OferecerMostrarNaPasta);
            Assert.True(recusa.OferecerEscolherOutro);
        }

        recusa.OkCommand.Execute(null);
    }

    [Fact]
    public async Task Recusa_com_Escolher_outro_arquivo_reabre_o_seletor_e_inspeciona_o_novo()
    {
        using var c = new CenarioDeBackup();
        c.Servico.RespostaDaInspecao = Resultado<InfoBackup>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.NaoEBackup));
        c.Escolhedor.Arquivos.Enqueue(@"D:\Backups\errado.txt");
        c.Escolhedor.Arquivos.Enqueue(@"D:\Backups\certo.alexandria-backup");
        _ = c.Backup.RestaurarCommand.ExecuteAsync(null);
        var recusa = await c.EsperarDialogoAsync<RecusaDaInspecaoViewModel>();
        c.Servico.RespostaDaInspecao = Resultado<InfoBackup>.Ok(ServicoDeBackupFalso.InfoDeTeste());
        recusa.EscolherOutroArquivoCommand.Execute(null);
        var pergunta = await c.EsperarDialogoAsync<RestaurarViewModel>();
        Assert.Equal([@"D:\Backups\errado.txt", @"D:\Backups\certo.alexandria-backup"], c.Servico.ArquivosInspecionados);
        pergunta.Cancelar();
    }

    [Fact]
    public async Task Fazer_backup_antes_roda_dentro_do_dialogo_e_depois_mostra_a_linha_de_backup_feito()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        var pergunta = await AbrirPerguntaAsync(c);
        Assert.True(pergunta.FazerBackupAntesCommand.CanExecute(null));
        _ = pergunta.FazerBackupAntesCommand.ExecuteAsync(null);
        await CenarioDeBackup.EsperarAsync(() => pergunta.EmBackupAntes, "backup antes");
        Assert.False(c.Backup.MostrarBackupNaBarra); // o progresso e do dialogo, nao da barra
        Assert.False(pergunta.RestaurarCommand.CanExecute(null));
        c.Servico.LiberarBackup();
        await CenarioDeBackup.EsperarAsync(() => !pergunta.EmBackupAntes, "fim do backup antes");
        Assert.True(pergunta.MostrarLinhaDoBackupFeito);
        Assert.False(pergunta.PodeFazerBackupAntes);
        Assert.Equal(@"D:\Backups\ALEXANDRIA-2026-12-05-0930.alexandria-backup", pergunta.CaminhoDoBackupFeito);
        Assert.Empty(c.Avisos);
        pergunta.Cancelar();
    }

    [Fact]
    public async Task Esc_durante_o_backup_antes_cancela_so_o_backup_e_volta_a_pergunta()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        var pergunta = await AbrirPerguntaAsync(c);
        _ = pergunta.FazerBackupAntesCommand.ExecuteAsync(null);
        await CenarioDeBackup.EsperarAsync(() => pergunta.EmBackupAntes, "backup antes");
        pergunta.Cancelar(); // Esc
        await CenarioDeBackup.EsperarAsync(() => !pergunta.EmBackupAntes, "voltou");
        Assert.False(pergunta.Fechado.IsCompleted);
        Assert.True(pergunta.PodeFazerBackupAntes);
        pergunta.Cancelar();
        Assert.True(pergunta.Fechado.IsCompleted);
    }

    [Fact]
    public async Task Backup_antes_que_falha_mostra_a_linha_de_falha_e_o_Restaurar_continua_possivel()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        c.Servico.RespostaDoBackup = Resultado<InfoBackup>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Backup.FalhaNoSnapshot));
        var pergunta = await AbrirPerguntaAsync(c);
        await pergunta.FazerBackupAntesCommand.ExecuteAsync(null);
        Assert.True(pergunta.MostrarLinhaDoBackupFalhou);
        Assert.StartsWith("O backup não foi feito: ", pergunta.TextoDaFalhaDoBackup);
        Assert.True(pergunta.PodeFazerBackupAntes);
        Assert.True(pergunta.RestaurarCommand.CanExecute(null));
        pergunta.Cancelar();
    }

    // ---- preparo e reinicio ----

    [Fact]
    public async Task Restaurar_prepara_em_etapas_com_percentual_que_so_cresce_e_depois_reinicia_na_ordem_certa()
    {
        using var c = new CenarioDeBackup();
        c.Servico.EsperarNaRestauracao = true;
        c.Servico.ProgressoParaEmitir.Add(new ProgressoDaOperacao(TipoDeOperacaoDeBackup.Restauracao, EtapaDaOperacao.Extraindo, 5, 13, 5, 13));
        var pergunta = await AbrirPerguntaAsync(c);
        pergunta.RestaurarCommand.Execute(null);
        var preparo = await c.EsperarDialogoAsync<PreparandoViewModel>();
        await CenarioDeBackup.EsperarAsync(() => preparo.Fracao > 0, "progresso do preparo");
        Assert.Equal("Preparando a restauração", preparo.Titulo);
        Assert.Contains("5 de 13", preparo.Etapa);
        var antes = preparo.Fracao;
        preparo.Atualizar("Verificando o arquivo", 0.0);
        Assert.Equal(antes, preparo.Fracao); // nunca volta
        c.Servico.LiberarBackup();
        var reiniciando = await c.EsperarDialogoAsync<ReiniciandoViewModel>();
        Assert.Equal("Reiniciando para concluir a restauração", reiniciando.Titulo);
        Assert.Equal("O backup de 5 dez, 09:30 foi conferido: 11 livros, 4 marcadores, 6 destaques e 7 notas.", reiniciando.Conferido);
        c.Relogio.Avancar(TextosDeBackup.TempoMinimoDoReiniciando);
        await CenarioDeBackup.EsperarAsync(() => c.Encerrador.Chamadas == 1, "encerrar o aplicativo");
        Assert.Equal(["fechar-leitor", "reiniciar", "encerrar"], c.Ordem.Passos);
        Assert.Equal(1, c.Reiniciador.Chamadas);
    }

    [Fact]
    public async Task Reiniciando_fica_no_minimo_1_5_s_antes_de_reiniciar()
    {
        using var c = new CenarioDeBackup();
        var pergunta = await AbrirPerguntaAsync(c);
        pergunta.RestaurarCommand.Execute(null);
        await c.EsperarDialogoAsync<ReiniciandoViewModel>();
        await Task.Delay(50);
        Assert.Equal(0, c.Reiniciador.Chamadas);
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(1499));
        await Task.Delay(50);
        Assert.Equal(0, c.Reiniciador.Chamadas);
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(2));
        await CenarioDeBackup.EsperarAsync(() => c.Reiniciador.Chamadas == 1, "reiniciar");
    }

    [Fact]
    public async Task Reinicio_que_falha_mostra_reinicio_falhou_e_Fechar_o_ALEXANDRIA_encerra_sem_cancelar_a_restauracao()
    {
        using var c = new CenarioDeBackup();
        c.Reiniciador.Falha = true;
        var pergunta = await AbrirPerguntaAsync(c);
        pergunta.RestaurarCommand.Execute(null);
        await c.EsperarDialogoAsync<ReiniciandoViewModel>();
        c.Relogio.Avancar(TextosDeBackup.TempoMinimoDoReiniciando);
        var falhou = await c.EsperarDialogoAsync<ReinicioFalhouViewModel>();
        Assert.Equal("Não deu para reiniciar o ALEXANDRIA", falhou.Titulo);
        Assert.Equal(0, c.Encerrador.Chamadas);
        falhou.FecharOAplicativoCommand.Execute(null);
        await CenarioDeBackup.EsperarAsync(() => c.Encerrador.Chamadas == 1, "encerrar");
        Assert.Empty(c.Servico.Cancelados);
    }

    [Fact]
    public async Task Reinicio_que_falha_e_Esc_cancela_a_restauracao_e_mostra_Restauracao_cancelada()
    {
        using var c = new CenarioDeBackup();
        c.Reiniciador.Falha = true;
        var pergunta = await AbrirPerguntaAsync(c);
        pergunta.RestaurarCommand.Execute(null);
        await c.EsperarDialogoAsync<ReiniciandoViewModel>();
        c.Relogio.Avancar(TextosDeBackup.TempoMinimoDoReiniciando);
        var falhou = await c.EsperarDialogoAsync<ReinicioFalhouViewModel>();
        falhou.Cancelar(); // Esc
        await CenarioDeBackup.EsperarAsync(() => c.Avisos.Any(a => a.Titulo == "Restauração cancelada"), "aviso de cancelada");
        Assert.Single(c.Servico.Cancelados);
        Assert.Equal(0, c.Encerrador.Chamadas);
        Assert.Equal("A biblioteca continua como estava.", c.Avisos.First(a => a.Titulo == "Restauração cancelada").Detalhe);
    }

    [Fact]
    public async Task Cancelar_o_preparo_antes_do_diario_volta_sem_aviso_e_nao_reinicia()
    {
        using var c = new CenarioDeBackup();
        c.Servico.EsperarNaRestauracao = true;
        var pergunta = await AbrirPerguntaAsync(c);
        pergunta.RestaurarCommand.Execute(null);
        var preparo = await c.EsperarDialogoAsync<PreparandoViewModel>();
        preparo.Cancelar();
        await CenarioDeBackup.EsperarAsync(() => !c.Estante.Dialogos.TemDialogo, "dialogos fechados");
        Assert.Equal(0, c.Reiniciador.Chamadas);
        Assert.Empty(c.Servico.Cancelados);
        Assert.Empty(c.Avisos);
    }

    [Fact]
    public async Task Cancelar_tarde_demais_quando_o_servico_ja_agendou_desfaz_o_agendamento_e_diz_Restauracao_cancelada()
    {
        using var c = new CenarioDeBackup();
        c.Servico.EsperarNaRestauracao = true;
        c.Servico.IgnorarOCancelamento = true; // o diario ja foi gravado: o servico termina com sucesso mesmo cancelado
        var pergunta = await AbrirPerguntaAsync(c);
        pergunta.RestaurarCommand.Execute(null);
        var preparo = await c.EsperarDialogoAsync<PreparandoViewModel>();
        preparo.Cancelar();
        c.Servico.LiberarBackup();
        await CenarioDeBackup.EsperarAsync(() => c.Avisos.Any(a => a.Titulo == "Restauração cancelada"), "desfazer");
        Assert.Single(c.Servico.Cancelados);
        Assert.Equal(0, c.Reiniciador.Chamadas);
    }

    public static TheoryData<string, SubcausaDoErro> ErrosDePreparo => new()
    {
        { "restauracao_sem_espaco", SubcausaDoErro.EspacoInsuficienteParaPrepararRestauracao },
        { "restauracao_sem_espaco", SubcausaDoErro.DiscoCheioDuranteAGravacao },
        { "restauracao_sem_espaco", (SubcausaDoErro)9999 },
        { "restauracao_pacote_corrompido", SubcausaDoErro.Nenhuma },
        { "restauracao_falha_na_area", SubcausaDoErro.Nenhuma },
        { "restauracao_migracao_falhou", SubcausaDoErro.Nenhuma },
        { "restauracao_nao_agendada", SubcausaDoErro.Nenhuma },
        { "codigo_que_a_tela_nao_conhece", SubcausaDoErro.Nenhuma },
    };

    [Theory]
    [MemberData(nameof(ErrosDePreparo))]
    public async Task Cada_erro_de_preparo_troca_o_dialogo_por_titulo_corpo_e_passo_e_o_generico_cobre_o_desconhecido(string codigo, SubcausaDoErro subcausa)
    {
        using var c = new CenarioDeBackup();
        var erro = Erro(codigo, subcausa == SubcausaDoErro.Nenhuma ? null : new DetalheDoErro(subcausa, 2_000_000_000, 500_000_000));
        c.Servico.RespostaDaRestauracao = Resultado<RestauracaoAgendada>.Falha(erro);
        var pergunta = await AbrirPerguntaAsync(c);
        pergunta.RestaurarCommand.Execute(null);
        var falha = await c.EsperarDialogoAsync<ErroDePreparoViewModel>();
        Assert.False(string.IsNullOrWhiteSpace(falha.Titulo));
        Assert.False(string.IsNullOrWhiteSpace(falha.Corpo));
        Assert.False(string.IsNullOrWhiteSpace(falha.Passo));
        Assert.Equal("Nada foi alterado.", falha.NadaFoiAlterado);
        if (!string.IsNullOrEmpty(erro.Mensagem))
        {
            Assert.DoesNotContain(erro.Mensagem, falha.Corpo);
        }

        Assert.Equal(0, c.Reiniciador.Chamadas);
        falha.SairCommand.Execute(null);
    }

    // ---- aviso persistente da volta ----

    private static AvisoDaRestauracao Volta(DesfechoDoAviso desfecho, CodigoErro? erro = null) =>
        new(desfecho, Guid.NewGuid(), "ALEXANDRIA-2026-12-05-0930.alexandria-backup", new ContagensDoBackup(11, 4, 6, 7),
            erro is { } e ? CodigosDeErro.ErroPadrao(e) : null, new DateTimeOffset(2026, 12, 12, 15, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Volta_restaurada_publica_aviso_persistente_e_so_dispensa_o_registro_no_X()
    {
        using var c = new CenarioDeBackup();
        c.Servico.Aviso = Volta(DesfechoDoAviso.Restaurado);
        await c.Backup.MostrarAvisoDaVoltaAsync();
        var aviso = Assert.Single(c.Avisos);
        Assert.True(aviso.FicaAteFechar);
        Assert.StartsWith("Restaurado", aviso.Titulo);
        Assert.Equal(0, c.Servico.Dispensados);
        c.Relogio.Avancar(TimeSpan.FromMinutes(5)); // o tempo nao fecha
        Assert.Single(c.Avisos);
        aviso.FecharCommand.Execute(null);
        Assert.Equal(1, c.Servico.Dispensados);
        Assert.Empty(c.Avisos);
    }

    [Fact]
    public async Task Volta_restaurada_com_livros_sem_PDF_oferece_Ver_quais_com_os_livros()
    {
        using var c = new CenarioDeBackup();
        c.Servico.Aviso = Volta(DesfechoDoAviso.Restaurado);
        c.Servico.LivrosSemPdf = new LivrosSemPdf(2, [new LivroSemPdf(LivroId.Novo(), "A"), new LivroSemPdf(LivroId.Novo(), "B")]);
        await c.Backup.MostrarAvisoDaVoltaAsync();
        var aviso = Assert.Single(c.Avisos);
        aviso.Acoes.First(a => a.Rotulo == "Ver quais").Comando.Execute(null);
        var lista = await c.EsperarDialogoAsync<AusentesViewModel>();
        Assert.Equal(["A", "B"], lista.Ausentes.Select(l => l.Titulo));
        lista.Cancelar();
    }

    [Theory]
    [InlineData("restauracao_troca_falhou", "A restauração não terminou. Seus livros foram mantidos.", "Abrir pasta de logs")]
    [InlineData("restauracao_anterior_pendente", "A restauração não foi feita. Seus livros foram mantidos.", "Mostrar na pasta")]
    [InlineData("restauracao_area_alterada", "A restauração não foi feita. Seus livros foram mantidos.", null)]
    [InlineData("restauracao_diario_invalido", "A restauração não foi feita. Seus livros foram mantidos.", null)]
    public async Task Volta_que_falhou_ou_nao_foi_feita_persiste_e_cada_causa_tem_o_texto_e_a_acao_dela(string codigo, string titulo, string? acao)
    {
        using var c = new CenarioDeBackup();
        c.Servico.Aviso = Volta(DesfechoDoAviso.NaoRestaurado, Codigo(codigo));
        await c.Backup.MostrarAvisoDaVoltaAsync();
        var aviso = Assert.Single(c.Avisos);
        Assert.Equal(titulo, aviso.Titulo);
        Assert.True(aviso.EhErro);
        Assert.True(aviso.FicaAteFechar);
        Assert.Equal(acao, aviso.Acoes.FirstOrDefault()?.Rotulo);
    }

    [Fact]
    public async Task Volta_ambigua_diz_que_nada_foi_apagado_e_oferece_o_log()
    {
        using var c = new CenarioDeBackup();
        c.Servico.Aviso = Volta(DesfechoDoAviso.Ambiguo);
        await c.Backup.MostrarAvisoDaVoltaAsync();
        var aviso = Assert.Single(c.Avisos);
        Assert.Equal("A restauração foi interrompida e nada foi apagado", aviso.Titulo);
        aviso.Acoes.First().Comando.Execute(null);
        Assert.Equal([@"C:\ALEXANDRIA-teste\logs"], c.Explorador.PastasAbertas);
    }

    [Fact]
    public async Task Sem_aviso_registrado_nada_aparece_e_a_segunda_chamada_nao_duplica()
    {
        using var c = new CenarioDeBackup();
        await c.Backup.MostrarAvisoDaVoltaAsync();
        Assert.Empty(c.Avisos);
        c.Servico.Aviso = Volta(DesfechoDoAviso.Restaurado);
        await c.Backup.MostrarAvisoDaVoltaAsync(); // ja foi consultado nesta sessao
        Assert.Empty(c.Avisos);
    }

    [Fact]
    public async Task Fechar_a_janela_durante_o_backup_cancela_e_espera_o_arquivo_incompleto_ser_apagado()
    {
        using var c = new CenarioDeBackup();
        c.Servico.PastaLembrada = @"D:\Backups";
        var tarefa = c.Backup.FazerBackupCommand.ExecuteAsync(null);
        await CenarioDeBackup.EsperarAsync(() => c.Backup.TemOperacaoCancelavel, "operacao");
        await c.Backup.CancelarOperacaoEmAndamentoAsync(TimeSpan.FromSeconds(5));
        await tarefa;
        Assert.False(c.Backup.TemOperacaoCancelavel);
        Assert.Empty(c.Avisos);
    }
}
