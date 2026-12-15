using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Alexandria.Application.Busca;
using Alexandria.Application.Persistencia;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Desktop.Views;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// E5-4 parte 2: a busca no livro na tela real do Leitor (WPF em STA, janela fora da tela via <see cref="JanelasDeTeste"/>, sem WebView2, sem teclado nem mouse reais).
/// Um teste por estado visual do desenho; os textos sao os do desenho, escritos por extenso aqui (nao lidos de <c>TextosDeBusca</c>).
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class LeitorBuscaUiTests
{
    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    private static T Nome<T>(TelaDoLeitor t, string nome) where T : class => (T)(t.Vista.FindName(nome) ?? throw new InvalidOperationException("Sem " + nome));

    private static string Texto(TelaDoLeitor t, string nome) => Nome<TextBlock>(t, nome).Text;

    /// <summary>O texto do aviso e feito de tres Run (o que houve, espaco, a consequencia): le dos Run, que e o que a pessoa ve.</summary>
    private static string TextoDoAviso(TelaDoLeitor t)
    {
        var bloco = Nome<TextBlock>(t, "TextoDoAvisoDaBusca");
        Assert.Equal(string.Concat(bloco.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text)), AutomationProperties.GetName(bloco));
        return AutomationProperties.GetName(bloco);
    }

    private static bool Visivel(TelaDoLeitor t, string nome) => Nome<FrameworkElement>(t, nome).IsVisible;

    private static void Teclar(IInputElement alvo, Key tecla, ModifierKeys modificadores = ModifierKeys.None)
    {
        var fonte = PresentationSource.FromVisual((Visual)alvo);
        var previa = new KeyEventArgs(Keyboard.PrimaryDevice, fonte, Environment.TickCount, tecla) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        alvo.RaiseEvent(previa);
        if (!previa.Handled)
        {
            alvo.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, fonte, Environment.TickCount, tecla) { RoutedEvent = Keyboard.KeyDownEvent });
        }
    }

    private static async Task<TelaDoLeitor> AbertaAsync(double largura = 1280, SituacaoTexto situacao = SituacaoTexto.Ok, int pagina = 1)
    {
        var t = new TelaDoLeitor(largura, 768);
        if (situacao != SituacaoTexto.Ok)
        {
            var livro = t.Abrir.Semear(340, situacao: situacao);
            await t.Vm.AbrirAsync(livro.Id);
            t.Viewer.Mudou(pagina);
            await AjudaDeUi.EsperarAsync(() => t.Vm.PaginaAtual == pagina, "o viewer nao chegou");
            t.Atualizar();
        }
        else
        {
            await t.AbrirLivroAsync(pagina);
        }

        return t;
    }

    private static async Task BuscarAsync(TelaDoLeitor t, string texto)
    {
        t.Vm.TextoDaBusca = texto;
        t.Relogio.Avancar(TimeSpan.FromMilliseconds(250));
        await t.Vm.AguardarBuscaAsync();
        t.Atualizar();
    }

    private static async Task EnterAsync(TelaDoLeitor t, ModifierKeys mod = ModifierKeys.None)
    {
        Assert.True(t.Vista.TratarATeclaDoCampoDeBusca(Key.Enter, mod));
        await t.Vm.AguardarBuscaAsync();
        await Task.Delay(30);
        t.Atualizar();
    }

    // ---------- vazio-foco, a11y do campo ----------

    [Fact]
    public void O_campo_aceita_no_maximo_o_tamanho_que_o_construtor_de_consulta_usa()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            var campo = t.Vista.CampoDeBuscaDoLeitor;

            Assert.Equal(200, campo.MaxLength);
            Assert.Equal(IConstrutorDeConsultaFts.TamanhoMaximoDoTexto, campo.MaxLength);
        });
    }

    [Fact]
    public void Vazio_foco_Ctrl_F_leva_o_foco_ao_campo_e_o_campo_tem_nome_ajuda_e_atalho()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            var campo = t.Vista.CampoDeBuscaDoLeitor;
            Assert.Equal("Buscar neste livro", Texto(t, "PlaceholderDaBuscaBloco"));
            Assert.True(Visivel(t, "PlaceholderDaBuscaBloco"));

            t.Vista.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.F && k.Modifiers == ModifierKeys.Control).Command.Execute(null);
            t.Atualizar();

            Assert.True(campo.IsKeyboardFocused);
            Assert.Equal("Buscar neste livro", AutomationProperties.GetName(campo));
            Assert.Equal("Enter: próxima. Shift+Enter: anterior. Esc: limpar", AutomationProperties.GetHelpText(campo));
            Assert.Equal("Ctrl+F", AutomationProperties.GetAcceleratorKey(campo));
            Assert.False(campo.IsReadOnly);
            Assert.False(t.Vista.DicaDoCampoAberta);
            Assert.Equal(string.Empty, t.Vista.TextoDaContagemNoCampo);
            Assert.False(Visivel(t, "BotaoProximaOcorrencia"));
        });
    }

    // ---------- digitando / buscando ----------

    [Fact]
    public void Digitando_e_Buscando_so_depois_de_300_ms_e_sem_setas()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Vista.CampoDeBuscaDoLeitor.Text = "virtude"; // o binding de dois sentidos manda ao ViewModel
            Assert.Equal("virtude", t.Vm.TextoDaBusca);
            t.Relogio.Avancar(TimeSpan.FromMilliseconds(250));
            var chamada = await t.Busca.EsperarChamadaAsync(1);

            t.Relogio.Avancar(TimeSpan.FromMilliseconds(250));
            t.Atualizar();
            Assert.Equal(string.Empty, t.Vista.TextoDaContagemNoCampo);

            t.Relogio.Avancar(TimeSpan.FromMilliseconds(50));
            t.Atualizar();
            Assert.Equal("Buscando…", Texto(t, "ContagemDaBuscaBloco"));
            Assert.False(Visivel(t, "BotaoProximaOcorrencia"));

            chamada.Resposta.SetResult(ResultadosDeBusca.Com(3, 7));
            await t.Vm.AguardarBuscaAsync();
            t.Atualizar();
            Assert.Equal("2 neste livro", Texto(t, "ContagemDaBuscaBloco"));
        });
    }

    // ---------- resultados, proxima, lista com foco ----------

    [Fact]
    public void Resultados_contagem_setas_lista_Enter_e_item_atual_com_filete()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync(pagina: 5);
            t.Busca.Resposta = _ => ResultadosDeBusca.Com(3, 7, 7, 30);
            await BuscarAsync(t, "virtude");

            Assert.Equal("4 neste livro", Texto(t, "ContagemDaBuscaBloco"));
            Assert.True(Visivel(t, "BotaoProximaOcorrencia"));
            Assert.True(Visivel(t, "BotaoOcorrenciaAnterior"));
            Assert.Equal("Resultados 4", Texto(t, "TextoDaAbaResultados"));
            Assert.Equal("4 ocorrências em 3 páginas. Enter leva à primeira a partir desta página.", Texto(t, "LinhaAntesDoEnter"));
            var lista = Nome<ItemsControl>(t, "ListaDeResultados");
            Assert.Equal(4, lista.Items.Count);
            Assert.Equal("P. 3", AjudaDeUi.Descendentes<Controles.TextoEspacado>(lista).First().Texto);

            await EnterAsync(t);
            Assert.Equal("2 de 4 neste livro", Texto(t, "ContagemDaBuscaBloco"));
            Assert.Null(t.Vm.LinhaAntesDoEnter);
            var raizes = AjudaDeUi.Descendentes<Grid>(lista).Where(g => g.Name == "Raiz").ToList();
            var filetes = AjudaDeUi.Descendentes<System.Windows.Shapes.Rectangle>(lista).Where(r => r.Name == "Filete").ToList();
            Assert.Equal([false, true, false, false], filetes.Select(f => f.IsVisible));
            Assert.Equal(new Thickness(-20, 0, 0, 0), raizes[1].Margin);

            await EnterAsync(t, ModifierKeys.Shift);
            Assert.Equal("1 de 4 neste livro", Texto(t, "ContagemDaBuscaBloco"));
            Teclar(t.Vista.CampoDeBuscaDoLeitor, Key.Down);
            Assert.Equal(2, t.Vm.OrdemAtual);
            Teclar(t.Vista.CampoDeBuscaDoLeitor, Key.Up);
            Assert.Equal(1, t.Vm.OrdemAtual);
            await Task.Delay(30);
            t.Atualizar();
            var seta = Nome<Button>(t, "BotaoProximaOcorrencia");
            Assert.True(seta.IsEnabled, "a seta Proxima deveria estar habilitada");
            AjudaDeUi.Clicar(seta);
            await AjudaDeUi.EsperarAsync(() => t.Vm.OrdemAtual == 2, "a seta Proxima nao andou");
        });
    }

    [Fact]
    public void Item_da_lista_tem_nome_acessivel_com_pagina_ocorrencia_e_trecho_e_leva_ao_resultado()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Busca.Resposta = _ => ResultadosDeBusca.Com(3, 7);
            await BuscarAsync(t, "virtude");
            var lista = Nome<ItemsControl>(t, "ListaDeResultados");
            var botoes = AjudaDeUi.Descendentes<Button>(lista).Where(b => b.Name == "IrParaOResultado").ToList();

            Assert.Equal("Página 7, ocorrência 2 de 2: a virtude e a medida", AutomationProperties.GetName(botoes[1]));
            Assert.Equal("Vai para a ocorrência", AutomationProperties.GetHelpText(botoes[1]));
            AjudaDeUi.Clicar(botoes[1]);
            await Task.Delay(30);
            t.Atualizar();
            Assert.Equal("2 de 2 neste livro", Texto(t, "ContagemDaBuscaBloco"));
        });
    }

    // ---------- painel fechado: a contagem fica; tiques; gaveta nao abre sozinha ----------

    [Fact]
    public void Resultados_com_painel_fechado_mantem_a_contagem_e_a_regua_ganha_os_tiques()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Busca.Resposta = _ => ResultadosDeBusca.Com(3, 7, 7, 300);
            await BuscarAsync(t, "virtude");

            t.Vista.AlternarPainelPeloTecladoCommand.Execute(null); // F9: fecha a coluna
            t.Atualizar();

            Assert.False(t.Vista.PainelAberto);
            Assert.Equal("4 neste livro", Texto(t, "ContagemDaBuscaBloco"));
            Assert.Equal(3, t.Vista.ReguaDoLeitor.Modelo.TiquesDaBusca.Count);
        });
    }

    [Fact]
    public void Gaveta_nao_abre_sozinha_com_os_resultados_e_o_botao_do_painel_abre_direto_em_Resultados()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync(largura: 1000);
            Assert.True(t.Vista.PainelEmGaveta);
            Assert.False(t.Vista.PainelAberto);

            t.Busca.Resposta = _ => ResultadosDeBusca.Com(3, 7);
            await BuscarAsync(t, "virtude");
            await EnterAsync(t);

            Assert.False(t.Vista.PainelAberto); // NAO abre sozinha (DEC-026 / desenho)
            Assert.Equal("1 de 2", Texto(t, "ContagemDaBuscaBloco")); // barra estreita: sem "neste livro"

            t.Vista.BotaoDoPainel.Command.Execute(null);
            t.Atualizar();

            Assert.True(t.Vista.PainelAberto);
            Assert.True(Visivel(t, "PainelDeResultados"));
            Assert.True(Nome<RadioButton>(t, "AbaResultados").IsChecked);
        });
    }

    // ---------- sem resultado, consulta vazia, truncada ----------

    [Fact]
    public void Sem_resultado_mostra_a_frase_a_dica_e_a_contagem_suave_sem_setas()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Busca.Resposta = _ => ResultadoBusca.Com([], 0, 0, false, ["virtudes"], [], true);
            await BuscarAsync(t, "virtudes");

            Assert.Equal("Nenhuma ocorrência", Texto(t, "ContagemDaBuscaBloco"));
            Assert.Equal("Nenhuma ocorrência de “virtudes” neste livro.", Texto(t, "FraseDoSemResultado"));
            Assert.Equal("A busca ignora acentos e maiúsculas e aceita o começo da palavra, mas não o fim: tente uma parte menor, como “virtu”.", Texto(t, "DicaDoSemResultado"));
            Assert.False(Visivel(t, "BotaoProximaOcorrencia"));
            Assert.Equal("Resultados 0", Texto(t, "TextoDaAbaResultados"));

            t.Busca.Resposta = _ => ResultadoBusca.Com([], 0, 0, false, ["a", "virtude"], [], false);
            await BuscarAsync(t, "\"a virtude\"");
            Assert.Equal("Entre aspas, as palavras precisam estar juntas e nessa ordem. Tente sem as aspas.", Texto(t, "DicaDoSemResultado"));

            await BuscarAsync(t, "a virtude e");
            Assert.Equal("Todas as palavras precisam estar na mesma página. Tente com menos palavras.", Texto(t, "DicaDoSemResultado"));
        });
    }

    [Fact]
    public void Consulta_vazia_e_consulta_truncada_e_parcial_mostram_os_textos_do_desenho()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Busca.Resposta = _ => ResultadoBusca.Vazia(false);
            await BuscarAsync(t, "?!?");
            Assert.Equal("Sinais e pontuação não entram na busca. Digite uma palavra.", Texto(t, "TextoDaConsultaVazia"));
            Assert.Equal(string.Empty, Texto(t, "ContagemDaBuscaBloco"));

            var texto = new TextoDoLivro(SituacaoTexto.Parcial, 340, 322, 18);
            t.Busca.Resposta = _ => ResultadoBusca.Com([ResultadosDeBusca.Ocorrencia(1, 4)], 1, 1, consultaTruncada: true, ["virtude"], [new ContagemDaPagina(4, 1)], true, texto);
            await BuscarAsync(t, "virtude virtude virtude");
            Assert.Equal("O texto era longo: a busca usou só o começo dele (até 12 palavras ou 200 letras).", Texto(t, "LinhaDaConsultaTruncada"));
            Assert.Equal("18 das 340 páginas deste livro não têm texto; nelas a busca não encontra nada.", Texto(t, "LinhaDePaginasSemTexto"));
        });
    }

    [Fact]
    public void Lista_truncada_tem_o_aviso_no_topo_e_o_fim_com_o_conselho()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Busca.Resposta = _ => ResultadosDeBusca.Truncado(14922, 338);
            await BuscarAsync(t, "virtude");

            Assert.Equal("14.922", Texto(t, "ContagemDaBuscaBloco"));
            Assert.Equal("Resultados 14.922", Texto(t, "TextoDaAbaResultados"));
            Assert.Equal("Mostrando as primeiras 200 de 14.922 ocorrências (em 338 páginas).", Texto(t, "LinhaDoTopoTruncada"));
            Assert.Equal("Fim da lista: as primeiras 200 ocorrências, até a p. 200. As setas andam só por elas; daqui, Enter volta à primeira.", Texto(t, "FimDaListaTruncada"));
            Assert.Equal("Para chegar às outras, acrescente uma palavra que esteja na mesma página ou busque uma expressão entre aspas.", Texto(t, "ApoioDoFimDaListaTruncada"));
            Assert.Equal(200, Nome<ItemsControl>(t, "ListaDeResultados").Items.Count);
        });
    }

    // ---------- ocorrencia nao achada ----------

    [Fact]
    public void Marcacao_nao_achada_painel_aberto_mostra_a_linha_no_item_e_fechado_a_faixa_acima_da_regua()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Busca.Resposta = _ => ResultadosDeBusca.Com(3, 7);
            await BuscarAsync(t, "virtude");
            await EnterAsync(t);
            t.Viewer.DispararOcorrenciaMarcada(new OcorrenciaMarcada(3, 1, Achada: false) { Id = t.Viewer.OcorrenciasDefinidas[^1].Id });
            t.Atualizar();

            var lista = Nome<ItemsControl>(t, "ListaDeResultados");
            var linha = AjudaDeUi.Descendentes<TextBlock>(lista).Single(b => b.Name == "NaoMostrada" && b.IsVisible);
            Assert.Equal("Ela está nesta página, mas não deu para mostrar onde (a palavra pode estar partida no fim de uma linha).", linha.Text);
            Assert.False(Visivel(t, "AvisoDaBuscaFaixa")); // aberto, o painel diz o mesmo
            Assert.Equal("1 de 2 neste livro", Texto(t, "ContagemDaBuscaBloco")); // a contagem nao muda

            t.Vista.AlternarPainelPeloTecladoCommand.Execute(null);
            t.Atualizar();

            Assert.True(Visivel(t, "AvisoDaBuscaFaixa"));
            Assert.Equal("Ocorrência 1 na p. 3. Ela está nesta página, mas não deu para mostrar onde (a palavra pode estar partida no fim de uma linha).", TextoDoAviso(t));
            Assert.Equal("Dispensar o aviso", AutomationProperties.GetName(Nome<Button>(t, "BotaoDispensarAvisoDaBusca")));
            AjudaDeUi.Clicar(Nome<Button>(t, "BotaoDispensarAvisoDaBusca"));
            t.Atualizar();
            Assert.False(Visivel(t, "AvisoDaBuscaFaixa"));
        });
    }

    // ---------- livro sem busca ----------

    [Theory]
    [InlineData(SituacaoTexto.NaoIndexado, "Busca ainda não preparada", "A busca deste livro ainda não foi preparada.")]
    [InlineData(SituacaoTexto.SemCamadaDeTexto, "Sem busca: PDF digitalizado", "PDF digitalizado: as páginas são imagens, não há texto para buscar.")]
    public void Sem_busca_o_campo_e_desabilitado_com_o_texto_e_a_dica_do_motivo(SituacaoTexto situacao, string textoDoCampo, string primeiraLinha)
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync(situacao: situacao);
            var campo = t.Vista.CampoDeBuscaDoLeitor;
            Assert.True(campo.IsReadOnly);
            Assert.Equal(textoDoCampo, Texto(t, "PlaceholderDaBuscaBloco"));
            Assert.Equal("Buscar neste livro, indisponível", AutomationProperties.GetName(campo));
            Assert.StartsWith(primeiraLinha, AutomationProperties.GetHelpText(campo));

            t.Vm.PedirBuscaCommand.Execute(null); // Ctrl+F
            t.Atualizar();

            Assert.True(campo.IsKeyboardFocused);
            Assert.True(t.Vista.DicaDoCampoAberta);
            var paragrafos = AjudaDeUi.Descendentes<TextBlock>(t.Vista.DicaDoCampoDeBusca!.Child).Select(b => b.Text).ToList();
            Assert.Equal(primeiraLinha, paragrafos[0]);
            if (situacao == SituacaoTexto.NaoIndexado)
            {
                Assert.Equal(
                    ["A busca deste livro ainda não foi preparada.", "Dá para ler, marcar, destacar e anotar.", "A leitura do texto acontece sozinha, em segundo plano; a busca aparece aqui quando ela terminar."],
                    paragrafos);
            }
        });
    }

    [Fact]
    public void Dica_do_campo_desabilitado_fecha_com_Esc_e_nao_deixa_digitar()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync(situacao: SituacaoTexto.NaoIndexado);
            t.Vm.PedirBuscaCommand.Execute(null);
            t.Atualizar();
            Assert.True(t.Vista.DicaDoCampoAberta);

            Teclar(t.Vista.CampoDeBuscaDoLeitor, Key.Escape);
            t.Atualizar();

            Assert.False(t.Vista.DicaDoCampoAberta);
            Assert.Equal(0, t.Busca.Total);
        });
    }

    [Fact]
    public void Falha_de_leitura_mostra_a_causa_na_dica_e_as_quatro_linhas()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync(situacao: SituacaoTexto.ExtracaoFalhou);
            t.Busca.CausaDaFalha = _ => CausaDoIndice.PdfDanificado;
            // o livro ja abriu antes de o fake responder: reabre para a leitura da causa enxergar a resposta
            var livro = t.Abrir.Semear(340, situacao: SituacaoTexto.ExtracaoFalhou);
            await t.Vm.AbrirAsync(livro.Id);
            t.Viewer.Mudou(1);
            await AjudaDeUi.EsperarAsync(() => t.Vm.CausaDoIndiceDaBusca == CausaDoIndice.PdfDanificado, "a causa nao chegou");

            t.Vm.PedirBuscaCommand.Execute(null);
            t.Atualizar();

            Assert.Equal("Sem busca: não deu para preparar", Texto(t, "PlaceholderDaBuscaBloco"));
            var textos = AjudaDeUi.Descendentes<TextBlock>(t.Vista.DicaDoCampoDeBusca!.Child).Select(b => b.Text).ToList();
            Assert.Equal(
            [
                "Não deu para preparar a busca deste livro.",
                "Uma parte do arquivo está danificada: as páginas abrem, mas o texto delas não pôde ser lido.",
                "Dá para ler, marcar e anotar.",
                "Se tiver outra cópia do PDF, importe-a: ela entra como um livro novo.",
                "O ALEXANDRIA tenta de novo uma vez, na próxima vez que abrir.",
            ], textos);
        });
    }

    // ---------- banco indisponivel, livro nao encontrado ----------

    [Fact]
    public void Banco_indisponivel_aberto_mostra_o_painel_com_Tentar_de_novo_e_fechado_a_faixa_terracota()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Busca.Resposta = _ => ResultadoBusca.Indisponivel(false);
            await BuscarAsync(t, "virtude");

            Assert.Equal("Falhou", Texto(t, "ContagemDaBuscaBloco"));
            Assert.Equal("Resultados", Texto(t, "TextoDaAbaResultados"));
            Assert.True(Visivel(t, "BancoIndisponivelNoPainel"));
            Assert.Equal("Tentar de novo", (string)Nome<Button>(t, "BotaoTentarBuscarDeNovo").Content);
            Assert.False(Visivel(t, "AvisoDaBuscaFaixa"));
            Assert.Equal("Não deu para buscar agora", t.Vista.TextoDoAnuncioUrgenteDaBusca);

            t.Busca.Resposta = _ => ResultadosDeBusca.Com(4);
            AjudaDeUi.Clicar(Nome<Button>(t, "BotaoTentarBuscarDeNovo"));
            await t.Vm.AguardarBuscaAsync();
            t.Atualizar();
            Assert.Equal("1 de 1 neste livro", Texto(t, "ContagemDaBuscaBloco")); // o Enter refez a busca e foi a primeira

            t.Busca.Resposta = _ => ResultadoBusca.Indisponivel(false);
            await BuscarAsync(t, "virtudes");
            t.Vista.AlternarPainelPeloTecladoCommand.Execute(null);
            t.Atualizar();
            Assert.True(Visivel(t, "AvisoDaBuscaFaixa"));
            Assert.Equal("Não deu para buscar agora. A biblioteca não respondeu; tecle Enter no campo para tentar de novo. Se não voltar, feche e abra o ALEXANDRIA.", TextoDoAviso(t));
        });
    }

    [Fact]
    public void Livro_nao_encontrado_leva_a_tela_de_erro_aprovada()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Busca.Resposta = _ => ResultadoBusca.SemBusca(CausaSemBusca.LivroNaoEncontrado, CausaDoIndice.Nenhuma, false);
            await BuscarAsync(t, "virtude");

            Assert.Equal(EstadoDoLeitor.Erro, t.Vm.Estado);
            Assert.Equal(FaseDaTela.Erro, t.Vista.Fase);
        });
    }

    // ---------- Esc em dois niveis, descarte ----------

    [Fact]
    public void Esc_no_campo_limpa_a_busca_e_devolve_o_foco_a_pagina_o_seguinte_volta_a_Estante()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Busca.Resposta = _ => ResultadosDeBusca.Com(3, 7);
            await BuscarAsync(t, "virtude");
            t.Vista.CampoDeBuscaDoLeitor.Focus();
            Keyboard.Focus(t.Vista.CampoDeBuscaDoLeitor);

            Teclar(t.Vista.CampoDeBuscaDoLeitor, Key.Escape);
            t.Atualizar();

            Assert.Equal(string.Empty, t.Vista.CampoDeBuscaDoLeitor.Text);
            Assert.Equal(EstadoDoLeitor.Lendo, t.Vm.Estado);
            Assert.False(Visivel(t, "AbasDeBusca"));
            Assert.Equal(string.Empty, Texto(t, "ContagemDaBuscaBloco"));
            Assert.Empty(t.Vista.ReguaDoLeitor.Modelo.TiquesDaBusca);

            t.Vista.EscPeloTecladoCommand.Execute(null);
            await Task.Delay(50);
            Assert.NotEqual(EstadoDoLeitor.Lendo, t.Vm.Estado);
        });
    }

    // ---------- largura da barra ----------

    [Fact]
    public void Barra_estreita_usa_campo_de_240_reserva_de_328_e_contagem_curta()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync(largura: 1100);
            t.Busca.Resposta = _ => ResultadosDeBusca.Com(3, 7);
            await BuscarAsync(t, "virtude");

            Assert.Equal(240, Nome<Border>(t, "CampoDeBuscaBorda").ActualWidth);
            Assert.Equal(328, Nome<Grid>(t, "ReservaDasAcoes").ActualWidth);
            Assert.Equal("2", Texto(t, "ContagemDaBuscaBloco"));
        });
    }

    [Fact]
    public void Barra_larga_usa_campo_de_280_e_reserva_de_368()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync(largura: 1280);
            Assert.Equal(280, Nome<Border>(t, "CampoDeBuscaBorda").ActualWidth);
            Assert.Equal(368, Nome<Grid>(t, "ReservaDasAcoes").ActualWidth);
        });
    }

    // ---------- acessibilidade: regioes vivas ----------

    [Fact]
    public void Anuncios_viram_texto_das_regioes_vivas_Polite_e_Assertive()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(Nome<TextBlock>(t, "AnuncioDaBuscaBloco")));
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(Nome<TextBlock>(t, "AnuncioUrgenteDaBuscaBloco")));

            t.Busca.Resposta = _ => ResultadosDeBusca.Com(3, 7);
            await BuscarAsync(t, "virtude");
            t.Relogio.Avancar(TimeSpan.FromMilliseconds(500));
            t.Atualizar();
            Assert.Equal("2 ocorrências em 2 páginas", t.Vista.TextoDoAnuncioDaBusca);

            await EnterAsync(t);
            Assert.Equal("1 de 2, página 3", t.Vista.TextoDoAnuncioDaBusca);
        });
    }

    [Fact]
    public void Ordem_do_Tab_na_barra_tem_o_campo_depois_do_zoom_e_antes_do_marcador()
    {
        Sta(async () =>
        {
            using var t = await AbertaAsync();
            t.Busca.Resposta = _ => ResultadosDeBusca.Com(3, 7);
            await BuscarAsync(t, "virtude");
            var focaveis = AjudaDeUi.Descendentes<Control>(t.Vista.BarraDoLeitor).Where(c => c.Focusable && c.IsVisible && c.IsEnabled).ToList();
            var nomes = focaveis.Select(c => c.Name).ToList();

            var campo = nomes.IndexOf("CampoDeBusca");
            Assert.True(campo > nomes.IndexOf("CampoDaPagina"));
            Assert.True(campo > nomes.IndexOf("BotaoZoomMais"));
            Assert.True(campo < nomes.IndexOf("BotaoOcorrenciaAnterior"));
            Assert.True(nomes.IndexOf("BotaoOcorrenciaAnterior") < nomes.IndexOf("BotaoProximaOcorrencia"));
            Assert.True(nomes.IndexOf("BotaoProximaOcorrencia") < nomes.IndexOf("BotaoMarcador"));
        });
    }
}
