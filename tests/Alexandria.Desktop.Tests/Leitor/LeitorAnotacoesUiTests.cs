using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Windows.Shapes.Rectangle;
using Caminho = System.Windows.Shapes.Path;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using static Alexandria.Desktop.Tests.Leitor.AjudaDeUi;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// E4-3 (parte 2), o painel de destaques e notas na tela do Leitor (WPF real em STA, sem WebView2, sem mouse nem teclado reais). O ViewModel usa os
/// casos de uso REAIS sobre um SQLite temporario (<see cref="TelaDeAnotacoes"/>); o viewer e falso. Eventos de teclado sao levantados por codigo.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class LeitorAnotacoesUiTests
{
    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    private static T Nome<T>(TelaDeAnotacoes t, string nome) where T : class => (T)t.Vista.FindName(nome);

    private static T Em<T>(ItemsControl lista, object item, string nome) where T : FrameworkElement
    {
        Bombear(lista.Dispatcher);
        lista.UpdateLayout();
        return Nomeado<T>(Linha(lista, item), nome);
    }

    private static Brush Recurso(TelaDeAnotacoes t, string chave) => (Brush)t.Vista.FindResource(chave);

    private static void MesmaCor(Brush esperado, Brush? real) => Assert.Equal(((SolidColorBrush)esperado).Color, ((SolidColorBrush?)real)?.Color);

    private static string Nomeia(DependencyObject o) => AutomationProperties.GetName(o);

    private static void EscolherAba(TelaDeAnotacoes t, AbaDoPainel aba)
    {
        var botao = aba switch { AbaDoPainel.Destaques => t.Vista.BotaoDaAbaDestaques, AbaDoPainel.Notas => t.Vista.BotaoDaAbaNotas, _ => t.Vista.BotaoDaAbaMarcadores };
        ((ISelectionItemProvider)new RadioButtonAutomationPeer(botao).GetPattern(PatternInterface.SelectionItem)!).Select();
        t.Atualizar();
    }

    /// <summary>Levanta a tecla como o WPF: Preview e, se ninguem tratou, a tecla (onde os KeyBindings da tela agem).</summary>
    private static void Teclar(IInputElement alvo, Key tecla)
    {
        var fonte = PresentationSource.FromVisual((Visual)alvo);
        var previa = new KeyEventArgs(Keyboard.PrimaryDevice, fonte, Environment.TickCount, tecla) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        alvo.RaiseEvent(previa);
        if (!previa.Handled)
        {
            alvo.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, fonte, Environment.TickCount, tecla) { RoutedEvent = Keyboard.KeyDownEvent });
        }
    }

    private static async Task DigitarAsync(TelaDeAnotacoes t, NotaDoPainel nota, string texto)
    {
        var campo = Em<TextBox>(t.Vista.ListaDeNotasDoPainel, nota, "CampoDaNota");
        campo.Text = texto; // o binding de dois sentidos manda cada mudanca ao Corpo (e ao autosave)
        Assert.Equal(texto, nota.Corpo);
        await Task.CompletedTask;
    }

    private static async Task SalvarAsync(TelaDeAnotacoes t, NotaDoPainel nota)
    {
        t.Relogio.Avancar(TimeSpan.FromMilliseconds(600));
        await EsperarAsync(() => nota.Estado == EstadoDeGravacaoDaNota.Salvo, "o autosave nao gravou");
        t.Atualizar();
    }

    // ---------- (1) estrutura, abas, contagens, nomes ----------

    [Fact]
    public void O_painel_tem_tres_abas_com_contagem_nomes_de_automacao_e_so_a_escolhida_aparece()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();

            Assert.Equal("Marcadores 0 · Destaques 0 · Notas 0", t.Vista.TextoDasAbas);
            var abas = Nome<StackPanel>(t, "AbasDoPainel");
            Assert.Equal("Seções do painel", Nomeia(abas));
            Assert.Equal("Marcadores 0", Nomeia(t.Vista.BotaoDaAbaMarcadores));
            Assert.Equal("Destaques 0", Nomeia(t.Vista.BotaoDaAbaDestaques));
            Assert.Equal("Notas 0", Nomeia(t.Vista.BotaoDaAbaNotas));
            Assert.Equal("0 notas", AutomationProperties.GetHelpText(t.Vista.BotaoDaAbaNotas));
            Assert.True(t.Vista.BotaoDaAbaMarcadores.IsChecked);
            Assert.Equal(AbaDoPainel.Marcadores, t.Vista.AbaAtual);
            MesmaCor(Recurso(t, "Marmore"), t.Vista.BotaoDaAbaMarcadores.Foreground);
            MesmaCor(Recurso(t, "Tinta3"), t.Vista.BotaoDaAbaNotas.Foreground);

            Assert.True(Nome<FrameworkElement>(t, "PainelDeMarcadores").IsVisible);
            Assert.False(Nome<FrameworkElement>(t, "PainelDeDestaques").IsVisible);
            Assert.False(Nome<FrameworkElement>(t, "PainelDeNotas").IsVisible);
            Assert.False(t.Vista.BotaoDaNotaNestaPagina.IsVisible);

            EscolherAba(t, AbaDoPainel.Destaques);
            Assert.Equal(AbaDoPainel.Destaques, t.Vista.AbaAtual);
            Assert.True(Nome<FrameworkElement>(t, "PainelDeDestaques").IsVisible);
            Assert.False(Nome<FrameworkElement>(t, "PainelDeMarcadores").IsVisible);

            EscolherAba(t, AbaDoPainel.Notas);
            Assert.True(Nome<FrameworkElement>(t, "PainelDeNotas").IsVisible);
            Assert.True(t.Vista.BotaoDaNotaNestaPagina.IsVisible);
            Assert.Equal("+ Nota nesta página", t.Vista.BotaoDaNotaNestaPagina.Content);
        });
    }

    [Fact]
    public void Cada_secao_vazia_diz_o_que_fazer_e_o_vazio_dos_marcadores_so_vale_na_sua_aba()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();

            Assert.True(Nome<FrameworkElement>(t, "EstadoVazioDoPainel").IsVisible);
            EscolherAba(t, AbaDoPainel.Destaques);
            Assert.False(Nome<FrameworkElement>(t, "EstadoVazioDoPainel").IsVisible);
            var vazioDestaques = Nome<StackPanel>(t, "EstadoVazioDeDestaques");
            Assert.True(vazioDestaques.IsVisible);
            Assert.Equal(["Nenhum destaque neste livro.", "Selecione um trecho e tecle Ctrl+H para destacar, ou Ctrl+J para anotar."],
                Descendentes<TextBlock>(vazioDestaques).Select(b => b.Text));

            EscolherAba(t, AbaDoPainel.Notas);
            var vazioNotas = Nome<StackPanel>(t, "EstadoVazioDeNotas");
            Assert.True(vazioNotas.IsVisible);
            Assert.Equal(["Nenhuma nota neste livro.", "Selecione um trecho e tecle Ctrl+J, ou use “+ Nota nesta página”."],
                Descendentes<TextBlock>(vazioNotas).Select(b => b.Text));
        });
    }

    [Fact]
    public void As_contagens_das_abas_seguem_o_ViewModel_e_a_dica_de_automacao_concorda_no_numero()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            await t.AnotarAsync(3, "um", "texto um");
            Assert.Equal("Marcadores 0 · Destaques 1 · Notas 1", t.Vista.TextoDasAbas);
            Assert.Equal("1 nota", AutomationProperties.GetHelpText(t.Vista.BotaoDaAbaNotas));
            Assert.Equal("1 destaque", AutomationProperties.GetHelpText(t.Vista.BotaoDaAbaDestaques));

            await t.AnotarAsync(8, "dois", "texto dois");
            Assert.Equal("Marcadores 0 · Destaques 2 · Notas 2", t.Vista.TextoDasAbas);
            Assert.Equal("2 notas", AutomationProperties.GetHelpText(t.Vista.BotaoDaAbaNotas));
            Assert.Equal("2 destaques", AutomationProperties.GetHelpText(t.Vista.BotaoDaAbaDestaques));
            Assert.Equal("Notas 2", Nomeia(t.Vista.BotaoDaAbaNotas));
        });
    }

    // ---------- lista de destaques ----------

    [Fact]
    public void O_item_de_destaque_mostra_pagina_citacao_indicador_de_nota_e_os_nomes_certos()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var semNota = await t.DestacarAsync(3, "O que não é útil ao enxame não é útil à abelha.");
            var comNota = (await t.AnotarAsync(5, "Tudo é efêmero: quem lembra e o que é lembrado.", "Usar na redação sobre memória.")).DestaqueId!.Value;
            EscolherAba(t, AbaDoPainel.Destaques);
            var lista = t.Vista.ListaDeDestaquesDoPainel;
            var outro = t.Vista.ListaDeDestaquesDoPainel.Items.Cast<DestaqueDoPainel>().Single(d => d.Id == comNota);

            Assert.Equal("p. 3", Descendentes<TextoEspacado>(Linha(lista, semNota)).First().Texto);
            var ir = Em<Button>(lista, semNota, "IrParaODestaque");
            Assert.Equal("Destaque da página 3", Nomeia(ir));
            Assert.Equal("O que não é útil ao enxame não é útil à abelha.", AutomationProperties.GetHelpText(ir));
            Assert.Equal("O que não é útil ao enxame não é útil à abelha.", Em<TextBlock>(lista, semNota, "CitacaoDoDestaque").Text);
            Assert.Equal("Excluir destaque da página 3", Nomeia(Em<Button>(lista, semNota, "ExcluirODestaque")));
            Assert.False(Em<FrameworkElement>(lista, semNota, "IndicadorDeNota").IsVisible);
            Assert.True(Em<Button>(lista, semNota, "AdicionarNotaAoDestaque").IsVisible);
            Assert.False(Em<Button>(lista, semNota, "AbrirANotaDoDestaque").IsVisible);

            var indicador = Em<FrameworkElement>(lista, outro, "IndicadorDeNota");
            Assert.True(indicador.IsVisible);
            Assert.Contains(Descendentes<TextBlock>(indicador), b => b.Text == "Com nota");
            Assert.True(Em<Button>(lista, outro, "AbrirANotaDoDestaque").IsVisible);
            Assert.False(Em<Button>(lista, outro, "AdicionarNotaAoDestaque").IsVisible);
            Assert.False(Em<FrameworkElement>(lista, outro, "ConfirmacaoDoDestaque").IsVisible);
        });
    }

    [Fact]
    public void Clicar_ou_teclar_Enter_no_destaque_vai_ao_destaque_e_o_marca_como_selecionado()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var d = await t.DestacarAsync(40, "um trecho");
            EscolherAba(t, AbaDoPainel.Destaques);
            var lista = t.Vista.ListaDeDestaquesDoPainel;
            MesmaCor(Brushes.Transparent, Em<Rectangle>(lista, d, "BarraDeSelecao").Fill);
            t.Viewer.PaginasPedidas.Clear();

            Clicar(Em<Button>(lista, d, "IrParaODestaque"));
            await EsperarAsync(() => t.Viewer.PaginasPedidas.Contains(40), "o destaque nao levou o viewer a pagina");
            t.Atualizar();

            Assert.True(d.Selecionado);
            MesmaCor(Recurso(t, "Marmore"), Em<Rectangle>(lista, d, "BarraDeSelecao").Fill);
            Assert.Equal("Selecionado", AutomationProperties.GetItemStatus(Em<FrameworkElement>(lista, d, "Raiz")));
        });
    }

    [Fact]
    public void Adicionar_nota_ao_destaque_cria_a_nota_abre_a_aba_Notas_e_poe_o_foco_no_campo()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var d = await t.DestacarAsync(12, "trecho sem nota");
            EscolherAba(t, AbaDoPainel.Destaques);

            Clicar(Em<Button>(t.Vista.ListaDeDestaquesDoPainel, d, "AdicionarNotaAoDestaque"));
            await EsperarAsync(() => t.Vm.NotaEmEdicao is not null, "a nota nao abriu em edicao");
            var nota = t.Vm.NotaEmEdicao!;
            Assert.Equal(d.Id, nota.DestaqueId);
            await EsperarAsync(() => Em<TextBox>(t.Vista.ListaDeNotasDoPainel, nota, "CampoDaNota").IsKeyboardFocused, "o foco nao foi para o campo");
            Assert.Equal(AbaDoPainel.Notas, t.Vista.AbaAtual);
        });
    }

    [Fact]
    public void Ver_nota_abre_a_nota_do_destaque_em_edicao_na_aba_Notas()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(12, "trecho", "texto da nota");
            Assert.Null(t.Vm.NotaEmEdicao);
            EscolherAba(t, AbaDoPainel.Destaques);

            Clicar(Em<Button>(t.Vista.ListaDeDestaquesDoPainel, t.Vm.DestaquesNoPainel.Single(), "AbrirANotaDoDestaque"));
            await EsperarAsync(() => nota.EmEdicao, "a nota nao abriu");
            await EsperarAsync(() => Em<TextBox>(t.Vista.ListaDeNotasDoPainel, nota, "CampoDaNota").IsKeyboardFocused, "o foco nao foi para o campo");
            Assert.Equal(AbaDoPainel.Notas, t.Vista.AbaAtual);
        });
    }

    // ---------- (2) edicao da nota ----------

    [Fact]
    public void Ao_anotar_a_nota_nasce_em_edicao_com_o_foco_no_campo_e_o_rodape_do_desenho()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync(12);
            var nota = await t.AnotarAsync(12, "Como é fácil afastar e apagar toda impressão incômoda");
            var lista = t.Vista.ListaDeNotasDoPainel;

            Assert.Equal(AbaDoPainel.Notas, t.Vista.AbaAtual); // a edicao leva o painel a secao certa
            var campo = Em<TextBox>(lista, nota, "CampoDaNota");
            await EsperarAsync(() => campo.IsKeyboardFocused, "o campo nao recebeu o foco ao criar");
            Assert.Equal(NotaDoPainel.LimiteDoCorpo, campo.MaxLength);
            Assert.Equal(20000, campo.MaxLength);
            Assert.Equal(TextWrapping.Wrap, campo.TextWrapping);
            Assert.True(campo.AcceptsReturn);
            Assert.False(campo.AcceptsTab); // Tab sai do campo: nada de armadilha de foco
            Assert.Equal("Texto da nota", Nomeia(campo));
            Assert.Equal("Nota da página 12", AutomationProperties.GetHelpText(campo));
            Assert.Equal(Visibility.Visible, ((TextBlock)campo.Template.FindName("Apoio", campo)).Visibility); // "Escreva a sua nota"
            Assert.Equal("Escreva a sua nota", ((TextBlock)campo.Template.FindName("Apoio", campo)).Text);
            Assert.Equal("Nota criada na página 12.", t.Vista.TextoDoAnuncioDoPainel);

            var rodape = Em<Grid>(lista, nota, "RodapeDaNota");
            Assert.True(rodape.IsVisible);
            var excluir = Em<Button>(lista, nota, "ExcluirANota");
            var estado = Em<TextBlock>(lista, nota, "EstadoDaNota");
            var pronto = Em<Button>(lista, nota, "BotaoPronto");
            Assert.Equal("Excluir nota", excluir.Content);
            Assert.Equal("Excluir nota da página 12", Nomeia(excluir));
            Assert.Equal("Salvo", estado.Text);
            Assert.True(Em<Caminho>(lista, nota, "IconeSalvo").IsVisible);
            Assert.Equal("Pronto", pronto.Content);
            MesmaCor(Recurso(t, "Terracota"), excluir.Foreground);
            MesmaCor(Recurso(t, "Tinta3"), estado.Foreground);
            // Ordem do desenho: Excluir nota (esquerda) · estado · Pronto (direita)
            double X(FrameworkElement e) => e.TransformToAncestor(rodape).Transform(new Point(0, 0)).X;
            Assert.True(X(excluir) < X(estado) && X(estado) < X(pronto));
            Assert.True(X(pronto) + pronto.ActualWidth <= rodape.ActualWidth + 0.5, "o Pronto passou do rodape");
            // O estado e TEXTO, nao botao.
            Assert.IsType<TextBlock>(estado);
            Assert.DoesNotContain(Descendentes<Button>(rodape), b => b.Content as string == "Salvo");
            Assert.False(estado.Focusable);
        });
    }

    [Fact]
    public void O_rodape_acompanha_o_estado_Salvando_Salvo_e_Nao_salvo_com_apoio_e_Tentar_de_novo()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(5, "trecho");
            var lista = t.Vista.ListaDeNotasDoPainel;
            var estado = Em<TextBlock>(lista, nota, "EstadoDaNota");
            var icone = Em<Caminho>(lista, nota, "IconeSalvo");

            await DigitarAsync(t, nota, "Treinar isso antes de responder e-mail difícil.");
            t.Atualizar();
            Assert.Equal("Salvando…", estado.Text);
            Assert.False(icone.IsVisible);
            MesmaCor(Recurso(t, "Tinta3"), estado.Foreground);
            await SalvarAsync(t, nota);
            Assert.Equal("Salvo", estado.Text);
            Assert.True(icone.IsVisible);

            t.Atualizacao.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
            await DigitarAsync(t, nota, "Treinar isso antes de responder e-mail difícil. Mais.");
            t.Relogio.Avancar(TimeSpan.FromMilliseconds(600));
            await EsperarAsync(() => nota.Estado == EstadoDeGravacaoDaNota.NaoSalvo, "o estado nao virou Nao salvo");
            t.Atualizar();
            Assert.Equal("Não salvo", estado.Text);
            Assert.False(icone.IsVisible);
            MesmaCor(Recurso(t, "Terracota"), estado.Foreground);
            var bloco = Em<StackPanel>(lista, nota, "BlocoNaoSalvo");
            Assert.True(bloco.IsVisible);
            Assert.Equal("O texto continua aqui. O ALEXANDRIA tenta salvar de novo a cada 5 segundos.", Em<TextBlock>(lista, nota, "ApoioDoNaoSalvo").Text);
            var tentar = Em<Button>(lista, nota, "TentarDeNovo");
            Assert.Equal("Tentar de novo", tentar.Content);
            Assert.True(tentar.IsVisible);
            Assert.Equal("Treinar isso antes de responder e-mail difícil. Mais.", Em<TextBox>(lista, nota, "CampoDaNota").Text); // o texto nao se perde

            t.Atualizacao.Falha = null;
            Clicar(tentar);
            await EsperarAsync(() => nota.Estado == EstadoDeGravacaoDaNota.Salvo, "Tentar de novo nao salvou");
            t.Atualizar();
            Assert.Equal("Salvo", estado.Text);
            Assert.False(bloco.IsVisible);
        });
    }

    [Fact]
    public void Pronto_fecha_a_edicao_mostra_o_resumo_e_devolve_o_foco_ao_Editar()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(5, "trecho");
            var lista = t.Vista.ListaDeNotasDoPainel;
            await DigitarAsync(t, nota, "Reler antes do treino de segunda.");
            Em<Button>(lista, nota, "BotaoPronto").Focus();

            Clicar(Em<Button>(lista, nota, "BotaoPronto"));
            await EsperarAsync(() => !nota.EmEdicao, "o Pronto nao concluiu a edicao");
            t.Atualizar();

            Assert.False(Em<FrameworkElement>(lista, nota, "VisaoDeEdicao").IsVisible);
            Assert.True(Em<FrameworkElement>(lista, nota, "VisaoNormal").IsVisible);
            Assert.Equal("Reler antes do treino de segunda.", Em<TextBlock>(lista, nota, "ResumoDoCorpo").Text);
            Assert.Equal("Nota da página 5", Nomeia(Em<Button>(lista, nota, "IrParaANota")));
            Assert.Equal("Editar nota da página 5", Nomeia(Em<Button>(lista, nota, "EditarANota")));
            await EsperarAsync(() => Em<Button>(lista, nota, "EditarANota").IsKeyboardFocused, "o foco nao voltou ao Editar");
        });
    }

    [Fact]
    public void Nota_nova_que_continua_vazia_some_no_Pronto_e_o_leitor_de_tela_e_avisado()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(5, "trecho");

            Clicar(Em<Button>(t.Vista.ListaDeNotasDoPainel, nota, "BotaoPronto"));
            await EsperarAsync(() => t.Vm.Notas.Count == 0, "a nota vazia nao foi descartada");
            t.Atualizar();

            Assert.Equal("Nota vazia da página 5 descartada.", t.Vista.TextoDoAnuncioDoPainel);
            Assert.Equal("Marcadores 0 · Destaques 1 · Notas 0", t.Vista.TextoDasAbas);
            Assert.True(Nome<FrameworkElement>(t, "EstadoVazioDeNotas").IsVisible);
        });
    }

    [Fact]
    public void Nota_de_pagina_pelo_botao_nasce_em_edicao_na_pagina_atual_com_o_foco_no_campo()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync(77);
            EscolherAba(t, AbaDoPainel.Notas);

            Clicar(t.Vista.BotaoDaNotaNestaPagina);
            await EsperarAsync(() => t.Vm.NotaEmEdicao is not null, "a nota de pagina nao foi criada");
            var nota = t.Vm.NotaEmEdicao!;
            t.Atualizar();

            Assert.Equal(77, nota.Pagina);
            Assert.True(nota.EhDePagina);
            var lista = t.Vista.ListaDeNotasDoPainel;
            await EsperarAsync(() => Em<TextBox>(lista, nota, "CampoDaNota").IsKeyboardFocused, "o foco nao foi para o campo");
            Assert.Equal("Nota de página", Em<TextBlock>(lista, nota, "RotuloDeNotaDePagina").Text);
            Assert.True(Em<TextBlock>(lista, nota, "RotuloDeNotaDePagina").IsVisible);
            Assert.False(nota.TemCitacao); // sem citacao: a faixa da citacao nao aparece
            Assert.Equal("Nota criada na página 77.", t.Vista.TextoDoAnuncioDoPainel);
        });
    }

    // ---------- excluir nota ----------

    [Fact]
    public void Excluir_nota_pergunta_na_linha_com_o_foco_em_Manter_e_Manter_devolve_o_foco_a_Excluir_nota()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(5, "trecho");
            await DigitarAsync(t, nota, "texto");
            var lista = t.Vista.ListaDeNotasDoPainel;
            Em<Button>(lista, nota, "ExcluirANota").Focus();

            Clicar(Em<Button>(lista, nota, "ExcluirANota"));
            t.Atualizar();
            var confirmacao = Em<Grid>(lista, nota, "ConfirmacaoDaNota");
            Assert.True(nota.PedindoExclusao);
            Assert.True(confirmacao.IsVisible);
            Assert.False(Em<FrameworkElement>(lista, nota, "RodapeDaNota").IsVisible); // a pergunta ocupa o lugar do rodape
            Assert.Equal("Excluir esta nota?", Descendentes<TextBlock>(confirmacao).First().Text);
            Assert.Equal("Confirmar exclusão", Nomeia(confirmacao));
            var excluir = Em<Button>(lista, nota, "ConfirmarExclusaoDaNota");
            var manter = Em<Button>(lista, nota, "ManterANota");
            Assert.Equal("Excluir", excluir.Content);
            Assert.Equal("Manter", manter.Content);
            MesmaCor(Recurso(t, "Terracota"), excluir.BorderBrush); // perigo-contorno
            MesmaCor(Recurso(t, "Terracota"), excluir.Foreground);
            MesmaCor(Recurso(t, "Ouro"), manter.BorderBrush); // secundario
            await EsperarAsync(() => manter.IsKeyboardFocused, "o foco inicial deve ficar em Manter");

            Clicar(manter);
            await EsperarAsync(() => !nota.PedindoExclusao, "Manter nao desistiu");
            t.Atualizar();
            Assert.True(Em<FrameworkElement>(lista, nota, "RodapeDaNota").IsVisible);
            Assert.Contains(nota, t.Vm.Notas);
            await EsperarAsync(() => Em<Button>(lista, nota, "ExcluirANota").IsKeyboardFocused, "o foco nao voltou a Excluir nota");
        });
    }

    [Fact]
    public void Esc_na_pergunta_mantem_a_nota_e_nao_volta_para_a_Estante_nem_pelo_KeyBinding_da_tela()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(5, "trecho");
            await DigitarAsync(t, nota, "texto");
            var lista = t.Vista.ListaDeNotasDoPainel;
            Clicar(Em<Button>(lista, nota, "ExcluirANota"));
            t.Atualizar();
            var manter = Em<Button>(lista, nota, "ManterANota");
            await EsperarAsync(() => manter.IsKeyboardFocused, "o foco inicial deve ficar em Manter");

            Teclar(manter, Key.Escape);
            t.Atualizar();

            Assert.False(nota.PedindoExclusao);
            Assert.Contains(nota, t.Vm.Notas);
            Assert.Equal(0, t.Shell.Estantes); // o Esc nao saiu do livro
            Assert.Equal(EstadoDoLeitor.Lendo, t.Vm.Estado);

            // Fora da pergunta e fora do painel o KeyBinding da tela tambem mantem (o foco pode estar em qualquer lugar da tela).
            nota.PedindoExclusao = true;
            t.Vista.EscPeloTecladoCommand.Execute(null);
            Assert.False(nota.PedindoExclusao);
            Assert.Equal(0, t.Shell.Estantes);
        });
    }

    [Fact]
    public void Confirmar_Excluir_apaga_a_nota_anuncia_e_deixa_o_destaque()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(9, "trecho", "texto");
            var lista = t.Vista.ListaDeNotasDoPainel;
            Clicar(Em<Button>(lista, nota, "EditarANota"));
            await EsperarAsync(() => nota.EmEdicao, "nao abriu");
            t.Atualizar();
            Clicar(Em<Button>(lista, nota, "ExcluirANota"));
            t.Atualizar();

            Clicar(Em<Button>(lista, nota, "ConfirmarExclusaoDaNota"));
            await EsperarAsync(() => t.Vm.Notas.Count == 0, "a nota nao foi excluida");
            t.Atualizar();

            Assert.Equal("Nota da página 9 excluída.", t.Vista.TextoDoAnuncioDoPainel);
            Assert.Single(t.Vm.DestaquesNoPainel);
            Assert.False(t.Vm.DestaquesNoPainel[0].TemNota);
            Assert.Equal("Marcadores 0 · Destaques 1 · Notas 0", t.Vista.TextoDasAbas);
        });
    }

    // ---------- excluir destaque ----------

    [Fact]
    public void Excluir_destaque_sem_nota_nao_pergunta_vira_linha_de_desfazer_e_ao_acabar_leva_o_foco_ao_vizinho()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var a = await t.DestacarAsync(3, "primeiro");
            var b = await t.DestacarAsync(8, "segundo");
            EscolherAba(t, AbaDoPainel.Destaques);
            var lista = t.Vista.ListaDeDestaquesDoPainel;
            var lixeira = Em<Button>(lista, a, "ExcluirODestaque");
            lixeira.Focus();

            Clicar(lixeira);
            await EsperarAsync(() => a.ExclusaoRecente, "o destaque nao foi excluido");
            t.Atualizar();

            // E7-5 (A-05): a linha continua no lugar como "Destaque excluido · Desfazer" (foco em Desfazer); a contagem ja nao a conta.
            Assert.Equal([a, b], t.Vm.DestaquesNoPainel);
            Assert.Equal(1, t.Vm.ContagemDeDestaques);
            await EsperarAsync(() => Em<Button>(lista, a, "BotaoDesfazerODestaque").IsKeyboardFocused, "o foco nao foi para Desfazer");
            t.Vm.DispensarDesfazeres(); // a janela de desfazer acaba (aqui: painel fechado): a linha sai e o foco vai ao proximo
            t.Atualizar();
            Assert.Equal([b], t.Vm.DestaquesNoPainel);
            Assert.Null(t.Vm.AvisoInformativoDoPainel);
            Assert.False(Nome<FrameworkElement>(t, "AvisoInformativoDoPainelBloco").IsVisible);
            await EsperarAsync(() => Em<Button>(lista, b, "IrParaODestaque").IsKeyboardFocused, "o foco nao foi ao proximo destaque");
        });
    }

    [Fact]
    public void Excluir_destaque_com_nota_pergunta_ANTES_com_o_texto_da_nota_de_pagina_e_so_exclui_no_Excluir()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(5, "trecho com nota", "minha nota");
            var destaque = t.Vm.DestaquesNoPainel.Single();
            EscolherAba(t, AbaDoPainel.Destaques);
            var lista = t.Vista.ListaDeDestaquesDoPainel;
            var lixeira = Em<Button>(lista, destaque, "ExcluirODestaque");
            lixeira.Focus();

            Clicar(lixeira);
            t.Atualizar();
            var confirmacao = Em<FrameworkElement>(lista, destaque, "ConfirmacaoDoDestaque");
            Assert.True(confirmacao.IsVisible);
            Assert.Single(t.Vm.DestaquesNoPainel); // nada foi excluido ainda
            Assert.Null(t.Vm.AvisoInformativoDoPainel);
            var texto = Em<TextBlock>(lista, destaque, "TextoDaConfirmacaoDoDestaque");
            Assert.Equal("Este destaque tem uma nota. Se você excluir o destaque, a nota continua como nota da página 5.", texto.Text);
            Assert.Equal("Confirmar exclusão", Nomeia(confirmacao));
            Assert.Equal("Excluir", Em<Button>(lista, destaque, "ConfirmarExclusaoDoDestaque").Content);
            Assert.Equal("Manter", Em<Button>(lista, destaque, "ManterODestaque").Content);
            MesmaCor(Recurso(t, "Terracota"), Em<Button>(lista, destaque, "ConfirmarExclusaoDoDestaque").Foreground);
            await EsperarAsync(() => Em<Button>(lista, destaque, "ManterODestaque").IsKeyboardFocused, "o foco inicial deve ficar em Manter");

            // Esc mantem e devolve o foco a lixeira; nao volta a Estante.
            Teclar(Em<Button>(lista, destaque, "ManterODestaque"), Key.Escape);
            t.Atualizar();
            Assert.False(confirmacao.IsVisible);
            Assert.Single(t.Vm.DestaquesNoPainel);
            Assert.Equal(0, t.Shell.Estantes);
            await EsperarAsync(() => lixeira.IsKeyboardFocused, "o foco nao voltou a lixeira");

            // Manter pelo botao tambem desiste.
            Clicar(lixeira);
            t.Atualizar();
            Assert.True(confirmacao.IsVisible);
            Clicar(Em<Button>(lista, destaque, "ManterODestaque"));
            t.Atualizar();
            Assert.False(confirmacao.IsVisible);
            Assert.Single(t.Vm.DestaquesNoPainel);

            // Excluir de verdade: o destaque sai, a nota continua como nota da pagina e o aviso informativo diz isso DEPOIS.
            Clicar(lixeira);
            t.Atualizar();
            Clicar(Em<Button>(lista, destaque, "ConfirmarExclusaoDoDestaque"));
            await EsperarAsync(() => t.Vm.DestaquesNoPainel.Count == 0, "o destaque nao foi excluido");
            t.Atualizar();
            Assert.Contains(nota, t.Vm.Notas);
            Assert.True(nota.EhDePagina);
            Assert.Equal("Destaque excluído. A nota continua, agora como nota da página 5.", t.Vm.AvisoInformativoDoPainel);
            var aviso = t.Vista.BlocoDoAvisoInformativo;
            Assert.True(aviso.IsVisible);
            Assert.Equal("Destaque excluído. A nota continua, agora como nota da página 5.", t.Vista.TextoDoAvisoInformativoDoPainel.Text);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(t.Vista.TextoDoAvisoInformativoDoPainel));

            // O aviso se dispensa pelo X.
            var x = Nome<Button>(t, "BotaoDispensarAvisoInformativo");
            Assert.Equal("Dispensar o aviso", Nomeia(x));
            Clicar(x);
            t.Atualizar();
            Assert.Null(t.Vm.AvisoInformativoDoPainel);
            Assert.False(aviso.IsVisible);
        });
    }

    // ---------- PDF sem texto ----------

    [Fact]
    public void PDF_sem_texto_nao_tem_Destaques_mostra_o_aviso_e_a_nota_de_pagina_funciona()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(situacao: SituacaoTexto.SemCamadaDeTexto);
            await t.AbrirLivroAsync(29);

            Assert.True(t.Vm.PdfSemTexto);
            Assert.False(t.Vista.BotaoDaAbaDestaques.IsVisible);
            Assert.Equal("Marcadores 0 · Notas 0", t.Vista.TextoDasAbas);
            var aviso = t.Vista.AvisoDoPdfSemTextoDoPainel;
            Assert.True(aviso.IsVisible);
            Assert.Equal("Este PDF é digitalizado (as páginas são imagens): não dá para destacar trechos. Marcadores e notas de página funcionam.",
                Descendentes<TextBlock>(aviso).Single().Text);

            EscolherAba(t, AbaDoPainel.Notas);
            Assert.Equal("Use “+ Nota nesta página” para anotar a página que você está lendo.", Nome<TextBlock>(t, "ApoioDoVazioDeNotas").Text);
            Clicar(t.Vista.BotaoDaNotaNestaPagina);
            await EsperarAsync(() => t.Vm.NotaEmEdicao is not null, "a nota de pagina nao foi criada em PDF sem texto");
            t.Atualizar();
            var nota = t.Vm.NotaEmEdicao!;
            Assert.True(nota.EhDePagina);
            Assert.Equal(29, nota.Pagina);
            Assert.Empty(t.Vm.DestaquesNoPainel);
            Assert.True(Em<TextBox>(t.Vista.ListaDeNotasDoPainel, nota, "CampoDaNota").IsVisible);
        });
    }

    [Fact]
    public void PDF_com_texto_mostra_a_aba_Destaques_e_nao_mostra_o_aviso()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();

            Assert.False(t.Vm.PdfSemTexto);
            Assert.True(t.Vista.BotaoDaAbaDestaques.IsVisible);
            Assert.False(t.Vista.AvisoDoPdfSemTextoDoPainel.IsVisible);
        });
    }

    // ---------- (3) faixas de erro ----------

    [Fact]
    public void Falha_ao_criar_nota_aparece_na_faixa_PROPRIA_de_anotacao_nao_na_do_marcador_e_o_X_dispensa()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            EscolherAba(t, AbaDoPainel.Notas);
            Assert.False(t.Vista.FaixaDeAvisoDeAnotacao.IsVisible);

            t.Criacao.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
            Clicar(t.Vista.BotaoDaNotaNestaPagina);
            await EsperarAsync(() => t.Vm.AvisoDeAnotacao is not null, "o erro nao chegou ao ViewModel");
            t.Atualizar();

            var faixa = t.Vista.FaixaDeAvisoDeAnotacao;
            Assert.True(faixa.IsVisible);
            Assert.False(t.Vista.AvisoDoMarcador.IsVisible); // a do marcador nao e reaproveitada
            Assert.Equal("Não deu para criar a nota. Nada foi alterado; tente de novo.", Nomeia(t.Vista.TextoDaFaixaDeAnotacao));
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(t.Vista.TextoDaFaixaDeAnotacao));
            var runs = t.Vista.TextoDaFaixaDeAnotacao.Inlines.OfType<System.Windows.Documents.Run>().ToList();
            MesmaCor(Recurso(t, "Marmore"), t.Vista.TextoDaFaixaDeAnotacao.Foreground);
            MesmaCor(Recurso(t, "Tinta2"), runs.Last().Foreground); // a consequencia em tinta2
            Assert.Equal(32, faixa.ActualHeight, 0.5); // 31 + o filete de cima
            Assert.Equal(["Rectangle", "TextBlock", "Button"], Descendentes<FrameworkElement>(faixa).Select(e => e.GetType().Name).Where(n => n is "Rectangle" or "TextBlock" or "Button").Distinct().Order(StringComparer.Ordinal).Select(n => n).OrderBy(n => n == "Rectangle" ? 0 : n == "TextBlock" ? 1 : 2));
            var x = Nome<Button>(t, "BotaoDispensarAvisoDeAnotacao");
            Assert.Equal("Dispensar o aviso", Nomeia(x));

            Clicar(x);
            t.Atualizar();
            Assert.Null(t.Vm.ErroDeAnotacao);
            Assert.Null(t.Vm.AvisoDeAnotacao);
            Assert.False(faixa.IsVisible);
            Assert.Empty(t.Vm.Notas);
        });
    }

    [Fact]
    public void Voltar_com_texto_nao_salvo_nao_sai_nem_no_segundo_e_mostra_a_faixa_de_saida_bloqueada()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(5, "trecho");
            t.Atualizacao.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
            await DigitarAsync(t, nota, "texto que nao salva");

            await t.Vm.VoltarCommand.ExecuteAsync(null);
            t.Atualizar();
            Assert.Equal(0, t.Shell.Estantes);
            Assert.True(t.Vista.FaixaDeAvisoDeAnotacao.IsVisible);
            Assert.Equal("A nota da p. 5 não foi salva. Para sair, copie o texto ou descarte-o.", Nomeia(t.Vista.TextoDaFaixaDeAnotacao));
            Assert.Equal("texto que nao salva", Em<TextBox>(t.Vista.ListaDeNotasDoPainel, nota, "CampoDaNota").Text);

            await t.Vm.VoltarCommand.ExecuteAsync(null);
            Assert.Equal(0, t.Shell.Estantes); // E7-5: insistir nao sai
        });
    }

    [Fact]
    public void Esc_fora_da_pergunta_segue_o_comportamento_atual_e_volta_a_Estante_salvando_a_nota()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(5, "trecho");
            await DigitarAsync(t, nota, "salva ao sair");
            var campo = Em<TextBox>(t.Vista.ListaDeNotasDoPainel, nota, "CampoDaNota");
            await EsperarAsync(() => campo.IsKeyboardFocused, "o campo nao tem o foco");

            Teclar(campo, Key.Escape);
            await EsperarAsync(() => t.Shell.Estantes == 1, "o Esc fora da pergunta deveria voltar (comportamento atual)");
            Assert.Equal(EstadoDoLeitor.Ocioso, t.Vm.Estado);
        });
    }

    // ---------- regioes vivas ----------

    [Fact]
    public void A_regiao_viva_do_painel_e_Polite_e_anuncia_criar_e_excluir_nota()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync(12);
            var bloco = Nome<TextBlock>(t, "AnuncioDoPainelBloco");
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(bloco));
            Assert.Equal(1, bloco.Width);
            Assert.Equal(0, bloco.Opacity); // na arvore da automacao, fora da vista

            var nota = await t.AnotarAsync(12, "trecho");
            Assert.Equal("Nota criada na página 12.", t.Vista.TextoDoAnuncioDoPainel);
            Assert.Equal("Nota criada na página 12.", t.Vm.AnuncioDoPainel);
            await DigitarAsync(t, nota, "x");
            Clicar(Em<Button>(t.Vista.ListaDeNotasDoPainel, nota, "ExcluirANota"));
            t.Atualizar();
            Clicar(Em<Button>(t.Vista.ListaDeNotasDoPainel, nota, "ConfirmarExclusaoDaNota"));
            await EsperarAsync(() => t.Vm.Notas.Count == 0, "a nota nao foi excluida");
            Assert.Equal("Nota da página 12 excluída.", t.Vista.TextoDoAnuncioDoPainel);
        });
    }

    // ---------- (4) teclado ----------

    [Fact]
    public void Ctrl_J_e_um_KeyBinding_da_tela_que_anota_a_selecao_so_com_o_foco_fora_do_viewer()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(comViewerDeMentira: true);
            await t.AbrirLivroAsync(7);

            var binding = Assert.Single(t.Vista.InputBindings.OfType<KeyBinding>(), b => b.Key == Key.J && b.Modifiers == ModifierKeys.Control);
            Assert.Same(t.Vista.AnotarPeloTecladoCommand, binding.Command);

            // Sem selecao: nada.
            t.Vista.AnotarPeloTecladoCommand.Execute(null);
            await Task.Delay(40);
            Assert.Empty(t.Vm.Notas);

            // Com o foco no viewer (o WebView2 de mentira) a tecla e do viewer: um dono por tecla.
            t.Viewer.Selecionou(TelaDeAnotacoes.Selecao(7, "pelo atalho"));
            t.DentroDoViewer!.Focus();
            Assert.True(t.DentroDoViewer.IsKeyboardFocusWithin);
            t.Vista.AnotarPeloTecladoCommand.Execute(null);
            await Task.Delay(40);
            Assert.Empty(t.Vm.Notas);

            // Fora do viewer vale o KeyBinding.
            t.Vista.BotaoDoPainel.Focus();
            t.Vista.AnotarPeloTecladoCommand.Execute(null);
            await EsperarAsync(() => t.Vm.Notas.Count == 1, "o Ctrl+J nao anotou a selecao");
            Assert.Equal("pelo atalho", t.Vm.Notas.Single().Citacao);
            await EsperarAsync(() => Em<TextBox>(t.Vista.ListaDeNotasDoPainel, t.Vm.Notas.Single(), "CampoDaNota").IsKeyboardFocused, "o foco nao foi ao campo");
        });
    }

    [Fact]
    public void A_ordem_do_Tab_no_painel_e_logica_e_o_foco_visivel_e_o_anel_ouro_do_projeto()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var a = await t.AnotarAsync(3, "primeiro", "texto A");
            var b = await t.AnotarAsync(9, "segundo", "texto B");
            EscolherAba(t, AbaDoPainel.Notas);
            var lista = t.Vista.ListaDeNotasDoPainel;

            t.Vista.BotaoDaAbaNotas.Focus();
            var visitados = new List<string>();
            for (var i = 0; i < 6; i++)
            {
                ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                if (Keyboard.FocusedElement is FrameworkElement f)
                {
                    visitados.Add(f.Name + ":" + Nomeia(f));
                }
            }

            Assert.Equal(
                [
                    "BotaoNotaNestaPagina:+ Nota nesta página",
                    "IrParaANota:Nota da página 3",
                    "EditarANota:Editar nota da página 3",
                    "IrParaANota:Nota da página 9",
                    "EditarANota:Editar nota da página 9",
                ],
                visitados.Take(5));
            _ = a;
            _ = b;

            // O foco visivel de todos os botoes do painel e o anel ouro do projeto (FocoOuro).
            foreach (var botao in Descendentes<Button>(t.Vista.PainelDoLeitor).Where(x => x.IsVisible))
            {
                Assert.Same(t.Vista.FindResource("FocoOuro"), botao.FocusVisualStyle);
            }

            Assert.Same(t.Vista.FindResource("FocoOuro"), t.Vista.BotaoDaAbaNotas.FocusVisualStyle);
            _ = lista;
        });
    }

    [Fact]
    public void As_setas_dentro_do_painel_ficam_contidas_nele()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            await t.AnotarAsync(3, "primeiro", "texto A");
            await t.AnotarAsync(9, "segundo", "texto B");
            EscolherAba(t, AbaDoPainel.Notas);
            var lista = t.Vista.ListaDeNotasDoPainel;
            var primeiro = Em<Button>(lista, t.Vm.Notas[0], "IrParaANota");
            primeiro.Focus();

            for (var i = 0; i < 6; i++)
            {
                ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Down));
                Assert.True(t.Vista.PainelDoLeitor.IsKeyboardFocusWithin, "a seta para baixo saiu do painel");
            }

            for (var i = 0; i < 8; i++)
            {
                ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Up));
                Assert.True(t.Vista.PainelDoLeitor.IsKeyboardFocusWithin, "a seta para cima saiu do painel");
            }
        });
    }

    // ---------- viewer -> painel ----------

    [Fact]
    public void O_clique_no_destaque_do_texto_abre_a_secao_Destaques_seleciona_e_foca_o_item()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var d = await t.DestacarAsync(14, "trecho clicado");
            EscolherAba(t, AbaDoPainel.Marcadores);

            t.Viewer.ClicouNoDestaque(d.Id);
            await EsperarAsync(() => t.Vista.AbaAtual == AbaDoPainel.Destaques, "a secao nao abriu");
            t.Atualizar();

            Assert.True(d.Selecionado);
            await EsperarAsync(() => Em<Button>(t.Vista.ListaDeDestaquesDoPainel, d, "IrParaODestaque").IsKeyboardFocused, "o item nao recebeu o foco");
        });
    }

    [Fact]
    public void O_clique_no_pino_abre_a_secao_Notas_com_a_nota_em_edicao_e_o_foco_no_campo()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(14, "com pino", "texto");
            EscolherAba(t, AbaDoPainel.Marcadores);

            t.Viewer.ClicouNoPino(nota.DestaqueId!.Value);
            await EsperarAsync(() => nota.EmEdicao, "o pino nao abriu a nota em edicao");
            await EsperarAsync(() => t.Vista.AbaAtual == AbaDoPainel.Notas, "a secao Notas nao abriu");
            t.Atualizar();

            Assert.True(nota.Selecionada);
            await EsperarAsync(() => Em<TextBox>(t.Vista.ListaDeNotasDoPainel, nota, "CampoDaNota").IsKeyboardFocused, "o campo nao recebeu o foco");
        });
    }

    [Fact]
    public void Na_gaveta_fechada_o_pino_abre_a_gaveta_e_o_F9_ainda_a_fecha()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1100, 768); // abaixo de 1180: gaveta
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(14, "com pino", "texto");
            Assert.True(t.Vista.PainelEmGaveta);
            t.Vista.AlternarPainelCommand.Execute(null); // abriu pela anotacao; fecha
            t.Atualizar();
            Assert.False(t.Vista.PainelAberto);

            t.Viewer.ClicouNoPino(nota.DestaqueId!.Value);
            await EsperarAsync(() => t.Vista.PainelAberto, "o pino nao abriu a gaveta");
            t.Atualizar();

            Assert.True(t.Vista.PainelDoLeitor.IsVisible);
            Assert.Equal(AbaDoPainel.Notas, t.Vista.AbaAtual);
            await EsperarAsync(() => Em<TextBox>(t.Vista.ListaDeNotasDoPainel, nota, "CampoDaNota").IsKeyboardFocused, "o campo nao recebeu o foco");
            t.Vista.AlternarPainelPeloTecladoCommand.Execute(null);
            t.Atualizar();
            Assert.False(t.Vista.PainelAberto);
        });
    }

    [Fact]
    public void Ao_anotar_com_a_gaveta_fechada_ela_abre_na_aba_Notas_com_o_foco_no_campo()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1100, 768);
            await t.AbrirLivroAsync();
            Assert.False(t.Vista.PainelAberto);

            var nota = await t.AnotarAsync(21, "anotado com a gaveta fechada");

            Assert.True(t.Vista.PainelAberto);
            Assert.Equal(AbaDoPainel.Notas, t.Vista.AbaAtual);
            await EsperarAsync(() => Em<TextBox>(t.Vista.ListaDeNotasDoPainel, nota, "CampoDaNota").IsKeyboardFocused, "o campo nao recebeu o foco");
        });
    }

    // ---------- roda do mouse no painel (G6-A2) ----------

    /// <summary>Levanta a roda no painel como o WPF: PreviewMouseWheel com o OriginalSource que o teste escolhe (texto = Run, que nao e Visual).</summary>
    private static MouseWheelEventArgs RolarComARoda(LeitorView vista, DependencyObject origem, int delta)
    {
        var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent, Source = origem };
        vista.PainelDoLeitor.RaiseEvent(args);
        return args;
    }

    [Fact]
    public void Roda_sobre_texto_do_painel_nao_lanca_e_deixa_a_roda_seguir()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(3, "trecho", "corpo");
            EscolherAba(t, AbaDoPainel.Notas);

            // texto solto na linha da nota: o OriginalSource de um mouse sobre texto e o Run (ContentElement), nao um Visual
            var run = new System.Windows.Documents.Run("texto da linha");
            var bloco = new TextBlock();
            bloco.Inlines.Add(run);
            Descendentes<Panel>(Linha(t.Vista.ListaDeNotasDoPainel, nota)).First().Children.Add(bloco);
            t.Atualizar();

            var args = RolarComARoda(t.Vista, run, -120);

            Assert.False(args.Handled, "a roda sobre texto fora de um campo de nota segue para quem rola (nao e engolida)");
        });
    }

    [Fact]
    public void Roda_sobre_campo_de_nota_no_limite_repassa_para_a_lista_do_painel()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            for (var i = 1; i <= 25; i++)
            {
                await t.AnotarAsync(i, "trecho " + i, "corpo da nota " + i);
            }

            EscolherAba(t, AbaDoPainel.Notas);
            var rolagem = t.Vista.RolagemDoPainelDeAnotacoes;
            Assert.True(rolagem.ScrollableHeight > 0, "25 notas deviam passar da altura do painel");
            var primeira = t.Vm.Notas.First();
            t.Viewer.ClicouNoPino(primeira.DestaqueId!.Value); // o pino abre a nota em edicao (so a nota em edicao tem o campo visivel)
            await EsperarAsync(() => primeira.EmEdicao, "o pino nao abriu a nota");
            await EsperarAsync(() => Em<TextBox>(t.Vista.ListaDeNotasDoPainel, primeira, "CampoDaNota").IsKeyboardFocused, "o campo nao recebeu o foco");
            rolagem.ScrollToVerticalOffset(0);
            t.Atualizar();
            var campo = Em<TextBox>(t.Vista.ListaDeNotasDoPainel, primeira, "CampoDaNota");
            Assert.True(campo.IsVisible, "o campo da nota em edicao devia estar visivel");
            Assert.NotNull(campo.Template.FindName("PART_ContentHost", campo));

            var args = RolarComARoda(t.Vista, campo, -120);

            Assert.True(args.Handled);
            t.Atualizar(); // ScrollToVerticalOffset so vale depois do layout
            Assert.True(rolagem.VerticalOffset > 0, "o campo sem o que rolar devia passar a roda para a lista");
        });
    }

    // ---------- (5) estados visuais ----------

    [Fact]
    public void Muitas_notas_rolam_e_o_pino_leva_a_nota_distante_para_dentro_da_vista()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            for (var i = 1; i <= 25; i++)
            {
                await t.AnotarAsync(i, "trecho " + i, "corpo da nota " + i);
            }

            EscolherAba(t, AbaDoPainel.Notas);
            var rolagem = t.Vista.RolagemDoPainelDeAnotacoes;
            Assert.True(rolagem.ScrollableHeight > 0, "25 notas deviam passar da altura do painel");
            rolagem.ScrollToVerticalOffset(0);
            t.Atualizar();

            var ultima = t.Vm.Notas.Last();
            t.Viewer.ClicouNoPino(ultima.DestaqueId!.Value);
            await EsperarAsync(() => ultima.EmEdicao, "o pino nao abriu a ultima nota");
            await EsperarAsync(() => rolagem.VerticalOffset > 0, "o painel nao rolou ate a nota");
            await EsperarAsync(() => Em<TextBox>(t.Vista.ListaDeNotasDoPainel, ultima, "CampoDaNota").IsKeyboardFocused, "o campo nao recebeu o foco");
            t.Atualizar();

            var campo = Em<TextBox>(t.Vista.ListaDeNotasDoPainel, ultima, "CampoDaNota");
            var topo = campo.TransformToAncestor(rolagem).Transform(new Point(0, 0)).Y;
            Assert.True(topo >= -0.5 && topo + campo.ActualHeight <= rolagem.ViewportHeight + 0.5, "o campo ficou fora da vista");
        });
    }

    [Fact]
    public void Nota_selecionada_ganha_o_filete_marmore_e_o_rotulo_em_marmore()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var a = await t.AnotarAsync(3, "primeiro", "A");
            var b = await t.AnotarAsync(9, "segundo", "B");
            EscolherAba(t, AbaDoPainel.Notas);
            var lista = t.Vista.ListaDeNotasDoPainel;

            await t.Vm.IrParaNotaCommand.ExecuteAsync(a);
            t.Atualizar();

            MesmaCor(Recurso(t, "Marmore"), Em<Rectangle>(lista, a, "BarraDeSelecao").Fill);
            MesmaCor(Brushes.Transparent, Em<Rectangle>(lista, b, "BarraDeSelecao").Fill);
            Assert.Equal("Selecionada", AutomationProperties.GetItemStatus(Em<FrameworkElement>(lista, a, "Raiz")));
            MesmaCor(Recurso(t, "Marmore"), Descendentes<TextoEspacado>(Linha(lista, a)).First().Foreground);
            MesmaCor(Recurso(t, "Tinta3"), Descendentes<TextoEspacado>(Linha(lista, b)).First().Foreground);
        });
    }

    [Fact]
    public void Texto_longo_vira_elipse_com_dica_so_quando_truncado()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var longa = string.Join(' ', Enumerable.Repeat("a virtude não pede plateia, basta-lhe o trabalho feito sem alarde", 12));
            var curta = "trecho curto";
            var dLonga = await t.DestacarAsync(3, longa);
            var dCurta = await t.DestacarAsync(8, curta);
            EscolherAba(t, AbaDoPainel.Destaques);
            var lista = t.Vista.ListaDeDestaquesDoPainel;

            var blocoLongo = Em<TextBlock>(lista, dLonga, "CitacaoDoDestaque");
            var blocoCurto = Em<TextBlock>(lista, dCurta, "CitacaoDoDestaque");
            Assert.Equal(TextTrimming.CharacterEllipsis, blocoLongo.TextTrimming);
            Assert.True(blocoLongo.ActualHeight <= 54.5, "a citacao passou de 3 linhas");
            Assert.Equal(longa, blocoLongo.ToolTip); // truncado: o texto inteiro na dica
            Assert.Null(blocoCurto.ToolTip); // cabe: sem dica
            Assert.True(TooltipSeTruncado.EstaTruncado(blocoLongo));
            Assert.False(TooltipSeTruncado.EstaTruncado(blocoCurto));

            // Nota: o corpo resumido em 3 linhas; 5 linhas truncam, 2 nao.
            var notaLonga = await t.AnotarAsync(20, "c1", "linha 1\nlinha 2\nlinha 3\nlinha 4\nlinha 5");
            var notaCurta = await t.AnotarAsync(30, "c2", "linha 1\nlinha 2");
            EscolherAba(t, AbaDoPainel.Notas);
            var lNotas = t.Vista.ListaDeNotasDoPainel;
            Assert.Equal("linha 1\nlinha 2\nlinha 3\nlinha 4\nlinha 5", Em<TextBlock>(lNotas, notaLonga, "ResumoDoCorpo").ToolTip);
            Assert.Null(Em<TextBlock>(lNotas, notaCurta, "ResumoDoCorpo").ToolTip);
            Assert.True(Em<TextBlock>(lNotas, notaLonga, "ResumoDoCorpo").ActualHeight <= 54.5);
        });
    }

    [Fact]
    public void Nota_sem_texto_diz_Nota_sem_texto_e_nota_de_destaque_mostra_a_citacao()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes();
            await t.AbrirLivroAsync();
            var vazia = await t.AnotarAsync(3, "citado", "x");
            await t.Vm.EditarNotaCommand.ExecuteAsync(vazia);
            vazia.Corpo = "";
            await t.Vm.ConcluirEdicaoCommand.ExecuteAsync(null); // tinha texto: continua, vazia
            EscolherAba(t, AbaDoPainel.Notas);
            var lista = t.Vista.ListaDeNotasDoPainel;

            Assert.True(Em<TextBlock>(lista, vazia, "SemTexto").IsVisible);
            Assert.Equal("Nota sem texto", Em<TextBlock>(lista, vazia, "SemTexto").Text);
            Assert.False(Em<TextBlock>(lista, vazia, "ResumoDoCorpo").IsVisible);
            Assert.Equal("citado", Em<TextBlock>(lista, vazia, "CitacaoDaNota").Text);
            Assert.True(Em<FrameworkElement>(lista, vazia, "CitacaoDaNotaBorda").IsVisible);
            Assert.False(Em<TextBlock>(lista, vazia, "RotuloDeNotaDePagina").IsVisible);
        });
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    public void O_rodape_da_nota_em_edicao_e_desenhado_inteiro_em_100_125_e_150_por_cento(double dpi)
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1180, 768); // largura minima da coluna fixa
            await t.AbrirLivroAsync();
            var nota = await t.AnotarAsync(5, "Como é fácil afastar e apagar toda impressão incômoda");
            await DigitarAsync(t, nota, string.Join(' ', Enumerable.Repeat("texto longo da nota", 40)));
            t.Atualizar();
            var lista = t.Vista.ListaDeNotasDoPainel;
            var rodape = Em<Grid>(lista, nota, "RodapeDaNota");
            var painel = t.Vista.PainelDoLeitor;
            var rolagem = t.Vista.RolagemDoPainelDeAnotacoes;
            Em<Button>(lista, nota, "BotaoPronto").BringIntoView();
            t.Atualizar();

            foreach (var nome in new[] { "ExcluirANota", "EstadoDaNota", "BotaoPronto" })
            {
                var e = Em<FrameworkElement>(lista, nota, nome);
                var caixa = e.TransformToAncestor(rolagem).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
                Assert.True(caixa.Left >= -0.5 && caixa.Right <= rolagem.ViewportWidth + 0.5 && caixa.Top >= -0.5 && caixa.Bottom <= rolagem.ViewportHeight + 0.5,
                    $"{nome} cortado a {dpi} dpi: {caixa} em {rolagem.ViewportWidth}x{rolagem.ViewportHeight}");
            }

            var escala = dpi / 96.0;
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(t.Vista.ActualWidth * escala), (int)Math.Ceiling(t.Vista.ActualHeight * escala), dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(t.Vista);

            int CoresDistintas(FrameworkElement e)
            {
                var r = e.TransformToAncestor(t.Vista).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
                var x = (int)Math.Floor(r.X * escala);
                var y = (int)Math.Floor(r.Y * escala);
                var w = Math.Max(1, (int)Math.Ceiling(r.Width * escala));
                var h = Math.Max(1, (int)Math.Ceiling(r.Height * escala));
                Assert.True(x >= 0 && y >= 0 && x + w <= bitmap.PixelWidth && y + h <= bitmap.PixelHeight, "fora do desenho");
                var pixels = new byte[w * h * 4];
                bitmap.CopyPixels(new Int32Rect(x, y, w, h), pixels, w * 4, 0);
                return Enumerable.Range(0, w * h).Select(i => BitConverter.ToInt32(pixels, i * 4)).Distinct().Count();
            }

            Assert.True(CoresDistintas(Em<Button>(lista, nota, "BotaoPronto")) > 4, "o Pronto nao foi desenhado");
            Assert.True(CoresDistintas(Em<Button>(lista, nota, "ExcluirANota")) > 4, "o Excluir nota nao foi desenhado");
            Assert.True(CoresDistintas(Em<TextBlock>(lista, nota, "EstadoDaNota")) > 2, "o estado nao foi desenhado");
            _ = rodape;
            _ = painel;
        });
    }

    [Fact]
    public void O_painel_nao_usa_cor_literal_fora_do_tema_nem_Brushes_no_codigo()
    {
        var pasta = LocalizarPastaDoDesktop();
        var hex = new System.Text.RegularExpressions.Regex("#[0-9A-Fa-f]{6,8}\\b");
        // XAML de tela: so as duas cores que ja existiam antes do E4-3 (texto base e pagina-esqueleto do design). Nada novo.
        var literaisDaTela = hex.Matches(File.ReadAllText(Path.Combine(pasta, "Views", "LeitorView.xaml"))).Select(m => m.Value.ToUpperInvariant()).Distinct().Order().ToList();
        Assert.Equal(["#1A2438", "#EDE6D6"], literaisDaTela);
        foreach (var arquivo in new[] { Path.Combine("Views", "LeitorView.Anotacoes.cs"), Path.Combine("Controles", "TooltipSeTruncado.cs"), Path.Combine("Controles", "EstadoDaLinha.cs"), Path.Combine("Leitor", "TextosDoPainelDeAnotacoes.cs") })
        {
            var texto = File.ReadAllText(Path.Combine(pasta, arquivo));
            Assert.DoesNotMatch(hex, texto);
            Assert.DoesNotContain("Brushes.", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("Color.From", texto, StringComparison.Ordinal);
        }

        // O dicionario novo so tem cor do tema (recursos); a unica literal e o azul da selecao de texto do campo (como no CampoDeTexto).
        var anotacoes = File.ReadAllText(Path.Combine(pasta, "Tema", "Anotacoes.xaml"));
        Assert.Equal(["#593B6FD8"], hex.Matches(anotacoes).Select(m => m.Value).Distinct());
    }

    private static string LocalizarPastaDoDesktop()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidato = Path.Combine(dir.FullName, "src", "Alexandria.Desktop");
            if (Directory.Exists(candidato))
            {
                return candidato;
            }
        }

        throw new DirectoryNotFoundException("src\\Alexandria.Desktop nao encontrado");
    }
}
