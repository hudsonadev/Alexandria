using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// E3-3, a UI do Leitor em thread STA (sem WebView2): botao de marcador, regua, painel (coluna fixa e gaveta), foco, ordem de tabulacao,
/// atalhos com um dono so e aviso de erro. A janela fica fora da tela (Left = -20000), como nos outros testes de interface.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class LeitorMarcadoresUiTests
{
    private sealed class Montagem : IDisposable
    {
        private readonly Estante.Cenario _c = new();
        private readonly Window _janela;

        public Montagem(double largura = 1280, double altura = 768, params int[] marcados)
        {
            var registro = new Registro();
            Salvar = new SalvarEmMemoria(registro);
            Marcadores = new MarcadoresEmMemoria(registro);
            Abrir = new AbrirEmMemoria(Salvar, Marcadores);
            Viewer = new ViewerFalso(registro);
            Relogio = new RelogioManual();
            Vm = new LeitorViewModel(Abrir, Salvar, Marcadores, Marcadores, new JanelaFalsa(registro, Viewer), new ShellFalso(registro), Relogio, NullLoggerFactory.Instance);
            Vista = new LeitorView { DataContext = Vm, Width = largura, Height = altura };
            _janela = new Window
            {
                SizeToContent = SizeToContent.WidthAndHeight, Left = -20000, Top = 0, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
                Content = Vista,
            };
            Livro = Abrir.Semear(340);
            foreach (var p in marcados)
            {
                Marcadores.Semear(Livro.Id, p);
            }

            JanelasDeTeste.Mostrar(_janela);
            Atualizar();
        }

        public RelogioManual Relogio { get; }

        public SalvarEmMemoria Salvar { get; }

        public MarcadoresEmMemoria Marcadores { get; }

        public AbrirEmMemoria Abrir { get; }

        public ViewerFalso Viewer { get; }

        public LeitorViewModel Vm { get; }

        public LeitorView Vista { get; }

        public Livro Livro { get; }

        public Window Janela => _janela;

        public async Task AbrirLivroAsync(int pagina = 1)
        {
            await Vm.AbrirAsync(Livro.Id);
            await IrParaAsync(pagina);
        }

        public async Task IrParaAsync(int pagina)
        {
            Viewer.Mudou(pagina);
            for (var i = 0; i < 200 && Vm.PaginaAtual != pagina; i++)
            {
                await Task.Delay(10);
            }

            Atualizar();
        }

        public void Redimensionar(double largura)
        {
            Vista.Width = largura;
            Atualizar();
        }

        public void Atualizar()
        {
            _janela.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Vista.UpdateLayout();
        }

        public void Dispose()
        {
            _janela.Close();
            _c.Dispose();
        }
    }

    private static IEnumerable<T> Descendentes<T>(DependencyObject raiz) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            if (filho is T t)
            {
                yield return t;
            }

            foreach (var neto in Descendentes<T>(filho))
            {
                yield return neto;
            }
        }
    }

    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    private static void Clicar(System.Windows.Controls.Primitives.ButtonBase botao) =>
        ((IInvokeProvider)new ButtonAutomationPeer((Button)botao).GetPattern(PatternInterface.Invoke)!).Invoke();

    private static void Pressionar(UIElement alvo, Key tecla) =>
        alvo.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(alvo)!, 0, tecla) { RoutedEvent = Keyboard.KeyDownEvent });

    private static async Task EsperarAsync(Func<bool> condicao, string motivo)
    {
        for (var i = 0; i < 300 && !condicao(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condicao(), motivo);
    }

    // ---------- botao de marcador ----------

    [Fact]
    public void O_botao_de_marcador_reflete_a_pagina_marcada_alterna_e_tem_nome_estado_e_dica()
    {
        Sta(async () =>
        {
            using var m = new Montagem(marcados: [112]);
            await m.AbrirLivroAsync(5);
            var botao = m.Vista.BotaoDoMarcador;

            Assert.Equal("Marcar página", AutomationProperties.GetName(botao));
            Assert.False(botao.IsChecked);
            Assert.Equal("Marcar página (Ctrl+D)", botao.ToolTip);
            Assert.Same(m.Vm.AlternarMarcadorCommand, botao.Command);
            Assert.True(botao.Focusable);

            Clicar5(botao);
            await EsperarAsync(() => m.Vm.PaginaAtualMarcada, "o clique nao marcou a p. 5");
            m.Atualizar();
            Assert.True(botao.IsChecked);
            Assert.Equal("Desmarcar página (Ctrl+D)", botao.ToolTip);
            Assert.Equal(ToggleState.On, ((IToggleProvider)new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(botao).GetPattern(PatternInterface.Toggle)!).ToggleState);
            Assert.Equal([5, 112], m.Marcadores.Paginas(m.Livro.Id));

            // O estado e do ViewModel: o clique nao o inverte por conta propria, e a pagina 112 marcada acende o botao ao chegar la.
            await m.IrParaAsync(112);
            Assert.True(botao.IsChecked);
            await m.IrParaAsync(6);
            Assert.False(botao.IsChecked);

            // O padrao Toggle da automacao (leitor de tela) tambem marca, uma vez.
            ((IToggleProvider)new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(botao).GetPattern(PatternInterface.Toggle)!).Toggle();
            await EsperarAsync(() => m.Vm.PaginaAtualMarcada, "o Toggle da automacao nao marcou a p. 6");
            Assert.Equal([5, 6, 112], m.Marcadores.Paginas(m.Livro.Id));
            await m.Vm.DisposeAsync();
        });
    }

    /// <summary>O clique do mouse/teclado (ButtonBase.OnClick), que executa o Command, como numa janela de verdade.</summary>
    private static void Clicar5(System.Windows.Controls.Primitives.ButtonBase botao) =>
        typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(botao, null);

    // ---------- regua ----------

    [Fact]
    public void A_regua_posiciona_as_marcas_no_trilho_tem_nomes_de_automacao_e_28_px()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, 97, 103, 340);
            await m.AbrirLivroAsync(112);
            var regua = m.Vista.ReguaDoLeitor;

            Assert.Equal(28, regua.ActualHeight);
            Assert.Equal(940, regua.ActualWidth); // 1280 menos a coluna do painel (340)
            Assert.Equal("Posição: página 112 de 340", AutomationProperties.GetName(regua));
            Assert.Equal("Posição: página 112 de 340", new ReguaDoLeitorPeerAcesso(regua).Nome);
            Assert.Equal([97, 103, 340], regua.Marcas.Select(x => x.Marca.Pagina));
            Assert.Equal(["p. 97, Marcador", "p. 103, Marcador", "p. 340, Marcador"], regua.Marcas.Select(x => AutomationProperties.GetName(x)));

            var trilho = 940 - 48;
            foreach (var marca in regua.Marcas)
            {
                var caixa = marca.TransformToAncestor(regua).TransformBounds(new Rect(0, 0, marca.ActualWidth, marca.ActualHeight));
                var centro = caixa.Left + caixa.Width / 2;
                var esperado = 24 + trilho * (marca.Marca.Pagina - 1) / 339.0;
                Assert.InRange(centro, esperado - 1, esperado + 1);
            }

            // A pagina muda a posicao e o nome, nao as marcas.
            await m.IrParaAsync(200);
            Assert.Equal("Posição: página 200 de 340", AutomationProperties.GetName(regua));
            await m.Vm.DisposeAsync();
        });
    }

    private sealed class ReguaDoLeitorPeerAcesso(ReguaDoLeitor regua)
    {
        public string Nome => UIElementAutomationPeer.CreatePeerForElement(regua).GetName();
    }

    [Fact]
    public void Clicar_no_trilho_vai_a_pagina_e_clicar_numa_marca_vai_a_pagina_dela()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, 97);
            await m.AbrirLivroAsync(112);
            var regua = m.Vista.ReguaDoLeitor;

            regua.EscolherPelaCoordenada(24); // ponta esquerda do trilho = p. 1
            regua.EscolherPelaCoordenada(940 - 24); // ponta direita = p. 340
            regua.EscolherPelaCoordenada(24 + (940 - 48) / 2.0); // meio
            await EsperarAsync(() => m.Viewer.PaginasPedidas.Count == 3, "o viewer nao recebeu os 3 cliques no trilho");
            Assert.Equal([1, 340, 171], m.Viewer.PaginasPedidas); // meio do trilho: round(0,5 x 339) + 1

            Clicar(regua.Marcas[0]);
            await EsperarAsync(() => m.Viewer.PaginasPedidas.Count == 4, "o clique na marca nao foi a p. 97");
            Assert.Equal(97, m.Viewer.PaginasPedidas[^1]);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void A_regua_tem_foco_por_teclado_setas_Home_End_Enter_e_a_dica_aparece_no_foco()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, 40, 97, 200);
            await m.AbrirLivroAsync(112);
            var regua = m.Vista.ReguaDoLeitor;
            var marcas = regua.Marcas;

            Assert.All(marcas, x => Assert.True(x.Focusable));
            Assert.False(regua.DicaAberta);
            marcas[1].Focus();
            m.Atualizar();
            Assert.True(marcas[1].IsKeyboardFocused);
            Assert.True(regua.DicaAberta);
            Assert.Equal("p. 97 · Marcador · clique para ir", regua.TextoDaDica);

            regua.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(regua)!, 0, Key.Right) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            m.Atualizar();
            Assert.True(marcas[2].IsKeyboardFocused);
            Assert.Equal("p. 200 · Marcador · clique para ir", regua.TextoDaDica);

            void Preview(Key k) => regua.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(regua)!, 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Preview(Key.Right); // no fim nao da a volta
            Assert.True(marcas[2].IsKeyboardFocused);
            Preview(Key.Home);
            Assert.True(marcas[0].IsKeyboardFocused);
            Preview(Key.End);
            Assert.True(marcas[2].IsKeyboardFocused);
            Preview(Key.Left);
            Assert.True(marcas[1].IsKeyboardFocused);

            Pressionar(marcas[1], Key.Enter); // Enter na marca vai a pagina dela
            await EsperarAsync(() => m.Viewer.PaginasPedidas.Contains(97), "o Enter na marca nao foi a p. 97");

            Keyboard.Focus(m.Vista.BotaoVoltarDaBarra);
            m.Atualizar();
            Assert.False(regua.DicaAberta); // sem foco nem mouse, sem dica
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void A_regua_sem_marcas_nao_recebe_tab_e_sem_livro_nao_desenha_trilho()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            Assert.Empty(m.Vista.ReguaDoLeitor.Marcas);
            Assert.Equal(0, m.Vista.ReguaDoLeitor.Modelo.TotalPaginas);
            await m.AbrirLivroAsync(3);
            Assert.Empty(m.Vista.ReguaDoLeitor.Marcas);
            Assert.Equal(340, m.Vista.ReguaDoLeitor.Modelo.TotalPaginas);
            await m.Vm.DisposeAsync();
        });
    }

    // ---------- painel ----------

    [Fact]
    public void O_painel_lista_marcadores_com_cabecalho_ESTA_PAGINA_ir_e_excluir_e_nao_tem_abas_nem_destaques()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, 97, 112, 197);
            m.Marcadores.Outras = (0, 0);
            await m.AbrirLivroAsync(112);

            Assert.Equal(Visibility.Visible, m.Vista.PainelDoLeitor.Visibility);
            Assert.Equal(340, m.Vista.PainelDoLeitor.ActualWidth);
            Assert.Equal("Marcadores 3 · Destaques 0 · Notas 0", m.Vista.TextoDasAbas);
            Assert.Equal(3, m.Vista.ListaDoPainel.Items.Count);
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)m.Vista.FindName("EstadoVazioDoPainel")).Visibility);

            var rotulos = Descendentes<TextoEspacado>(m.Vista.ListaDoPainel).Where(x => x.IsVisible).Select(x => x.Texto).ToList();
            Assert.Equal(["p. 97", "p. 112", "Esta página", "p. 197"], rotulos);
            Assert.Equal(["Marcador", "Marcador", "Marcador"], Descendentes<TextBlock>(m.Vista.ListaDoPainel).Where(x => x.Text == "Marcador" && x.IsVisible).Select(x => x.Text));

            // Nada de aba, campo, destaque ou nota no painel: so o que e do E3-3.
            Assert.Empty(Descendentes<TabControl>(m.Vista));
            Assert.Empty(Descendentes<TextBox>(m.Vista.PainelDoLeitor));
            Assert.Empty(Descendentes<System.Windows.Controls.Primitives.TabPanel>(m.Vista));

            var irs = Descendentes<Button>(m.Vista.ListaDoPainel).Where(b => b.Name == "IrParaOMarcador").ToList();
            var excluir = Descendentes<Button>(m.Vista.ListaDoPainel).Where(b => b.Name == "ExcluirOMarcador").ToList();
            Assert.Equal(3, irs.Count);
            Assert.Equal(["Marcador na página 97", "Marcador na página 112", "Marcador na página 197"], irs.Select(AutomationProperties.GetName));
            Assert.Equal(["Excluir marcador da página 97", "Excluir marcador da página 112", "Excluir marcador da página 197"], excluir.Select(AutomationProperties.GetName));

            Clicar(irs[2]);
            await EsperarAsync(() => m.Viewer.PaginasPedidas.Contains(197), "ir ao marcador nao foi a p. 197");

            Clicar(excluir[0]);
            await EsperarAsync(() => m.Vm.Marcadores.Any(x => x.ExclusaoRecente), "excluir nao abriu a janela de desfazer da p. 97");
            m.Relogio.Avancar(LeitorViewModel.TempoParaDesfazer); // a linha de desfazer (E3-5) some quando o tempo acaba
            await EsperarAsync(() => m.Vm.Marcadores.Count == 2, "a linha da p. 97 nao saiu da lista");
            m.Atualizar();
            Assert.Equal([112, 197], m.Marcadores.Paginas(m.Livro.Id));
            Assert.Equal(2, m.Vista.ListaDoPainel.Items.Count);
            Assert.Equal("Marcadores 2 · Destaques 0 · Notas 0", m.Vista.TextoDasAbas);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void O_painel_vazio_mostra_o_estado_vazio_provisorio_e_volta_a_lista_ao_marcar()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(7);
            var vazio = (FrameworkElement)m.Vista.FindName("EstadoVazioDoPainel");
            Assert.Equal(Visibility.Visible, vazio.Visibility);
            var textos = Descendentes<TextBlock>(vazio).Select(x => x.Text).ToList();
            Assert.Equal([TextosDoPainel.VazioPrincipal, TextosDoPainel.VazioApoio], textos);
            Assert.Equal("Marcadores 0 · Destaques 0 · Notas 0", m.Vista.TextoDasAbas);

            await m.Vm.AlternarMarcadorAsync();
            m.Atualizar();
            Assert.Equal(Visibility.Collapsed, vazio.Visibility);
            Assert.Single(m.Vista.ListaDoPainel.Items);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Com_1180_ou_mais_o_painel_e_coluna_fixa_e_abaixo_disso_e_gaveta_que_empurra_a_pagina_sem_animacao()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, 97);
            await m.AbrirLivroAsync(112);
            Assert.False(m.Vista.PainelEmGaveta);
            Assert.True(m.Vista.PainelAberto);
            Assert.Equal(1280 - 340, m.Vista.AreaDaPaginaDoLeitor.ActualWidth);
            Assert.Equal(Visibility.Collapsed, m.Vista.BotaoFecharDaGaveta.Visibility); // o X so existe na gaveta
            Assert.True(m.Vista.BotaoDoPainel.IsChecked);

            // F9 (comando do botao) fecha a coluna: a pagina volta a largura toda, no mesmo layout (sem animacao).
            m.Vista.AlternarPainelCommand.Execute(null);
            m.Atualizar();
            Assert.False(m.Vista.PainelAberto);
            Assert.Equal(1280, m.Vista.AreaDaPaginaDoLeitor.ActualWidth);
            Assert.False(m.Vista.BotaoDoPainel.IsChecked);
            Assert.Equal(Visibility.Collapsed, m.Vista.PainelDoLeitor.Visibility);
            m.Vista.AlternarPainelCommand.Execute(null);
            m.Atualizar();
            Assert.Equal(1280 - 340, m.Vista.AreaDaPaginaDoLeitor.ActualWidth);

            // Estreitando: vira gaveta FECHADA (a pagina ocupa tudo); abrir EMPURRA 340.
            m.Redimensionar(1100);
            Assert.True(m.Vista.PainelEmGaveta);
            Assert.False(m.Vista.PainelAberto);
            Assert.Equal(1100, m.Vista.AreaDaPaginaDoLeitor.ActualWidth);
            m.Vista.AlternarPainelCommand.Execute(null);
            m.Atualizar();
            Assert.True(m.Vista.PainelAberto);
            Assert.Equal(1100 - 340, m.Vista.AreaDaPaginaDoLeitor.ActualWidth);
            Assert.Equal(Visibility.Visible, m.Vista.BotaoFecharDaGaveta.Visibility);

            // Alargando de novo: coluna fixa aberta.
            m.Redimensionar(1280);
            Assert.False(m.Vista.PainelEmGaveta);
            Assert.True(m.Vista.PainelAberto);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Esc_fecha_a_gaveta_antes_de_voltar_pelos_dois_caminhos_e_o_foco_volta_ao_botao_que_abriu()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1100, 768, 97);
            await m.AbrirLivroAsync(112);
            Assert.True(m.Vista.PainelEmGaveta);

            // Abre pelo botao, com o foco nele: o foco entra na gaveta (no X) e o Esc do WPF a fecha sem voltar.
            m.Vista.BotaoDoPainel.Focus();
            Assert.True(m.Vista.BotaoDoPainel.IsKeyboardFocused);
            Clicar5(m.Vista.BotaoDoPainel);
            m.Atualizar();
            Assert.True(m.Vista.PainelAberto);
            Assert.Same(m.Vista.AlternarPainelCommand, m.Vista.BotaoDoPainel.Command);
            await EsperarAsync(() => m.Vista.BotaoFecharDaGaveta.IsKeyboardFocused, "o foco nao entrou na gaveta");

            var esc = m.Vista.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.Escape).Command;
            // O Esc do WPF so vale com o foco fora do viewer: aqui o foco esta no X da gaveta.
            esc.Execute(null);
            m.Atualizar();
            Assert.False(m.Vista.PainelAberto);
            Assert.Equal(EstadoDoLeitor.Lendo, m.Vm.Estado);
            await EsperarAsync(() => m.Vista.BotaoDoPainel.IsKeyboardFocused, "o foco nao voltou ao botao do painel");

            // O X fecha do mesmo jeito.
            Clicar5(m.Vista.BotaoDoPainel);
            m.Atualizar();
            Assert.True(m.Vista.PainelAberto);
            Clicar(m.Vista.BotaoFecharDaGaveta);
            m.Atualizar();
            Assert.False(m.Vista.PainelAberto);
            Assert.Equal(EstadoDoLeitor.Lendo, m.Vm.Estado);

            // Esc vindo do viewer (foco no WebView2): gaveta primeiro, voltar depois.
            m.Vista.AlternarPainelCommand.Execute(null);
            m.Atualizar();
            Assert.True(m.Vista.PainelAberto);
            m.Viewer.Atalho("Escape");
            m.Atualizar();
            Assert.False(m.Vista.PainelAberto);
            Assert.Equal(EstadoDoLeitor.Lendo, m.Vm.Estado);
            m.Viewer.Atalho("Escape");
            await EsperarAsync(() => m.Vm.Estado != EstadoDoLeitor.Lendo, "o segundo Esc nao voltou");

            // Na coluna fixa (>= 1180) o Esc nao mexe no painel: volta direto.
            using var largo = new Montagem(1280, 768, 97);
            await largo.AbrirLivroAsync(112);
            largo.Viewer.Atalho("Escape");
            await EsperarAsync(() => largo.Vm.Estado != EstadoDoLeitor.Lendo, "o Esc na coluna fixa nao voltou");
            Assert.True(largo.Vista.PainelAberto);
            await m.Vm.DisposeAsync();
            await largo.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void F9_tem_um_dono_so_pelo_viewer_ou_pelo_WPF_e_nunca_alterna_duas_vezes()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, 97);
            await m.AbrirLivroAsync(112);
            var f9 = m.Vista.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.F9).Command;
            Assert.True(m.Vista.PainelAberto);

            m.Viewer.Atalho("F9"); // com o foco no viewer a tecla chega pelo ViewModel
            m.Atualizar();
            Assert.False(m.Vista.PainelAberto);
            m.Viewer.Atalho("F9");
            m.Atualizar();
            Assert.True(m.Vista.PainelAberto);

            // Com o foco no WPF o KeyBinding vale.
            Keyboard.Focus(m.Vista.BotaoVoltarDaBarra);
            f9.Execute(null);
            m.Atualizar();
            Assert.False(m.Vista.PainelAberto);

            // Com o foco DENTRO do viewer o KeyBinding do WPF nao conta (se o WebView2 repassasse a tecla, seriam duas trocas).
            var dentro = new Button { Focusable = true };
            m.Vista.PainelDoViewer.Children.Add(dentro);
            m.Atualizar();
            dentro.Focus();
            Assert.True(m.Vista.AreaDaPaginaDoLeitor.IsKeyboardFocusWithin);
            f9.Execute(null);
            m.Atualizar();
            Assert.False(m.Vista.PainelAberto);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void F9_vindo_do_viewer_na_gaveta_leva_o_foco_ao_X_e_o_Esc_devolve_o_foco_ao_viewer()
    {
        // Verificacao com o app real (E3-3): com o foco no WebView2 o Chromium e o dono do foco e o WPF nao o enxerga; por isso o F9 que
        // chega do viewer tem de dizer de onde veio, senao o foco nunca entrava na gaveta e o Esc nunca o devolvia ao viewer.
        Sta(async () =>
        {
            using var m = new Montagem(1100, 768, 97);
            await m.AbrirLivroAsync(112);
            var viewer = new Button { Focusable = true };
            m.Vista.PainelDoViewer.Children.Add(viewer);
            m.Atualizar();

            m.Viewer.Atalho("F9");
            m.Atualizar();
            Assert.True(m.Vista.PainelAberto);
            await EsperarAsync(() => m.Vista.BotaoFecharDaGaveta.IsKeyboardFocused, "o F9 do viewer nao levou o foco ao X da gaveta");

            var esc = m.Vista.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.Escape).Command;
            esc.Execute(null);
            m.Atualizar();
            Assert.False(m.Vista.PainelAberto);
            Assert.Equal(EstadoDoLeitor.Lendo, m.Vm.Estado);
            await EsperarAsync(() => viewer.IsKeyboardFocused, "o Esc nao devolveu o foco ao viewer");

            // No app real o WebView2 repassa o F9 ao WPF (KeyBinding) com Keyboard.FocusedElement nulo: o mesmo caminho vale.
            var f9 = m.Vista.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.F9).Command;
            Keyboard.ClearFocus();
            Assert.Null(Keyboard.FocusedElement);
            f9.Execute(null);
            m.Atualizar();
            Assert.True(m.Vista.PainelAberto);
            await EsperarAsync(() => m.Vista.BotaoFecharDaGaveta.IsKeyboardFocused, "o F9 repassado pelo WebView2 nao levou o foco ao X");
            esc.Execute(null);
            m.Atualizar();
            await EsperarAsync(() => viewer.IsKeyboardFocused, "o Esc nao devolveu o foco ao viewer (F9 pelo KeyBinding)");
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void O_X_da_gaveta_fica_no_canto_do_conteudo_como_no_desenho_e_o_painel_so_tem_a_folga_de_20()
    {
        // Desenho (responsivo/leitor-nota-1024x700): o X e um botao de 32 colado a margem direita do conteudo (20): centro a 36 da borda.
        Sta(async () =>
        {
            using var m = new Montagem(1100, 768, 97);
            await m.AbrirLivroAsync(112);
            m.Vista.AlternarPainelCommand.Execute(null);
            m.Atualizar();
            Assert.True(m.Vista.PainelAberto);
            var x = m.Vista.BotaoFecharDaGaveta;
            var direita = x.TransformToAncestor(m.Vista.PainelDoLeitor).Transform(new Point(x.ActualWidth, 0)).X;
            Assert.Equal(340 - 20, direita);
            Assert.Equal(32, x.ActualWidth);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void A_dica_da_regua_fica_a_6_px_acima_da_faixa_como_no_desenho()
    {
        // Desenho: .dica{bottom:22px} sobre a faixa de 28 = vao de 6 entre a base da dica e a borda de cima da faixa.
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, 97);
            await m.AbrirLivroAsync(112);
            Assert.Equal(6, ReguaDoLeitor.AfastamentoDaDica);
            var conteudo = Assert.IsType<Border>(m.Vista.ReguaDoLeitor.PopupDaDica.Child);
            Assert.Equal(6, conteudo.Padding.Bottom);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Com_35_marcadores_o_foco_por_teclado_traz_a_linha_para_dentro_com_folga_para_o_contorno_ouro()
    {
        // Verificacao com o app real (E3-3): ao tabular ate o fim da lista o item ficava encostado na borda e o contorno ouro (2 px
        // fora do botao) era cortado pela rolagem.
        Sta(async () =>
        {
            var paginas = Enumerable.Range(0, 35).Select(i => 5 + 9 * i).ToArray(); // todas dentro do livro de 340 paginas
            using var m = new Montagem(1280, 768, paginas);
            await m.AbrirLivroAsync(112);
            var rolagem = (ScrollViewer)m.Vista.FindName("RolagemDoPainel");
            var botoes = Descendentes<Button>(m.Vista.ListaDoPainel).Where(b => b.Name == "IrParaOMarcador").ToList();
            Assert.Equal(35, botoes.Count);
            Assert.True(rolagem.ScrollableHeight > 0);

            foreach (var indice in new[] { 20, 34, 3 })
            {
                var botao = botoes[indice];
                Assert.True(botao.Focus());
                m.Atualizar();
                var area = botao.TransformToAncestor(rolagem).TransformBounds(new Rect(0, 0, botao.ActualWidth, botao.ActualHeight));
                Assert.True(area.Top >= 2, $"item {indice}: contorno cortado em cima (topo {area.Top})");
                Assert.True(area.Bottom + 2 <= rolagem.ViewportHeight, $"item {indice}: contorno cortado embaixo ({area.Bottom} de {rolagem.ViewportHeight})");
                Assert.True(area.Left >= 2, $"item {indice}: contorno cortado a esquerda (esquerda {area.Left})");
                Assert.True(area.Right + 2 <= rolagem.ViewportWidth, $"item {indice}: contorno cortado a direita ({area.Right} de {rolagem.ViewportWidth})");
            }

            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Ctrl_D_alterna_uma_vez_so_com_o_foco_no_WPF_e_uma_vez_so_com_o_foco_no_viewer()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768);
            await m.AbrirLivroAsync(12);
            var ctrlD = m.Vista.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.D && k.Modifiers == ModifierKeys.Control).Command;

            // Foco no WPF: o KeyBinding marca uma vez (e a tecla nao chega ao ViewModel por outro caminho).
            Keyboard.Focus(m.Vista.BotaoVoltarDaBarra);
            ctrlD.Execute(null);
            await EsperarAsync(() => m.Vm.PaginaAtualMarcada, "Ctrl+D no WPF nao marcou");
            Assert.Equal(1, m.Marcadores.Chamadas);
            Assert.Equal([12], m.Marcadores.Paginas(m.Livro.Id));

            // Foco no viewer: so o caminho do viewer vale (o KeyBinding conferiria que o foco esta dentro do WebView2 e nao faria nada).
            var dentro = new Button { Focusable = true };
            m.Vista.PainelDoViewer.Children.Add(dentro);
            m.Atualizar();
            dentro.Focus();
            ctrlD.Execute(null); // se o WebView2 repassasse a tecla ao WPF, isto seria a segunda troca
            m.Viewer.Atalho("Ctrl+D"); // o caminho de verdade: o viewer manda o atalho ao ViewModel
            await EsperarAsync(() => !m.Vm.PaginaAtualMarcada, "Ctrl+D do viewer nao desmarcou");
            await Task.Delay(100);
            Assert.Equal(2, m.Marcadores.Chamadas);
            Assert.Empty(m.Marcadores.Paginas(m.Livro.Id));
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Erro_de_marcador_aparece_como_aviso_discreto_na_coluna_e_some_ao_dispensar_ou_ao_dar_certo()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, 97);
            await m.AbrirLivroAsync(112);
            Assert.Equal(Visibility.Collapsed, m.Vista.AvisoDoMarcador.Visibility);

            m.Marcadores.Recusar = () => Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.ArquivoAusente));
            Clicar5(m.Vista.BotaoDoMarcador);
            await EsperarAsync(() => m.Vm.ErroDeMarcador is not null, "o erro nao chegou");
            m.Atualizar();
            Assert.Equal(Visibility.Visible, m.Vista.AvisoDoMarcador.Visibility);
            Assert.Equal("Não deu para marcar a p. 112. Nada foi alterado; tente de novo.", string.Concat(((TextBlock)m.Vista.FindName("TextoDoAvisoDeMarcador")).Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text)));
            Assert.False(m.Vm.PaginaAtualMarcada);
            Assert.Equal(Visibility.Visible, m.Vista.PainelDoLeitor.Visibility); // nao bloqueia nada
            Assert.True(m.Vista.BotaoDoMarcador.IsEnabled);

            Clicar((Button)m.Vista.FindName("BotaoDispensarAviso"));
            m.Atualizar();
            Assert.Null(m.Vm.ErroDeMarcador);
            Assert.Equal(Visibility.Collapsed, m.Vista.AvisoDoMarcador.Visibility);

            Clicar5(m.Vista.BotaoDoMarcador);
            await EsperarAsync(() => m.Vm.ErroDeMarcador is not null, "o segundo erro nao chegou");
            m.Marcadores.Recusar = null;
            Clicar5(m.Vista.BotaoDoMarcador);
            await EsperarAsync(() => m.Vm.ErroDeMarcador is null && m.Vm.PaginaAtualMarcada, "dar certo nao limpou o aviso");
            m.Atualizar();
            Assert.Equal(Visibility.Collapsed, m.Vista.AvisoDoMarcador.Visibility);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void A_ordem_de_tabulacao_e_barra_depois_regua_depois_painel()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, 97, 103);
            await m.AbrirLivroAsync(112);
            m.Atualizar();

            var ordem = new List<string>();
            m.Vista.BotaoVoltarDaBarra.Focus();
            for (var i = 0; i < 12; i++)
            {
                ordem.Add(Descrever(Keyboard.FocusedElement));
                ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                if (ReferenceEquals(Keyboard.FocusedElement, m.Vista.BotaoVoltarDaBarra))
                {
                    break;
                }
            }

            // Barra (Voltar, campo da pagina, marcador, painel; o zoom so entra quando o viewer informa a escala: ver LeitorTecladoUiTests) ->
            // regua (uma parada so, nas marcas) -> painel (ir e excluir de cada item).
            Assert.Equal(
                ["Voltar", "CampoDaPagina", "CampoDeBusca", "BotaoMarcador", "BotaoPainel", "regua:p. 97, Marcador", "AbaMarcadores", "IrParaOMarcador", "ExcluirOMarcador", "IrParaOMarcador"],
                ordem.Take(10));
            await m.Vm.DisposeAsync();
        });
    }

    private static string Descrever(object? elemento) => elemento switch
    {
        MarcaDaReguaBotao marca => "regua:" + AutomationProperties.GetName(marca),
        Button { Name: "BotaoVoltar" } => "Voltar",
        FrameworkElement { Name: { Length: > 0 } nome } => nome,
        _ => elemento?.GetType().Name ?? "(nada)",
    };

    [Fact]
    public void Sem_busca_ativa_so_ha_o_campo_de_busca_e_nada_de_resultados_destaque_ou_nota_fora_do_painel_do_E3_3()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(3);
            var textos = Descendentes<TextBlock>(m.Vista).Where(t => t.IsVisible).Select(t => t.Text)
                .Concat(Descendentes<TextoEspacado>(m.Vista).Where(t => t.IsVisible).Select(t => t.Texto)).ToList();
            Assert.Single(textos, t => t == "Buscar neste livro"); // E5-4: so o campo da busca (placeholder); nada de aba ou linha de resultados
            Assert.DoesNotContain(textos, t => t.Contains("Nota nesta", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(textos, t => t is "Tudo" or "Resultados");
            Assert.Equal(["CampoDaPagina", "CampoDeBusca"], Descendentes<TextBox>(m.Vista).Select(c => c.Name).OrderBy(n => n)); // "Ir para a pagina" (E3-4) e "Buscar neste livro" (E5-4)
            await m.Vm.DisposeAsync();
        });
    }
}
