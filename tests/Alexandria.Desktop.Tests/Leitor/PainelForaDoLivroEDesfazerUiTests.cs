using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Composicao;
using static Alexandria.Desktop.Tests.Leitor.AjudaDeUi;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// E3-5, o painel do Leitor na tela (WPF, sem WebView2, sem mouse nem teclado reais): a seção FORA DO LIVRO (LEITOR-ERROS 4.1), a linha de
/// desfazer da exclusão (13.2) e os nomes de automação de ambas. Os eventos de mouse e foco são levantados por código sobre a linha.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class PainelForaDoLivroEDesfazerUiTests
{
    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    private static Brush Recurso(TelaDoLeitor t, string chave) => (Brush)t.Vista.FindResource(chave);

    private static void MesmaCor(Brush esperado, Brush? real) =>
        Assert.Equal(((SolidColorBrush)esperado).Color, ((SolidColorBrush?)real)?.Color);

    private static ItemsControl ListaNormal(TelaDoLeitor t) => t.Vista.ListaDoPainel;

    private static ItemsControl ListaFora(TelaDoLeitor t) => (ItemsControl)t.Vista.FindName("ListaForaDoLivro");

    private static Button Lixeira(TelaDoLeitor t, ItemsControl lista, object item) => Nomeado<Button>(Linha(lista, item), "ExcluirOMarcador");

    private static Button Ir(TelaDoLeitor t, ItemsControl lista, object item) => Nomeado<Button>(Linha(lista, item), "IrParaOMarcador");

    private static Button Desfazer(TelaDoLeitor t, ItemsControl lista, object item) => Nomeado<Button>(Linha(lista, item), "BotaoDesfazer");

    private static FrameworkElement LinhaDeDesfazer(ItemsControl lista, object item) => Nomeado<FrameworkElement>(Linha(lista, item), "LinhaDeDesfazer");

    private static FrameworkElement LinhaNormal(ItemsControl lista, object item) => Nomeado<FrameworkElement>(Linha(lista, item), "LinhaNormal");

    private static void EntrouOMouse(FrameworkElement linha) =>
        linha.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent, Source = linha });

    private static void SaiuOMouse(FrameworkElement linha) =>
        linha.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseLeaveEvent, Source = linha });

    // ---------- (1) FORA DO LIVRO ----------

    [Fact]
    public void A_secao_FORA_DO_LIVRO_mostra_rotulo_explicacao_e_itens_sem_ir_a_pagina_com_a_lixeira_e_o_nome_certo()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 97, 412, 500);
            await t.AbrirLivroAsync(97);

            var secao = Nomeado<StackPanel>(t.Vista, "SecaoForaDoLivro");
            Assert.Equal(Visibility.Visible, secao.Visibility);
            Assert.Equal(24, secao.Margin.Top); // 24 acima do rotulo (spec 7)

            var rotulo = Descendentes<TextoEspacado>(secao).First(r => r.Texto == "Fora do livro");
            Assert.Equal("Fora do livro", AutomationProperties.GetName(rotulo));
            MesmaCor(Recurso(t, "Tinta3"), rotulo.Foreground);

            var explicacao = Nomeado<TextBlock>(t.Vista, "ExplicacaoDoForaDoLivro");
            Assert.Equal("O PDF atual tem 340 páginas. Estes marcadores apontam para páginas que ele não tem.", explicacao.Text);
            Assert.Equal(12, explicacao.FontSize);
            Assert.Equal(6, explicacao.Margin.Top);
            MesmaCor(Recurso(t, "Tinta3"), explicacao.Foreground);

            var lista = ListaFora(t);
            Assert.Equal([412, 500], t.Vm.MarcadoresForaDoLivro.Select(m => m.Pagina));
            foreach (var item in t.Vm.MarcadoresForaDoLivro)
            {
                var linha = Linha(lista, item);
                var ir = Nomeado<Button>(linha, "IrParaOMarcador");
                Assert.False(ir.IsVisible, "fora do livro nao tem acao de ir a pagina");
                Assert.False(ir.IsEnabled && ir.IsTabStop && ir.IsVisible);

                var texto = Nomeado<StackPanel>(linha, "TextoForaDoLivro");
                Assert.True(texto.IsVisible);
                Assert.False(texto.Focusable);
                var palavra = Descendentes<TextBlock>(texto).Single();
                Assert.Equal("Marcador", palavra.Text);
                Assert.False(palavra.Focusable);
                Assert.Equal($"Marcador na página {item.Pagina}, fora do livro", AutomationProperties.GetName(palavra));
                MesmaCor(Recurso(t, "Tinta3"), palavra.Foreground);

                var pagina = Descendentes<TextoEspacado>(linha).First(x => x.IsVisible);
                Assert.Equal($"p. {item.Pagina}", pagina.Texto);
                MesmaCor(Recurso(t, "Tinta3"), pagina.Foreground);
                Assert.DoesNotContain(Descendentes<TextoEspacado>(linha), x => x.IsVisible && x.Texto == "Esta página");

                var lixeira = Nomeado<Button>(linha, "ExcluirOMarcador");
                Assert.True(lixeira.IsVisible && lixeira.IsEnabled && lixeira.Focusable);
                Assert.Equal($"Excluir marcador da página {item.Pagina}", AutomationProperties.GetName(lixeira));
            }

            // Os itens normais continuam normais (nome sem ", fora do livro").
            var normal = t.Vm.Marcadores.Single();
            Assert.Equal("Marcador na página 97", AutomationProperties.GetName(Ir(t, ListaNormal(t), normal)));
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Fora_do_livro_nao_entra_no_Tab_so_a_lixeira_e_a_contagem_inclui_estes_marcadores()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 97, 412, 500);
            await t.AbrirLivroAsync(97);
            Assert.Equal("Marcadores 3 · Destaques 0 · Notas 0", t.Vista.TextoDasAbas);
            Assert.Equal([97], t.Vm.Regua.Marcas.Select(m => m.Pagina)); // a regua nao mostra o que o PDF nao tem

            var inicio = Lixeira(t, ListaNormal(t), t.Vm.Marcadores.Single());
            inicio.Focus();
            Assert.True(inicio.IsKeyboardFocused);
            var nomes = new List<string>();
            for (var i = 0; i < 2; i++)
            {
                ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                nomes.Add(AutomationProperties.GetName((DependencyObject)Keyboard.FocusedElement));
            }

            Assert.Equal(["Excluir marcador da página 412", "Excluir marcador da página 500"], nomes);
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Ir_a_pagina_de_um_item_fora_do_livro_nao_manda_nada_ao_viewer()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 412);
            await t.AbrirLivroAsync(1);
            var fora = t.Vm.MarcadoresForaDoLivro.Single();

            Assert.False(fora.PodeIrParaAPagina);
            await t.Vm.IrParaMarcadorCommand.ExecuteAsync(fora);

            Assert.Empty(t.Viewer.PaginasPedidas);
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Sem_marcador_alem_do_fim_a_secao_nao_existe_e_excluir_um_fora_do_livro_abre_a_linha_de_desfazer_na_propria_secao()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 97);
            await t.AbrirLivroAsync(97);
            Assert.Equal(Visibility.Collapsed, Nomeado<StackPanel>(t.Vista, "SecaoForaDoLivro").Visibility);
            await t.Vm.DisposeAsync();
        });

        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 97, 412);
            await t.AbrirLivroAsync(97);
            var fora = t.Vm.MarcadoresForaDoLivro.Single();

            Clicar(Lixeira(t, ListaFora(t), fora));
            await EsperarAsync(() => fora.ExclusaoRecente, "a lixeira do item fora do livro nao abriu o desfazer");
            t.Atualizar();

            Assert.True(LinhaDeDesfazer(ListaFora(t), fora).IsVisible);
            Assert.False(LinhaNormal(ListaFora(t), fora).IsVisible);
            Assert.Equal([97], t.Marcadores.Paginas(t.Livro.Id)); // a exclusao ja esta gravada
            Assert.Equal("Marcadores 1 · Destaques 0 · Notas 0", t.Vista.TextoDasAbas);

            t.Relogio.Avancar(LeitorViewModel.TempoParaDesfazer);
            t.Atualizar();
            Assert.Empty(t.Vm.MarcadoresForaDoLivro);
            Assert.Equal(Visibility.Collapsed, Nomeado<StackPanel>(t.Vista, "SecaoForaDoLivro").Visibility);
            await t.Vm.DisposeAsync();
        });
    }

    // ---------- (3) automacao do painel e da linha de desfazer ----------

    [Fact]
    public void O_painel_e_a_linha_de_desfazer_tem_os_nomes_e_a_regiao_viva_Polite_da_spec()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 10, 412);
            await t.AbrirLivroAsync(10);

            Assert.Equal("Nesta leitura", AutomationProperties.GetName(t.Vista.PainelDoLeitor));
            Assert.Equal("Painel Nesta leitura", AutomationProperties.GetName(t.Vista.BotaoDoPainel));
            Assert.Equal("Marcadores", AutomationProperties.GetName(ListaNormal(t)));
            Assert.Equal("Marcadores fora do livro", AutomationProperties.GetName(ListaFora(t)));
            Assert.Equal("Vai para a página do marcador", AutomationProperties.GetHelpText(Ir(t, ListaNormal(t), t.Vm.Marcadores.Single())));
            Assert.Equal("Excluir marcador", ((string)Lixeira(t, ListaNormal(t), t.Vm.Marcadores.Single()).ToolTip));

            var anuncio = Nomeado<TextBlock>(t.Vista, "AnuncioDoPainelBloco");
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(anuncio));
            Assert.Equal(0, anuncio.Opacity); // invisivel, mas na arvore da automacao
            Assert.Equal(string.Empty, t.Vista.TextoDoAnuncioDoPainel);

            var item = t.Vm.Marcadores.Single();
            Clicar(Lixeira(t, ListaNormal(t), item));
            await EsperarAsync(() => item.ExclusaoRecente, "nao excluiu");
            t.Atualizar();

            Assert.Equal("Marcador da página 10 excluído.", t.Vista.TextoDoAnuncioDoPainel);
            var desfazer = Desfazer(t, ListaNormal(t), item);
            Assert.Equal("Desfazer a exclusão do marcador da página 10", AutomationProperties.GetName(desfazer));
            Assert.Equal("Desfazer", desfazer.Content);
            Assert.Equal(28, desfazer.Height);
            var linha = LinhaDeDesfazer(ListaNormal(t), item);
            Assert.Equal(32, linha.Height);
            var texto = Descendentes<TextBlock>(linha).Single(x => x.Text == "Marcador excluído");
            MesmaCor(Recurso(t, "Tinta3"), texto.Foreground);
            Assert.Equal(13, texto.FontSize);

            Clicar(desfazer);
            await EsperarAsync(() => !item.ExclusaoRecente, "o desfazer nao voltou o marcador");
            t.Atualizar();
            Assert.Equal("Marcador da página 10 de volta.", t.Vista.TextoDoAnuncioDoPainel);
            await t.Vm.DisposeAsync();
        });
    }

    // ---------- (5) desfazer na UI ----------

    [Fact]
    public void A_linha_aparece_dura_5_segundos_e_some_com_a_exclusao_valendo_sem_mover_o_foco_quando_foi_pelo_mouse()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 10, 20, 30);
            await t.AbrirLivroAsync(1);
            t.Vista.BotaoDoPainel.Focus();
            Assert.True(t.Vista.BotaoDoPainel.IsKeyboardFocused);
            var item = t.Vm.Marcadores[0];

            Clicar(Lixeira(t, ListaNormal(t), item)); // sem o foco na lixeira: "exclusao pelo mouse"
            await EsperarAsync(() => item.ExclusaoRecente, "a lixeira nao abriu a linha de desfazer");
            t.Atualizar();

            Assert.True(LinhaDeDesfazer(ListaNormal(t), item).IsVisible);
            Assert.False(LinhaNormal(ListaNormal(t), item).IsVisible);
            Assert.True(t.Vista.BotaoDoPainel.IsKeyboardFocused, "excluir pelo mouse nao move o foco");
            Assert.Equal([20, 30], t.Marcadores.Paginas(t.Livro.Id));

            t.Relogio.Avancar(TimeSpan.FromSeconds(4.9));
            t.Atualizar();
            Assert.Contains(item, t.Vm.Marcadores);
            t.Relogio.Avancar(TimeSpan.FromSeconds(0.1));
            t.Atualizar();
            Assert.DoesNotContain(item, t.Vm.Marcadores);
            Assert.Equal(2, ListaNormal(t).Items.Count);
            Assert.Equal(0, t.Reinserir.Chamadas);
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void O_mouse_sobre_a_linha_pausa_o_tempo_e_ao_sair_recomeca_com_5_segundos_inteiros()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 10, 20);
            await t.AbrirLivroAsync(1);
            var item = t.Vm.Marcadores[0];
            Clicar(Lixeira(t, ListaNormal(t), item));
            await EsperarAsync(() => item.ExclusaoRecente, "nao abriu");
            t.Atualizar();
            t.Relogio.Avancar(TimeSpan.FromSeconds(3)); // faltariam 2 s se o tempo apenas continuasse

            EntrouOMouse(LinhaDeDesfazer(ListaNormal(t), item));
            t.Relogio.Avancar(TimeSpan.FromSeconds(60));
            t.Atualizar();
            Assert.Contains(item, t.Vm.Marcadores);
            Assert.True(LinhaDeDesfazer(ListaNormal(t), item).IsVisible);

            SaiuOMouse(LinhaDeDesfazer(ListaNormal(t), item));
            t.Relogio.Avancar(TimeSpan.FromSeconds(4.9));
            t.Atualizar();
            Assert.Contains(item, t.Vm.Marcadores); // os 5 s recomecaram, nao os 2 s que sobravam
            t.Relogio.Avancar(TimeSpan.FromSeconds(0.1));
            t.Atualizar();
            Assert.DoesNotContain(item, t.Vm.Marcadores);
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void O_foco_em_Desfazer_pausa_o_tempo_e_perder_o_foco_recomeca_com_5_segundos()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 10, 20);
            await t.AbrirLivroAsync(1);
            var item = t.Vm.Marcadores[0];
            Clicar(Lixeira(t, ListaNormal(t), item));
            await EsperarAsync(() => item.ExclusaoRecente, "nao abriu");
            t.Atualizar();

            var desfazer = Desfazer(t, ListaNormal(t), item);
            desfazer.Focus();
            Assert.True(desfazer.IsKeyboardFocused);
            t.Relogio.Avancar(TimeSpan.FromSeconds(60));
            t.Atualizar();
            Assert.Contains(item, t.Vm.Marcadores);

            t.Vista.BotaoDoPainel.Focus();
            t.Atualizar();
            t.Relogio.Avancar(TimeSpan.FromSeconds(4.9));
            t.Atualizar();
            Assert.Contains(item, t.Vm.Marcadores);
            t.Relogio.Avancar(TimeSpan.FromSeconds(0.1));
            t.Atualizar();
            Assert.DoesNotContain(item, t.Vm.Marcadores);
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Cada_linha_tem_o_proprio_tempo_e_Desfazer_reinsere_o_mesmo_id_na_mesma_pagina()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 10, 20, 30);
            await t.AbrirLivroAsync(1);
            var a = t.Vm.Marcadores[0];
            var b = t.Vm.Marcadores[1];
            var idDeA = a.Id;

            Clicar(Lixeira(t, ListaNormal(t), a));
            await EsperarAsync(() => a.ExclusaoRecente, "a");
            t.Relogio.Avancar(TimeSpan.FromSeconds(3));
            Clicar(Lixeira(t, ListaNormal(t), b));
            await EsperarAsync(() => b.ExclusaoRecente, "b");
            t.Relogio.Avancar(TimeSpan.FromSeconds(2));
            t.Atualizar();
            Assert.DoesNotContain(a, t.Vm.Marcadores); // os 5 s de A acabaram
            Assert.Contains(b, t.Vm.Marcadores);       // os de B ainda tem 3 s

            Clicar(Desfazer(t, ListaNormal(t), b));
            await EsperarAsync(() => !b.ExclusaoRecente, "o desfazer de B nao voltou");
            t.Atualizar();
            Assert.Equal([(b.Id, 20)], t.Reinserir.Reinseridos);
            Assert.DoesNotContain(idDeA, t.Reinserir.Reinseridos.Select(r => r.Id));
            Assert.True(LinhaNormal(ListaNormal(t), b).IsVisible);
            Assert.False(LinhaDeDesfazer(ListaNormal(t), b).IsVisible);
            Assert.Equal([20, 30], t.Vm.Marcadores.Select(m => m.Pagina));
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Excluir_pelo_teclado_leva_o_foco_a_Desfazer_e_Desfazer_pelo_teclado_devolve_o_foco_ao_item()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 10, 20);
            await t.AbrirLivroAsync(1);
            var item = t.Vm.Marcadores[0];
            var lixeira = Lixeira(t, ListaNormal(t), item);
            lixeira.Focus();
            Assert.True(lixeira.IsKeyboardFocused);

            Clicar(lixeira); // Enter/Espaco na lixeira
            await EsperarAsync(() => item.ExclusaoRecente, "nao abriu");
            t.Atualizar();
            var desfazer = Desfazer(t, ListaNormal(t), item);
            Assert.True(desfazer.IsKeyboardFocused, "excluir pelo teclado leva o foco para Desfazer");

            Clicar(desfazer);
            await EsperarAsync(() => !item.ExclusaoRecente, "o desfazer nao voltou");
            t.Atualizar();
            Assert.True(Ir(t, ListaNormal(t), item).IsKeyboardFocused, "depois de desfazer o foco volta ao botao de ir do item");
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Quando_a_linha_some_com_o_foco_nela_o_foco_vai_ao_proximo_item_depois_ao_anterior_depois_ao_botao_do_painel()
    {
        Sta(async () =>
        {
            // Com proximo: exclui o 1o item de 3, o foco esta em Desfazer, a linha some (painel fechado pelo VM) e o foco vai ao 1o item que sobra.
            using (var t = new TelaDoLeitor(1280, 768, 10, 20, 30))
            {
                await t.AbrirLivroAsync(1);
                var item = t.Vm.Marcadores[0];
                var proximo = t.Vm.Marcadores[1];
                Lixeira(t, ListaNormal(t), item).Focus();
                Clicar(Lixeira(t, ListaNormal(t), item));
                await EsperarAsync(() => item.ExclusaoRecente, "nao abriu");
                t.Atualizar();
                Assert.True(Desfazer(t, ListaNormal(t), item).IsKeyboardFocused);

                t.Vm.DispensarDesfazeres();
                t.Atualizar();
                Assert.DoesNotContain(item, t.Vm.Marcadores);
                Assert.True(Ir(t, ListaNormal(t), proximo).IsKeyboardFocused, "o foco deveria ir ao proximo item (p. 20)");
                await t.Vm.DisposeAsync();
            }

            // Sem proximo: exclui o ultimo, o foco vai ao anterior.
            using (var t = new TelaDoLeitor(1280, 768, 10, 20))
            {
                await t.AbrirLivroAsync(1);
                var anterior = t.Vm.Marcadores[0];
                var ultimo = t.Vm.Marcadores[1];
                Lixeira(t, ListaNormal(t), ultimo).Focus();
                Clicar(Lixeira(t, ListaNormal(t), ultimo));
                await EsperarAsync(() => ultimo.ExclusaoRecente, "nao abriu");
                t.Atualizar();
                Assert.True(Desfazer(t, ListaNormal(t), ultimo).IsKeyboardFocused);

                t.Vm.DispensarDesfazeres();
                t.Atualizar();
                Assert.True(Ir(t, ListaNormal(t), anterior).IsKeyboardFocused, "sem proximo, o foco vai ao anterior (p. 10)");
                await t.Vm.DisposeAsync();
            }

            // Sem nenhum: o foco vai ao botao do painel.
            using (var t = new TelaDoLeitor(1280, 768, 10))
            {
                await t.AbrirLivroAsync(1);
                var unico = t.Vm.Marcadores.Single();
                Lixeira(t, ListaNormal(t), unico).Focus();
                Clicar(Lixeira(t, ListaNormal(t), unico));
                await EsperarAsync(() => unico.ExclusaoRecente, "nao abriu");
                t.Atualizar();
                Assert.True(Desfazer(t, ListaNormal(t), unico).IsKeyboardFocused);

                t.Vm.DispensarDesfazeres();
                t.Atualizar();
                Assert.Empty(t.Vm.Marcadores);
                Assert.True(t.Vista.BotaoDoPainel.IsKeyboardFocused, "sem nenhum item, o foco vai ao painel");
                await t.Vm.DisposeAsync();
            }
        });
    }
}
