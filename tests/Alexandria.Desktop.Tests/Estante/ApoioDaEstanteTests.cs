using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Estante;

public sealed class FormatadorDeTextosTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 12, 15, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(2026, 12, 12, 15, 12, "Lido hoje, 15:12")]
    [InlineData(2026, 12, 11, 22, 40, "Lido ontem, 22:40")]
    [InlineData(2026, 12, 5, 9, 30, "Lido em 5 dez, 09:30")]
    [InlineData(2025, 11, 3, 8, 0, "Lido em 3 nov de 2025, 08:00")]
    public void Quando_lido_segue_o_desenho(int ano, int mes, int dia, int hora, int minuto, string esperado)
    {
        var lido = new DateTimeOffset(ano, mes, dia, hora, minuto, 0, TimeSpan.Zero);

        Assert.Equal(esperado, FormatadorDeTextos.QuandoLido(lido, Agora, TimeZoneInfo.Utc));
    }

    [Fact]
    public void Data_curta_usa_meses_fixos_e_o_ano_so_quando_difere()
    {
        Assert.Equal("3 nov", FormatadorDeTextos.DataCurta(new DateTimeOffset(2026, 11, 3, 10, 0, 0, TimeSpan.Zero), Agora, TimeZoneInfo.Utc));
        Assert.Equal("1 mar de 2024", FormatadorDeTextos.DataCurta(new DateTimeOffset(2024, 3, 1, 10, 0, 0, TimeSpan.Zero), Agora, TimeZoneInfo.Utc));
    }

    [Fact]
    public void O_fuso_decide_o_dia()
    {
        var tarde = new DateTimeOffset(2026, 12, 12, 1, 0, 0, TimeSpan.Zero);
        var saoPaulo = TimeZoneInfo.CreateCustomTimeZone("teste", TimeSpan.FromHours(-3), "teste", "teste");

        Assert.Equal("Lido ontem, 22:00", FormatadorDeTextos.QuandoLido(tarde, Agora, saoPaulo));
    }
}

public sealed class PaletaDeCapaTests
{
    [Fact]
    public void O_mesmo_livro_tem_sempre_a_mesma_cor()
    {
        var id = LivroId.Novo();

        Assert.Equal(PaletaDeCapa.Para(id), PaletaDeCapa.Para(id));
    }

    [Fact]
    public void Livros_diferentes_usam_varias_das_doze_paletas()
    {
        var usadas = Enumerable.Range(0, 200).Select(_ => PaletaDeCapa.Para(LivroId.Novo())).Distinct().Count();

        Assert.InRange(usadas, 8, PaletaDeCapa.QuantidadeDePaletas);
    }

    [Fact]
    public void Digitalizado_usa_o_papel_cinza_do_prototipo()
    {
        Assert.Equal("#d9d4c7", PaletaDeCapa.DeDigitalizado.Fundo);
        Assert.True(PaletaDeCapa.DeDigitalizado.Digitalizado);
    }
}

public sealed class LivroItemViewModelTests
{
    [Fact]
    public void O_nome_acessivel_segue_o_design()
    {
        var item = LivroItemViewModel.DoLivro(Dados.Resumo("Meditações", "Marco Aurélio", total: 340, pagina: 112));

        Assert.Equal("Meditações, Marco Aurélio, 33% lido", item.NomeAcessivel);
        Assert.Equal("MEDITAÇÕES", item.TituloDaCapa);
    }

    [Fact]
    public void Livro_nunca_aberto_nao_cita_porcentagem_e_sem_autor_a_legenda_fica_vazia()
    {
        var item = LivroItemViewModel.DoLivro(Dados.Resumo("Odisseia", autor: null));

        Assert.Equal("Odisseia", item.NomeAcessivel);
        Assert.Equal(string.Empty, item.Legenda); // "Sem autor" era enchimento (ESTANTE-MADEIRA.md secao 7)
        Assert.False(item.TemLegenda);
        Assert.Equal(string.Empty, item.AutorDaCapa);
    }

    [Fact]
    public void Autor_so_com_espacos_tambem_deixa_a_legenda_vazia_e_com_autor_ela_aparece()
    {
        Assert.False(LivroItemViewModel.DoLivro(Dados.Resumo("A", autor: "   ")).TemLegenda);

        var com = LivroItemViewModel.DoLivro(Dados.Resumo("A", autor: "Homero"));
        Assert.True(com.TemLegenda);
        Assert.Equal("Homero", com.Legenda);
    }

    [Fact]
    public void Digitalizado_usa_a_capa_cinza_o_aviso_proprio_e_o_nome_acessivel_diz_sem_busca()
    {
        var item = LivroItemViewModel.DoLivro(Dados.Resumo("Estatística — apostila", "x", situacao: SituacaoTexto.SemCamadaDeTexto));

        Assert.True(item.MostrarAvisoDigitalizado);
        Assert.Equal(PaletaDeCapa.DeDigitalizado, item.Paleta);
        Assert.Equal(string.Empty, item.AutorDaCapa);
        Assert.EndsWith("digitalizado, sem busca", item.NomeAcessivel);
    }

    [Fact]
    public void Pendente_usa_o_nome_do_arquivo_com_extensao_capa_neutra_e_nao_e_um_livro()
    {
        var item = LivroItemViewModel.Pendente("politica.pdf", SituacaoNaGrade.NaFila);

        Assert.Equal("politica.pdf", item.Titulo);
        Assert.True(item.EhPendente);
        Assert.Null(item.Id);
        Assert.False(item.EhLivro);
        Assert.Equal("Na fila", item.Legenda);
        Assert.Equal("politica.pdf, na fila", item.NomeAcessivel);
        Assert.False(item.AbrirCommand.CanExecute(null));
    }

    [Fact]
    public void Livro_da_biblioteca_nao_e_pendente_e_so_entra_com_fade_se_veio_durante_a_importacao()
    {
        var normal = LivroItemViewModel.DoLivro(Dados.Resumo("A"));
        var novo = LivroItemViewModel.DoLivro(Dados.Resumo("B"), entrouAgora: true);

        Assert.False(normal.EhPendente);
        Assert.False(normal.EntrouAgora);
        Assert.True(novo.EntrouAgora);
    }

    [Fact]
    public void Pdf_alterado_vem_do_resumo_vira_selo_no_lugar_do_autor_e_o_nome_da_capa_diz_PDF_alterado()
    {
        var resumo = Dados.Resumo("Meditações", "Marco Aurélio", total: 100, pagina: 33);
        var item = LivroItemViewModel.DoLivro(resumo with { PdfAlterado = true });
        var mudou = new List<string?>();
        item.PropertyChanged += (_, e) => mudou.Add(e.PropertyName);

        Assert.True(item.MostrarSeloAlterado);
        Assert.False(item.TemLegenda); // o selo ocupa o lugar do autor
        Assert.Equal("Meditações, Marco Aurélio, 33% lido, PDF alterado", item.NomeAcessivel);

        item.Atualizar(resumo);
        Assert.False(item.PdfAlterado);
        Assert.True(item.TemLegenda);
        Assert.Contains(nameof(LivroItemViewModel.MostrarSeloAlterado), mudou);
        Assert.Equal("Meditações, Marco Aurélio, 33% lido", item.NomeAcessivel);

        Assert.True(LivroItemViewModel.DoLivro(resumo with { PdfAlterado = true, PdfAusente = true }).MostrarSemOPdf);
        Assert.False(LivroItemViewModel.DoLivro(resumo with { PdfAlterado = true, PdfAusente = true }).MostrarSeloAlterado); // Sem o PDF tem prioridade
        Assert.False(LivroItemViewModel.Pendente("x.pdf", SituacaoNaGrade.NaFila).MostrarSeloAlterado);
    }

    [Fact]
    public void Pdf_ausente_vem_do_resumo_e_e_atualizado_no_lugar_sem_nenhuma_checagem_de_arquivo()
    {
        var resumo = Dados.Resumo("A");
        var item = LivroItemViewModel.DoLivro(resumo with { PdfAusente = true });
        var mudou = new List<string?>();
        item.PropertyChanged += (_, e) => mudou.Add(e.PropertyName);

        Assert.True(item.PdfAusente);
        item.Atualizar(resumo);

        Assert.False(item.PdfAusente);
        Assert.Contains(nameof(LivroItemViewModel.PdfAusente), mudou);
        Assert.False(LivroItemViewModel.Pendente("x.pdf", SituacaoNaGrade.NaFila).PdfAusente);
    }

    [Fact]
    public void Percentual_de_importacao_aparece_na_legenda_e_no_nome_acessivel()
    {
        var item = LivroItemViewModel.Pendente("a.pdf", SituacaoNaGrade.Importando);
        item.PercentualImportando = 62;

        Assert.Equal("Importando · 62%", item.Legenda);
        Assert.Equal("a.pdf, importando, 62%", item.NomeAcessivel);
    }
}

public sealed class AvisosTests
{
    [Fact]
    public void O_aviso_some_em_6_segundos()
    {
        var relogio = new RelogioManual();
        var avisos = new AvisosViewModel(relogio, new DespachanteImediato());
        avisos.Publicar(new AvisoViewModel("x", null, IconeDoAviso.Nenhum));

        relogio.Avancar(TimeSpan.FromSeconds(5.9));
        Assert.Single(avisos.Ativos);
        relogio.Avancar(TimeSpan.FromSeconds(0.2));

        Assert.Empty(avisos.Ativos);
        Assert.Equal(0, relogio.TemporizadoresAtivos);
    }

    [Fact]
    public void O_aviso_que_fica_ate_fechar_so_sai_pelo_botao_fechar()
    {
        var relogio = new RelogioManual();
        var avisos = new AvisosViewModel(relogio, new DespachanteImediato());
        var aviso = new AvisoViewModel("x", "y", IconeDoAviso.Importar, ficaAteFechar: true);
        avisos.Publicar(aviso);

        relogio.Avancar(TimeSpan.FromHours(1));
        Assert.Single(avisos.Ativos);
        Assert.True(aviso.PodeFechar);
        aviso.FecharCommand.Execute(null);

        Assert.Empty(avisos.Ativos);
    }

    [Fact]
    public void O_excesso_de_avisos_que_somem_cede_lugar_mas_os_fixos_ficam()
    {
        var relogio = new RelogioManual();
        var avisos = new AvisosViewModel(relogio, new DespachanteImediato());
        var fixo = new AvisoViewModel("fixo", null, IconeDoAviso.Importar, ficaAteFechar: true);
        avisos.Publicar(fixo);
        for (var i = 0; i < 6; i++)
        {
            avisos.Publicar(new AvisoViewModel("n" + i, null, IconeDoAviso.Nenhum));
        }

        Assert.Equal(AvisosViewModel.MaximoNaTela, avisos.Ativos.Count);
        Assert.Contains(fixo, avisos.Ativos);
        Assert.Equal("n5", avisos.Ativos[^1].Titulo);
    }

    [Fact]
    public void O_nome_acessivel_junta_titulo_e_detalhe()
    {
        var aviso = new AvisoViewModel("“Odisseia” saiu da biblioteca", "O PDF continua na pasta da biblioteca.", IconeDoAviso.Lixeira);

        Assert.Equal("“Odisseia” saiu da biblioteca. O PDF continua na pasta da biblioteca.", aviso.NomeAcessivel);
    }
}

public sealed class FilaDeDialogosTests
{
    [Fact]
    public async Task Os_dialogos_aparecem_um_por_vez_na_ordem_pedida()
    {
        var fila = new FilaDeDialogos();
        var a = new ErroDeImportacaoViewModel("a.pdf", CodigosDeErro.Importacao.NaoEPdf, null, null);
        var b = new ErroDeImportacaoViewModel("b.pdf", CodigosDeErro.Importacao.NaoEPdf, null, null);

        var ta = fila.MostrarAsync(a);
        var tb = fila.MostrarAsync(b);

        Assert.Same(a, fila.Atual);
        Assert.False(tb.IsCompleted);
        a.Cancelar();
        await ta;
        Assert.Same(b, fila.Atual);
        b.Cancelar();
        await tb;
        Assert.Null(fila.Atual);
        Assert.False(fila.TemDialogo);
    }

    [Fact]
    public async Task Dialogo_ja_fechado_nao_trava_a_fila()
    {
        var fila = new FilaDeDialogos();
        var fechado = new ErroDeImportacaoViewModel("a.pdf", CodigosDeErro.Importacao.NaoEPdf, null, null);
        fechado.Cancelar();

        await fila.MostrarAsync(fechado);

        Assert.Null(fila.Atual);
    }
}

public sealed class MensagensDeImportacaoTests
{
    [Fact]
    public void Todo_codigo_do_catalogo_tem_causa_e_passo_sem_caminho()
    {
        foreach (var codigo in CodigosDeErro.Todos)
        {
            var (causa, passo) = MensagensDeImportacao.Para(codigo);

            Assert.False(string.IsNullOrWhiteSpace(causa), codigo.Valor);
            Assert.False(string.IsNullOrWhiteSpace(passo), codigo.Valor);
            Assert.DoesNotContain(@":\", causa + passo, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Protegido_por_senha_usa_o_texto_do_prototipo()
    {
        var (causa, passo) = MensagensDeImportacao.Para(CodigosDeErro.Importacao.PdfProtegidoPorSenha);

        Assert.Equal("O PDF tem senha, e esta versão não importa PDFs protegidos.", causa);
        Assert.Equal("Remova a senha no programa que criou o arquivo e importe outra vez.", passo);
    }
}
