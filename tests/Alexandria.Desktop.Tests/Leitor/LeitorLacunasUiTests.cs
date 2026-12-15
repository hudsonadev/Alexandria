using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Rectangle = System.Windows.Shapes.Rectangle;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Janelas;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Views;
using static Alexandria.Desktop.Tests.Leitor.AjudaDeUi;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// Lacunas do E7-5 na tela real (DEC-049): faixa de arquivo alterado, desfazer de destaque, nota que nao salva (rodape, confirmacao, saida bloqueada) e a janela de fechar o
/// app. WPF real em STA fora da tela via <see cref="JanelasDeTeste"/>, sem WebView2, sem mouse nem teclado reais, sem area de transferencia real. Um teste por estado visual,
/// com os textos exatos do desenho.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class LeitorLacunasUiTests
{
    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    private static T Em<T>(ItemsControl lista, object item, string nome) where T : FrameworkElement
    {
        Bombear(lista.Dispatcher);
        lista.UpdateLayout();
        return Nomeado<T>(Linha(lista, item), nome);
    }

    private static string Nomeia(DependencyObject o) => AutomationProperties.GetName(o);

    private static Brush Recurso(TelaDeAnotacoes t, string chave) => (Brush)t.Vista.FindResource(chave);

    private static void MesmaCor(Brush esperado, Brush? real) => Assert.Equal(((SolidColorBrush)esperado).Color, ((SolidColorBrush?)real)?.Color);

    private static void EscolherAba(TelaDeAnotacoes t, AbaDoPainel aba)
    {
        var botao = aba switch { AbaDoPainel.Destaques => t.Vista.BotaoDaAbaDestaques, AbaDoPainel.Notas => t.Vista.BotaoDaAbaNotas, _ => t.Vista.BotaoDaAbaMarcadores };
        ((ISelectionItemProvider)new RadioButtonAutomationPeer(botao).GetPattern(PatternInterface.SelectionItem)!).Select();
        t.Atualizar();
    }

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

    private static string Textos(DependencyObject raiz) => string.Join(" | ", Descendentes<TextBlock>(raiz).Where(x => x.IsVisible).Select(x => x.Text));

    private static async Task<TelaDeAnotacoes> ComFaixaAsync(double largura = 1280)
    {
        var t = new TelaDeAnotacoes(largura, 768, comViewerDeMentira: true);
        t.Conferencia.Responder(ArquivoAlterado.Sim);
        await t.AbrirLivroAsync();
        await t.Vm.ConferenciaDoArquivo;
        t.Atualizar();
        return t;
    }

    /// <summary>Uma nota com texto que nao salva, no estado "Nao salvo" (o gravador ainda tenta sozinho).</summary>
    private static async Task<NotaDoPainel> NotaNaoSalvaAsync(TelaDeAnotacoes t)
    {
        var nota = await t.AnotarAsync(5, "trecho");
        EscolherAba(t, AbaDoPainel.Notas);
        t.Atualizacao.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
        Em<TextBox>(t.Vista.ListaDeNotasDoPainel, nota, "CampoDaNota").Text = "Treinar isso antes de responder e-mail difícil.";
        t.Relogio.Avancar(TimeSpan.FromMilliseconds(600));
        await EsperarAsync(() => nota.Estado == EstadoDeGravacaoDaNota.NaoSalvo, "o estado nao virou Nao salvo");
        t.Atualizar();
        return nota;
    }

    // ================= ARQUIVO ALTERADO =================

    [Fact]
    public void Faixa_de_arquivo_alterado_mostra_as_duas_linhas_as_acoes_e_os_nomes_do_desenho_acima_da_regua()
    {
        Sta(async () =>
        {
            using var t = await ComFaixaAsync();
            var faixa = t.Vista.FaixaDeArquivo;

            Assert.True(faixa.IsVisible);
            Assert.Equal(
                "Este PDF mudou desde que entrou na biblioteca. | Os marcadores, destaques e notas continuam salvos, mas podem não cair mais no lugar certo da página.",
                string.Join(" | ", Descendentes<TextBlock>(faixa).Where(x => x.Parent is StackPanel { Name: "TextoDaFaixaDeArquivo" }).Select(x => x.Text)));
            Assert.Equal("Este PDF mudou desde que entrou na biblioteca. Os marcadores, destaques e notas continuam salvos, mas podem não cair mais no lugar certo da página.", Nomeia(faixa));
            Assert.Equal("Polite", AutomationProperties.GetLiveSetting(faixa).ToString());
            MesmaCor(Recurso(t, "Terracota"), Descendentes<Rectangle>(faixa).First().Fill);
            MesmaCor(Recurso(t, "Pedra"), faixa.Background);

            Assert.Equal("Restaurar de um backup…", t.Vista.BotaoRestaurarDeUmBackup.Content);
            Assert.Equal("Restaurar de um backup…", Nomeia(t.Vista.BotaoRestaurarDeUmBackup));
            Assert.Equal("Troca a biblioteca inteira pela de um backup. Antes de trocar, mostra o que muda.", AutomationProperties.GetHelpText(t.Vista.BotaoRestaurarDeUmBackup));
            Assert.Equal("Troca a biblioteca inteira pela de um backup. Antes de trocar, mostra o que muda.", t.Vista.BotaoRestaurarDeUmBackup.ToolTip);
            Assert.Equal("Abrir a pasta do livro", t.Vista.BotaoAbrirAPastaDaFaixa.Content);
            Assert.Equal("Dispensar o aviso", Nomeia(t.Vista.BotaoDispensarDaFaixa));
            Assert.Equal("Dispensar o aviso (ele volta se o PDF mudar de novo)", t.Vista.BotaoDispensarDaFaixa.ToolTip);

            // Acima da regua, abaixo da pagina (nunca sobre o viewer: ocupa a sua propria linha).
            Assert.True(Grid.GetRow(faixa) < Grid.GetRow(t.Vista.ReguaDoLeitor));
            Assert.Equal("Este PDF mudou desde que entrou na biblioteca. Os marcadores, destaques e notas continuam salvos, mas podem não cair mais no lugar certo da página.", t.Vista.TextoDoAnuncioDeArquivo);
        });
    }

    [Fact]
    public void Faixa_de_arquivo_alterado_fica_escondida_se_o_aviso_ja_foi_dispensado_para_esta_versao()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1280, 768, comViewerDeMentira: true);
            t.Conferencia.Responder(ArquivoAlterado.Sim, dispensado: true);
            await t.AbrirLivroAsync();
            await t.Vm.ConferenciaDoArquivo;
            t.Atualizar();

            Assert.False(t.Vista.FaixaDeArquivo.IsVisible);
        });
    }

    [Fact]
    public void Abaixo_de_760_px_as_acoes_descem_para_a_segunda_linha_e_voltam_quando_alarga()
    {
        Sta(async () =>
        {
            using var t = await ComFaixaAsync(1280);
            Assert.False(t.Vista.AcoesDaFaixaDeArquivoEmbaixo);

            t.Vista.Width = 700;
            t.Atualizar();
            Assert.True(t.Vista.AcoesDaFaixaDeArquivoEmbaixo);
            var acoes = (FrameworkElement)t.Vista.BotaoRestaurarDeUmBackup.Parent;
            Assert.Equal(1, Grid.GetRow(acoes));

            t.Vista.Width = 1024;
            t.Atualizar();
            Assert.False(t.Vista.AcoesDaFaixaDeArquivoEmbaixo);
            Assert.Equal(0, Grid.GetRow(acoes));
        });
    }

    [Fact]
    public void X_da_faixa_dispensa_grava_a_versao_e_o_foco_vai_para_a_pagina()
    {
        Sta(async () =>
        {
            using var t = await ComFaixaAsync();
            t.Vista.BotaoDispensarDaFaixa.Focus();

            Clicar(t.Vista.BotaoDispensarDaFaixa);
            await EsperarAsync(() => !t.Vista.FaixaDeArquivo.IsVisible, "a faixa nao sumiu");
            await EsperarAsync(() => t.DentroDoViewer!.IsKeyboardFocused, "o foco nao foi para a pagina");

            var chamada = Assert.Single(t.Dispensa.Chamadas);
            Assert.Equal(t.Livro.Id, chamada.Livro);
        });
    }

    [Fact]
    public void F6_inclui_a_faixa_entre_a_pagina_e_a_regua_e_sem_faixa_ela_e_pulada()
    {
        Sta(async () =>
        {
            using var t = await ComFaixaAsync();
            t.DentroDoViewer!.Focus();

            t.Viewer.Atalho("F6");
            await EsperarAsync(() => t.Vista.FaixaDeArquivo.IsKeyboardFocusWithin, "F6 da pagina deveria ir a faixa");

            t.Vm.AvisoDeArquivoAlterado = null;
            t.Atualizar();
            t.DentroDoViewer.Focus();
            t.Viewer.Atalho("F6");
            await Task.Delay(60);
            Assert.False(t.Vista.FaixaDeArquivo.IsKeyboardFocusWithin);
        });
    }

    // ================= DESFAZER DE DESTAQUE =================

    [Fact]
    public void Excluir_destaque_pelo_teclado_troca_a_linha_por_Destaque_excluido_Desfazer_com_o_foco_em_Desfazer()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1280, 768, comViewerDeMentira: true);
            await t.AbrirLivroAsync();
            var destaque = await t.DestacarAsync(5);
            EscolherAba(t, AbaDoPainel.Destaques);
            var lista = t.Vista.ListaDeDestaquesDoPainel;
            Em<Button>(lista, destaque, "ExcluirODestaque").Focus();

            Clicar(Em<Button>(lista, destaque, "ExcluirODestaque"));
            t.Atualizar();

            var desfazer = Em<Button>(lista, destaque, "BotaoDesfazerODestaque");
            Assert.True(Em<Grid>(lista, destaque, "LinhaDeDesfazerDoDestaque").IsVisible);
            Assert.False(Em<Grid>(lista, destaque, "LinhaDoDestaque").IsVisible);
            Assert.Equal("Destaque excluído", Textos(Em<Grid>(lista, destaque, "LinhaDeDesfazerDoDestaque")).Split(" | ")[0]);
            Assert.Equal("Desfazer", desfazer.Content);
            Assert.Equal("Desfazer a exclusão do destaque da página 5", Nomeia(desfazer));
            await EsperarAsync(() => desfazer.IsKeyboardFocused, "o foco nao foi para Desfazer");
            Assert.Equal("Destaque da página 5 excluído.", t.Vista.TextoDoAnuncioDoPainel);

            Clicar(desfazer);
            await EsperarAsync(() => !destaque.ExclusaoRecente, "o desfazer nao voltou o destaque");
            t.Atualizar();
            Assert.True(Em<Grid>(lista, destaque, "LinhaDoDestaque").IsVisible);
            await EsperarAsync(() => Em<Button>(lista, destaque, "IrParaODestaque").IsKeyboardFocused, "o foco nao voltou ao destaque");
            Assert.Equal("Destaque da página 5 de volta.", t.Vista.TextoDoAnuncioDoPainel);
        });
    }

    [Fact]
    public void Quando_a_linha_de_desfazer_acaba_com_o_foco_nela_o_foco_vai_ao_proximo_item_senao_ao_anterior_senao_a_aba()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1280, 768, comViewerDeMentira: true);
            await t.AbrirLivroAsync();
            var primeiro = await t.DestacarAsync(5, "um");
            var segundo = await t.DestacarAsync(8, "dois");
            EscolherAba(t, AbaDoPainel.Destaques);
            var lista = t.Vista.ListaDeDestaquesDoPainel;

            Em<Button>(lista, primeiro, "ExcluirODestaque").Focus();
            Clicar(Em<Button>(lista, primeiro, "ExcluirODestaque"));
            await EsperarAsync(() => Em<Button>(lista, primeiro, "BotaoDesfazerODestaque").IsKeyboardFocused, "o foco nao foi para Desfazer");
            // Com o foco em Desfazer o tempo esta PAUSADO (WCAG 2.2.1): a linha so some por outra via (fechar o painel, dispensar). O foco nao pode se perder.
            t.Relogio.Avancar(TimeSpan.FromSeconds(30));
            Assert.True(primeiro.ExclusaoRecente);
            t.Vm.DispensarDesfazeres();
            await EsperarAsync(() => Em<Button>(lista, segundo, "IrParaODestaque").IsKeyboardFocused, "o foco nao foi para o proximo item");

            Em<Button>(lista, segundo, "ExcluirODestaque").Focus();
            Clicar(Em<Button>(lista, segundo, "ExcluirODestaque"));
            await EsperarAsync(() => Em<Button>(lista, segundo, "BotaoDesfazerODestaque").IsKeyboardFocused, "o foco nao foi para Desfazer (2)");
            t.Vm.DispensarDesfazeres();
            await EsperarAsync(() => t.Vista.BotaoDaAbaDestaques.IsKeyboardFocused, "sem itens, o foco deveria ir ao cabecalho do painel (a aba)");
        });
    }

    [Fact]
    public void Falha_ao_desfazer_mostra_a_faixa_com_os_textos_do_desenho_e_a_linha_continua()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1280, 768, comViewerDeMentira: true);
            await t.AbrirLivroAsync();
            var destaque = await t.DestacarAsync(5);
            EscolherAba(t, AbaDoPainel.Destaques);
            await t.Vm.ExcluirDestaqueDoPainelCommand.ExecuteAsync(destaque);
            t.Atualizar();
            t.Desfazer.Falha = true;

            Clicar(Em<Button>(t.Vista.ListaDeDestaquesDoPainel, destaque, "BotaoDesfazerODestaque"));
            await EsperarAsync(() => t.Vm.AvisoDeAnotacao is not null, "a faixa nao apareceu");
            t.Atualizar();

            Assert.True(t.Vista.FaixaDeAvisoDeAnotacao.IsVisible);
            Assert.Equal("Não deu para desfazer. O destaque da p. 5 continua excluído.", Nomeia(t.Vista.TextoDaFaixaDeAnotacao));
            Assert.True(destaque.ExclusaoRecente);
        });
    }

    // ================= NOTA NAO SALVA =================

    [Fact]
    public void Nao_salvo_troca_o_rodape_Pronto_some_Descartar_entra_e_o_apoio_tem_os_botoes_do_desenho()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1280, 768, comViewerDeMentira: true);
            await t.AbrirLivroAsync();
            var nota = await NotaNaoSalvaAsync(t);
            var lista = t.Vista.ListaDeNotasDoPainel;

            Assert.False(Em<Button>(lista, nota, "ExcluirANota").IsVisible);
            var descartar = Em<Button>(lista, nota, "DescartarOTexto");
            Assert.True(descartar.IsVisible);
            Assert.Equal("Descartar…", descartar.Content);
            Assert.Equal("Descartar o texto não salvo da nota da página 5", Nomeia(descartar));
            Assert.False(Em<Button>(lista, nota, "BotaoPronto").IsVisible);
            Assert.Equal("Não salvo", Em<TextBlock>(lista, nota, "EstadoDaNota").Text);
            Assert.Equal("O texto continua aqui. O ALEXANDRIA tenta salvar de novo a cada 5 segundos.", Em<TextBlock>(lista, nota, "ApoioDoNaoSalvo").Text);
            Assert.Equal("Tentar de novo", Em<Button>(lista, nota, "TentarDeNovo").Content);
            Assert.Equal("Tentar salvar a nota de novo", Nomeia(Em<Button>(lista, nota, "TentarDeNovo")));
            var copiar = Em<Button>(lista, nota, "CopiarOTextoDaNota");
            Assert.Equal("Copiar o texto", copiar.Content);
            Assert.Equal("Copiar o texto da nota", Nomeia(copiar));
            Assert.False(t.Vista.FaixaDeAvisoDeAnotacao.IsVisible); // falhar ao salvar nao abre faixa
            MesmaCor(Recurso(t, "Terracota"), Em<TextBlock>(lista, nota, "EstadoDaNota").Foreground);
            Assert.Equal("Não salvo. O texto continua aqui. O ALEXANDRIA tenta salvar de novo a cada 5 segundos.", t.Vista.TextoDoAnuncioUrgenteDaNota);
        });
    }

    [Fact]
    public void Depois_das_tentativas_o_apoio_diz_que_parou_de_tentar_sozinho()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1280, 768, comViewerDeMentira: true);
            await t.AbrirLivroAsync();
            var nota = await NotaNaoSalvaAsync(t);

            for (var i = 0; i < 10 && nota.VaiTentarDeNovo; i++)
            {
                t.Relogio.Avancar(TimeSpan.FromSeconds(5));
                await Task.Delay(40);
            }

            await EsperarAsync(() => !nota.VaiTentarDeNovo, "o gravador nao parou");
            t.Atualizar();
            Assert.Equal("O ALEXANDRIA parou de tentar sozinho. O texto continua aqui: tente de novo ou copie-o.", Em<TextBlock>(t.Vista.ListaDeNotasDoPainel, nota, "ApoioDoNaoSalvo").Text);
        });
    }

    [Fact]
    public void Ordem_do_Tab_no_estado_Nao_salvo_e_campo_Descartar_Tentar_de_novo_Copiar_o_texto()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1280, 768, comViewerDeMentira: true);
            await t.AbrirLivroAsync();
            var nota = await NotaNaoSalvaAsync(t);
            var lista = t.Vista.ListaDeNotasDoPainel;
            var campo = Em<TextBox>(lista, nota, "CampoDaNota");
            campo.Focus();
            Keyboard.Focus(campo);

            var ordem = new List<string>();
            DependencyObject atual = campo;
            for (var i = 0; i < 3; i++)
            {
                ((FrameworkElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                ordem.Add(((FrameworkElement)Keyboard.FocusedElement).Name);
                atual = (DependencyObject)Keyboard.FocusedElement;
            }

            Assert.Equal(["DescartarOTexto", "TentarDeNovo", "CopiarOTextoDaNota"], ordem);
            Assert.NotNull(atual);
        });
    }

    [Fact]
    public void Copiar_o_texto_vira_Copiado_por_2_s_troca_o_apoio_e_a_falha_aparece_em_terracota()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1280, 768, comViewerDeMentira: true);
            await t.AbrirLivroAsync();
            var nota = await NotaNaoSalvaAsync(t);
            var lista = t.Vista.ListaDeNotasDoPainel;
            var copiar = Em<Button>(lista, nota, "CopiarOTextoDaNota");

            Clicar(copiar);
            t.Atualizar();
            Assert.Equal(["Treinar isso antes de responder e-mail difícil."], t.Area.Textos);
            Assert.Equal("✓ Copiado", copiar.Content);
            Assert.Equal("O texto foi copiado. Cole-o em outro lugar antes de copiar outra coisa.", Em<TextBlock>(lista, nota, "ApoioDoNaoSalvo").Text);
            t.Relogio.Avancar(TimeSpan.FromSeconds(2.1));
            t.Atualizar();
            Assert.Equal("Copiar o texto", copiar.Content);

            t.Area.Recusa = true;
            nota.Corpo += " Mais."; // mudou o texto: a copia anterior ja nao vale (e o gravador volta a tentar)
            t.Relogio.Avancar(TimeSpan.FromMilliseconds(600));
            await EsperarAsync(() => nota.Estado == EstadoDeGravacaoDaNota.NaoSalvo, "nao voltou a Nao salvo");
            t.Atualizar();
            Clicar(copiar);
            t.Atualizar();
            var falha = Em<TextBlock>(lista, nota, "FalhaAoCopiar");
            Assert.True(falha.IsVisible);
            Assert.Equal("Não deu para copiar. Tente de novo.", falha.Text);
            MesmaCor(Recurso(t, "Terracota"), falha.Foreground);
        });
    }

    [Fact]
    public void Descartar_abre_a_confirmacao_na_linha_com_foco_em_Manter_Esc_mantem_e_Descartar_leva_o_foco_ao_Pronto()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1280, 768, comViewerDeMentira: true);
            await t.AbrirLivroAsync();
            var nota = await NotaNaoSalvaAsync(t);
            var lista = t.Vista.ListaDeNotasDoPainel;
            Em<Button>(lista, nota, "DescartarOTexto").Focus();

            Clicar(Em<Button>(lista, nota, "DescartarOTexto"));
            t.Atualizar();

            var confirmacao = Em<Grid>(lista, nota, "ConfirmacaoDoDescarte");
            Assert.True(confirmacao.IsVisible);
            Assert.Equal("Descartar o texto que não foi salvo?", Nomeia(confirmacao));
            Assert.Equal("A nota fica sem texto.", Em<TextBlock>(lista, nota, "ExplicacaoDoDescarte").Text);
            Assert.False(Em<Grid>(lista, nota, "RodapeDaNota").IsVisible);
            Assert.False(Em<StackPanel>(lista, nota, "BlocoNaoSalvo").IsVisible);
            Assert.Equal("Descartar", Em<Button>(lista, nota, "ConfirmarDescarteDaNota").Content);
            var manter = Em<Button>(lista, nota, "ManterOTextoDaNota");
            Assert.Equal("Manter", manter.Content);
            Assert.Equal("Manter o texto", Nomeia(manter));
            await EsperarAsync(() => manter.IsKeyboardFocused, "o foco nao foi para Manter");

            Teclar(manter, Key.Escape);
            t.Atualizar();
            Assert.False(nota.PedindoDescarte);
            Assert.Equal(EstadoDoLeitor.Lendo, t.Vm.Estado);
            await EsperarAsync(() => Em<Button>(lista, nota, "DescartarOTexto").IsKeyboardFocused, "o foco nao voltou a Descartar…");

            Clicar(Em<Button>(lista, nota, "DescartarOTexto"));
            t.Atualizar();
            Clicar(Em<Button>(lista, nota, "ConfirmarDescarteDaNota"));
            await EsperarAsync(() => nota.Estado == EstadoDeGravacaoDaNota.Salvo, "o descarte nao voltou a Salvo");
            t.Atualizar();
            Assert.Equal("", nota.Corpo);
            Assert.Equal("Texto não salvo da nota da página 5 descartado.", t.Vista.TextoDoAnuncioDoPainel);
            await EsperarAsync(() => Em<Button>(lista, nota, "BotaoPronto").IsKeyboardFocused, "o foco nao foi para Pronto");
        });
    }

    [Fact]
    public void Voltar_bloqueado_mostra_a_faixa_com_os_dois_textos_leva_o_foco_a_Copiar_e_depois_de_copiar_diz_que_da_para_sair()
    {
        Sta(async () =>
        {
            using var t = new TelaDeAnotacoes(1280, 768, comViewerDeMentira: true);
            await t.AbrirLivroAsync();
            var nota = await NotaNaoSalvaAsync(t);

            await t.Vm.VoltarCommand.ExecuteAsync(null);
            t.Atualizar();

            Assert.Equal(0, t.Shell.Estantes);
            Assert.True(t.Vista.FaixaDeAvisoDeAnotacao.IsVisible);
            Assert.Equal("A nota da p. 5 não foi salva. Para sair, copie o texto ou descarte-o.", Nomeia(t.Vista.TextoDaFaixaDeAnotacao));
            Assert.Equal("Assertive", AutomationProperties.GetLiveSetting(t.Vista.TextoDaFaixaDeAnotacao).ToString());
            var copiar = Em<Button>(t.Vista.ListaDeNotasDoPainel, nota, "CopiarOTextoDaNota");
            await EsperarAsync(() => copiar.IsKeyboardFocused, "o foco nao foi para Copiar o texto");

            Clicar(copiar);
            t.Atualizar();
            Assert.Equal("A nota da p. 5 não foi salva. O texto foi copiado; agora dá para sair.", Nomeia(t.Vista.TextoDaFaixaDeAnotacao));
            await t.Vm.VoltarCommand.ExecuteAsync(null);
            Assert.Equal(1, t.Shell.Estantes);
        });
    }

    // ================= JANELA DE FECHAR O APP =================

    [Fact]
    public void Janela_de_fechar_com_nota_nao_salva_tem_os_textos_os_tres_botoes_e_o_foco_em_Voltar_a_nota()
    {
        Sta(async () =>
        {
            var janela = new JanelaDeNotaNaoSalva(new JanelaDeNotaNaoSalvaViewModel(12, "Meditações", () => true)) { Left = -20000, Top = 0, ShowInTaskbar = false };
            JanelasDeTeste.Mostrar(janela);
            try
            {
                Bombear(janela.Dispatcher);
                janela.UpdateLayout();

                Assert.Equal(480, janela.Width);
                Assert.True(janela.MostrarMarca);
                Assert.Equal("A nota da p. 12 não foi salva", Nomeia(janela));
                Assert.Equal(
                    "A nota da p. 12 não foi salva | O texto dela, em “Meditações”, ainda não está gravado na biblioteca. | Se fechar agora, esse texto se perde.",
                    string.Join(" | ", Descendentes<TextBlock>(janela).Where(x => x.IsVisible && x.Name is "TituloDaJanela" or "CorpoDaJanela" or "AvisoDaJanela").Select(x => x.Text)));
                Assert.Equal("Fechar sem a nota", janela.BotaoFecharSemANotaDaJanela.Content);
                Assert.Equal("Copiar e fechar", janela.BotaoCopiarEFecharDaJanela.Content);
                Assert.Equal("Voltar à nota", janela.BotaoVoltarANotaDaJanela.Content);
                Assert.True(janela.BotaoVoltarANotaDaJanela.IsDefault);
                Assert.True(janela.BotaoVoltarANotaDaJanela.IsCancel); // Esc = Voltar à nota
                await EsperarAsync(() => janela.BotaoVoltarANotaDaJanela.IsKeyboardFocused, "o foco inicial nao esta em Voltar a nota");
                var esquerda = janela.BotaoFecharSemANotaDaJanela.TranslatePoint(default, janela).X;
                var direita = janela.BotaoCopiarEFecharDaJanela.TranslatePoint(default, janela).X;
                Assert.True(esquerda < direita); // "Fechar sem a nota" a esquerda
                Assert.False(janela.FindName("FalhaAoCopiarDaJanela") is TextBlock { IsVisible: true });
            }
            finally
            {
                janela.Close();
            }

            await Task.CompletedTask;
        });
    }

    [Fact]
    public void Janela_de_fechar_Copiar_e_fechar_so_fecha_se_a_copia_deu_certo_senao_mostra_a_falha_em_terracota()
    {
        Sta(async () =>
        {
            var copiou = false;
            var modelo = new JanelaDeNotaNaoSalvaViewModel(3, "Livro", () => copiou);
            var janela = new JanelaDeNotaNaoSalva(modelo) { Left = -20000, Top = 0, ShowInTaskbar = false };
            JanelasDeTeste.Mostrar(janela);
            try
            {
                var fechou = false;
                janela.Closed += (_, _) => fechou = true;

                Clicar(janela.BotaoCopiarEFecharDaJanela);
                Bombear(janela.Dispatcher);
                janela.UpdateLayout();
                var falha = (TextBlock)janela.FindName("FalhaAoCopiarDaJanela")!;
                Assert.True(falha.IsVisible);
                Assert.Equal("Não deu para copiar. Tente de novo.", falha.Text);
                Assert.Equal(((SolidColorBrush)janela.FindResource("Terracota")).Color, ((SolidColorBrush)falha.Foreground).Color);
                Assert.False(fechou);
                Assert.Equal(DecisaoDaNotaNaoSalva.VoltarANota, modelo.Decisao);

                copiou = true;
                Clicar(janela.BotaoCopiarEFecharDaJanela);
                await EsperarAsync(() => fechou, "a janela nao fechou depois de copiar");
                Assert.Equal(DecisaoDaNotaNaoSalva.CopiarEFechar, modelo.Decisao);
            }
            finally
            {
                if (janela.IsVisible)
                {
                    janela.Close();
                }
            }
        });
    }
}
