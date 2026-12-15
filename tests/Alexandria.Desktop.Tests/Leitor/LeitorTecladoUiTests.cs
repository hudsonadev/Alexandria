using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// E3-4, teclado e foco do Leitor em thread STA (sem WebView2; um botao dentro da area do viewer faz o papel dele): campo "Ir para a
/// pagina" (Ctrl+G), botoes de zoom, KeyBindings com um dono so, F6 e AutomationProperties. A janela fica fora da tela (Left = -20000).
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class LeitorTecladoUiTests
{
    private sealed class Montagem : IDisposable
    {
        private readonly Estante.Cenario _c = new();
        private readonly Window _janela;

        public Montagem(double largura = 1280, double altura = 768, bool comViewer = true, params int[] marcados)
        {
            var registro = new Registro();
            Salvar = new SalvarEmMemoria(registro);
            Marcadores = new MarcadoresEmMemoria(registro);
            Abrir = new AbrirEmMemoria(Salvar, Marcadores);
            Viewer = new ViewerFalso(registro);
            Vm = new LeitorViewModel(Abrir, Salvar, Marcadores, Marcadores, new JanelaFalsa(registro, Viewer), new ShellFalso(registro), new RelogioManual(), NullLoggerFactory.Instance);
            Vista = new LeitorView { DataContext = Vm, Width = largura, Height = altura };
            if (comViewer)
            {
                // O WebView2 de mentira: algo focavel dentro da area do viewer (NoViewer = IsKeyboardFocusWithin da area).
                DentroDoViewer = new Button { Focusable = true, Name = "ViewerDeMentira" };
                Vista.PainelDoViewer.Children.Add(DentroDoViewer);
            }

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

        public SalvarEmMemoria Salvar { get; }

        public MarcadoresEmMemoria Marcadores { get; }

        public AbrirEmMemoria Abrir { get; }

        public ViewerFalso Viewer { get; }

        public LeitorViewModel Vm { get; }

        public LeitorView Vista { get; }

        public Button? DentroDoViewer { get; }

        public Alexandria.Domain.Livro Livro { get; }

        public TextBox Campo => Vista.CampoDaPaginaDoLeitor;

        public async Task AbrirLivroAsync(int pagina = 112, ZoomDoViewer? zoom = null)
        {
            await Vm.AbrirAsync(Livro.Id);
            Viewer.Mudou(pagina, 0, zoom ?? new ZoomDoViewer(ModoDeZoomDoViewer.Ajustar, 1.0));
            for (var i = 0; i < 200 && Vm.PaginaAtual != pagina; i++)
            {
                await Task.Delay(10);
            }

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

    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    private static async Task EsperarAsync(Func<bool> condicao, string motivo)
    {
        for (var i = 0; i < 300 && !condicao(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condicao(), motivo);
    }

    private static void Pressionar(UIElement alvo, Key tecla) =>
        alvo.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(alvo)!, 0, tecla) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    private static void Clicar(Button botao) =>
        ((IInvokeProvider)new ButtonAutomationPeer(botao).GetPattern(PatternInterface.Invoke)!).Invoke();

    private static ICommand Atalho(LeitorView v, Key tecla, ModifierKeys mod) =>
        v.InputBindings.OfType<KeyBinding>().First(k => k.Key == tecla && k.Modifiers == mod).Command;

    // ---------- Ctrl+G: campo "Ir para a pagina" ----------

    [Fact]
    public void Ctrl_G_do_viewer_foca_o_campo_com_a_pagina_atual_selecionada_e_um_KeyBinding_com_foco_no_viewer_nao_faz_nada()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(112);
            m.DentroDoViewer!.Focus();
            Assert.Equal("112", m.Campo.Text);

            // Um dono: com o foco no viewer o KeyBinding do WPF nao age (o WebView2 pode repassar a tecla); o atalho que o viewer manda vale.
            Atalho(m.Vista, Key.G, ModifierKeys.Control).Execute(null);
            m.Atualizar();
            Assert.False(m.Campo.IsKeyboardFocused);

            m.Viewer.Atalho("Ctrl+G");
            await EsperarAsync(() => m.Campo.IsKeyboardFocused, "o Ctrl+G do viewer nao focou o campo");
            Assert.Equal("112", m.Campo.Text);
            Assert.Equal("112", m.Campo.SelectedText);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Ctrl_G_pelo_KeyBinding_com_o_foco_no_WPF_foca_o_campo()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(7);
            m.Vista.BotaoVoltarDaBarra.Focus();

            Atalho(m.Vista, Key.G, ModifierKeys.Control).Execute(null);
            await EsperarAsync(() => m.Campo.IsKeyboardFocused, "o KeyBinding de Ctrl+G nao focou o campo");
            Assert.Equal("7", m.Campo.SelectedText);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Numero_valido_mais_Enter_vai_a_pagina_e_devolve_o_foco_ao_viewer()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(112);
            m.Viewer.Atalho("Ctrl+G");
            await EsperarAsync(() => m.Campo.IsKeyboardFocused, "campo sem foco");

            m.Campo.Text = " 200 ";
            Pressionar(m.Campo, Key.Enter);
            await EsperarAsync(() => m.Viewer.PaginasPedidas.Count == 1, "o Enter nao pediu a pagina ao viewer");
            Assert.Equal([200], m.Viewer.PaginasPedidas);
            await EsperarAsync(() => m.DentroDoViewer!.IsKeyboardFocused, "o foco nao voltou ao viewer");
            Assert.False(m.Vista.TemErroDoCampo);
            m.Viewer.Mudou(200); // o viewer confirma a posicao: a barra mostra a pagina nova
            await EsperarAsync(() => m.Campo.Text == "200", "o campo nao mostrou a pagina nova");
            await m.Vm.DisposeAsync();
        });
    }

    [Theory]
    [InlineData("abc", "Digite uma página de 1 a 340")]
    [InlineData("", "Digite uma página de 1 a 340")]
    [InlineData("12,5", "Digite uma página de 1 a 340")]
    [InlineData("0", "Digite uma página de 1 a 340")]
    [InlineData("341", "Digite uma página de 1 a 340")]
    [InlineData("-3", "Digite uma página de 1 a 340")]
    public void Texto_invalido_ou_fora_do_livro_mostra_o_erro_ao_lado_mantem_o_foco_e_nao_toca_no_viewer(string digitado, string esperado)
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(112);
            m.Viewer.Atalho("Ctrl+G");
            await EsperarAsync(() => m.Campo.IsKeyboardFocused, "campo sem foco");

            m.Campo.Text = digitado;
            Pressionar(m.Campo, Key.Enter);
            await EsperarAsync(() => m.Vista.TemErroDoCampo, "o erro nao apareceu");
            m.Atualizar();

            Assert.Equal(esperado, m.Vista.TextoDoErroDoCampo.Text);
            Assert.Equal(Visibility.Visible, m.Vista.TextoDoErroDoCampo.Visibility);
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(m.Vista.TextoDoErroDoCampo));
            Assert.True(m.Campo.IsKeyboardFocused); // fica no campo para digitar de novo
            Assert.Empty(m.Viewer.PaginasPedidas);

            // Digitar de novo limpa o erro.
            m.Campo.Text = "12";
            Assert.False(m.Vista.TemErroDoCampo);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Esc_no_campo_cancela_devolve_o_foco_ao_viewer_e_nao_volta_a_Estante()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(112);
            m.Viewer.Atalho("Ctrl+G");
            await EsperarAsync(() => m.Campo.IsKeyboardFocused, "campo sem foco");
            m.Campo.Text = "999";
            Pressionar(m.Campo, Key.Enter);
            await EsperarAsync(() => m.Vista.TemErroDoCampo, "o erro nao apareceu");

            Pressionar(m.Campo, Key.Escape);
            await EsperarAsync(() => m.DentroDoViewer!.IsKeyboardFocused, "o Esc nao devolveu o foco ao viewer");
            Assert.Equal("112", m.Campo.Text);
            Assert.False(m.Vista.TemErroDoCampo);
            Assert.Null(m.Vm.ErroDaPaginaDigitada);
            Assert.Equal(EstadoDoLeitor.Lendo, m.Vm.Estado); // o Esc do campo nao e o Esc de voltar
            Assert.Empty(m.Viewer.PaginasPedidas);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Sair_do_campo_sem_confirmar_restaura_a_pagina_atual()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(112);
            m.Viewer.Atalho("Ctrl+G");
            await EsperarAsync(() => m.Campo.IsKeyboardFocused, "campo sem foco");
            m.Campo.Text = "55";

            m.Vista.BotaoVoltarDaBarra.Focus();
            m.Atualizar();
            Assert.Equal("112", m.Campo.Text);
            Assert.Empty(m.Viewer.PaginasPedidas);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Com_o_campo_em_edicao_a_rolagem_do_viewer_nao_apaga_o_que_a_pessoa_digita()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(112);
            m.Viewer.Atalho("Ctrl+G");
            await EsperarAsync(() => m.Campo.IsKeyboardFocused, "campo sem foco");
            m.Campo.Text = "20";

            m.Viewer.Mudou(113);
            await EsperarAsync(() => m.Vm.PaginaAtual == 113, "a pagina nova nao chegou");
            m.Atualizar();
            Assert.Equal("20", m.Campo.Text);
            await m.Vm.DisposeAsync();
        });
    }

    // ---------- zoom na barra ----------

    [Fact]
    public void Botoes_de_zoom_usam_os_comandos_do_ViewModel_mostram_o_zoom_e_devolvem_o_foco_ao_viewer_ao_clicar_com_o_mouse()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(5, ZoomDoViewer.ComFator(1.0));
            Assert.Equal("100%", ((TextBlock)m.Vista.FindName("IndicadorDeZoom")).Text);
            Assert.Same(m.Vm.ZoomMaisCommand, m.Vista.BotaoDeZoomMais.Command);
            Assert.Same(m.Vm.ZoomMenosCommand, m.Vista.BotaoDeZoomMenos.Command);
            Assert.Same(m.Vm.AjustarALarguraCommand, m.Vista.BotaoDoTextoDoZoom.Command);

            Clicar(m.Vista.BotaoDeZoomMais);
            await EsperarAsync(() => m.Viewer.ZoomsPedidos.Count == 1, "o + nao pediu zoom");
            Assert.Equal(ZoomDoViewer.ComFator(1.1), m.Viewer.ZoomsPedidos[0]);
            Clicar(m.Vista.BotaoDeZoomMenos);
            await EsperarAsync(() => m.Viewer.ZoomsPedidos.Count == 2, "o - nao pediu zoom");
            Assert.Equal(ZoomDoViewer.ComFator(1.0), m.Viewer.ZoomsPedidos[1]); // o ViewModel parte do ultimo fator pedido (1,1), nao do informado

            // Ctrl+0 pelo texto do zoom: so volta ao "ajustar" se nao estiver nele; aqui esta em fator.
            Clicar(m.Vista.BotaoDoTextoDoZoom);
            await EsperarAsync(() => m.Viewer.ZoomsPedidos.Count == 3, "o texto do zoom nao ajustou");
            Assert.Equal(ZoomDoViewer.AjustarALargura, m.Viewer.ZoomsPedidos[2]);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void O_zoom_some_da_barra_abaixo_de_1100_e_o_campo_da_pagina_fica()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1050);
            await m.AbrirLivroAsync(5, ZoomDoViewer.ComFator(1.0));
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)m.Vista.FindName("GrupoDoZoom")).Visibility);
            Assert.Equal(Visibility.Visible, ((FrameworkElement)m.Vista.FindName("GrupoDaPagina")).Visibility);
            Assert.False(m.Vista.BotaoDeZoomMais.IsVisible);
            await m.Vm.DisposeAsync();
        });
    }

    [Theory]
    [InlineData(Key.OemPlus, ModifierKeys.Control, 1.1)]
    [InlineData(Key.OemPlus, ModifierKeys.Control | ModifierKeys.Shift, 1.1)]
    [InlineData(Key.Add, ModifierKeys.Control, 1.1)]
    [InlineData(Key.OemMinus, ModifierKeys.Control, 0.9)]
    [InlineData(Key.Subtract, ModifierKeys.Control, 0.9)]
    public void Atalhos_de_zoom_com_o_foco_no_WPF_valem_uma_vez_e_com_o_foco_no_viewer_so_o_atalho_do_viewer_vale(Key tecla, ModifierKeys modificadores, double esperado)
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(5, ZoomDoViewer.ComFator(1.0));
            var comando = Atalho(m.Vista, tecla, modificadores);

            m.Vista.BotaoVoltarDaBarra.Focus();
            comando.Execute(null);
            await EsperarAsync(() => m.Viewer.ZoomsPedidos.Count == 1, "o KeyBinding nao deu o passo");
            Assert.Equal(ZoomDoViewer.ComFator(esperado), m.Viewer.ZoomsPedidos[0]);

            m.DentroDoViewer!.Focus();
            comando.Execute(null); // o WebView2 repassando a tecla: nao conta
            await Task.Delay(80);
            Assert.Single(m.Viewer.ZoomsPedidos);

            m.Viewer.Atalho(esperado > 1 ? "Ctrl++" : "Ctrl+-"); // o caminho de verdade com o foco no viewer
            await EsperarAsync(() => m.Viewer.ZoomsPedidos.Count == 2, "o atalho do viewer nao deu o passo");
            await m.Vm.DisposeAsync();
        });
    }

    [Theory]
    [InlineData(Key.D0)]
    [InlineData(Key.NumPad0)]
    public void Ctrl_0_ajusta_a_largura_com_o_foco_no_WPF(Key tecla)
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(5, ZoomDoViewer.ComFator(1.5));
            m.Vista.BotaoVoltarDaBarra.Focus();
            Atalho(m.Vista, tecla, ModifierKeys.Control).Execute(null);
            await EsperarAsync(() => m.Viewer.ZoomsPedidos.Count == 1, "Ctrl+0 nao ajustou");
            Assert.Equal(ZoomDoViewer.AjustarALargura, m.Viewer.ZoomsPedidos[0]);
            await m.Vm.DisposeAsync();
        });
    }

    // ---------- foco ----------

    [Fact]
    public void A_ordem_de_tabulacao_da_barra_e_voltar_campo_zoom_marcador_painel_e_a_regua_vem_depois()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, false, 97);
            await m.AbrirLivroAsync(112, ZoomDoViewer.ComFator(1.0));
            string Nome(object? e) => e switch
            {
                Button { Name: "BotaoVoltar" } => "Voltar",
                Alexandria.Desktop.Controles.MarcaDaReguaBotao => "regua",
                FrameworkElement { Name: { Length: > 0 } n } => n,
                _ => e?.GetType().Name ?? "(nada)",
            };

            var ordem = new List<string>();
            m.Vista.BotaoVoltarDaBarra.Focus();
            for (var i = 0; i < 9; i++)
            {
                ordem.Add(Nome(Keyboard.FocusedElement));
                ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            }

            Assert.Equal(["Voltar", "CampoDaPagina", "BotaoZoomMenos", "BotaoDoZoom", "BotaoZoomMais", "CampoDeBusca", "BotaoMarcador", "BotaoPainel", "regua"], ordem);

            // E de volta, sem armadilha: Shift+Tab percorre o caminho inverso ate o Voltar.
            var volta = new List<string>();
            for (var i = 0; i < 9; i++)
            {
                ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous));
                volta.Add(Nome(Keyboard.FocusedElement));
            }

            Assert.Equal(["regua", "BotaoPainel", "BotaoMarcador", "CampoDeBusca", "BotaoZoomMais", "BotaoDoZoom", "BotaoZoomMenos", "CampoDaPagina", "Voltar"], volta);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Ao_abrir_o_livro_o_foco_vai_ao_viewer()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.Vm.AbrirAsync(m.Livro.Id);
            await EsperarAsync(() => m.DentroDoViewer!.IsKeyboardFocused, "o foco nao foi ao viewer ao abrir o livro");
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void F6_percorre_barra_pagina_regua_painel_e_Shift_F6_volta_pulando_o_que_nao_tem_o_que_focar()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, true, 97, 103);
            await m.AbrirLivroAsync(112);
            m.DentroDoViewer!.Focus();
            var f6 = Atalho(m.Vista, Key.F6, ModifierKeys.None);
            var shiftF6 = Atalho(m.Vista, Key.F6, ModifierKeys.Shift);

            string Regiao() =>
                m.Vista.BarraDoLeitor.IsKeyboardFocusWithin ? "barra"
                : m.DentroDoViewer.IsKeyboardFocused ? "pagina"
                : m.Vista.ReguaDoLeitor.IsKeyboardFocusWithin ? "regua"
                : m.Vista.PainelDoLeitor.IsKeyboardFocusWithin ? "painel" : "?";

            // Do viewer (o atalho que ele manda) para a regiao seguinte; o viewer nao enxerga o foco do WPF, entao diz de onde vem.
            m.Viewer.Atalho("F6");
            await EsperarAsync(() => Regiao() == "regua", "do viewer, F6 deveria ir a regua");

            f6.Execute(null);
            await EsperarAsync(() => Regiao() == "painel", "F6 da regua deveria ir ao painel");
            f6.Execute(null);
            await EsperarAsync(() => Regiao() == "barra", "F6 do painel deveria voltar a barra (em volta)");
            Assert.True(m.Vista.CampoDaPaginaDoLeitor.IsKeyboardFocused, "a primeira entrada na barra vai ao campo da pagina (LEITOR-ERROS 5)");
            f6.Execute(null);
            await EsperarAsync(() => Regiao() == "pagina", "F6 da barra deveria ir a pagina");

            // Para tras.
            m.Vista.BotaoVoltarDaBarra.Focus();
            shiftF6.Execute(null);
            await EsperarAsync(() => Regiao() == "painel", "Shift+F6 da barra deveria ir ao painel (em volta)");
            shiftF6.Execute(null);
            await EsperarAsync(() => Regiao() == "regua", "Shift+F6 do painel deveria ir a regua");
            shiftF6.Execute(null);
            await EsperarAsync(() => Regiao() == "pagina", "Shift+F6 da regua deveria ir a pagina");

            // Com o foco no viewer o KeyBinding do WPF nao conta (o viewer manda o proprio F6).
            f6.Execute(null);
            await Task.Delay(60);
            Assert.Equal("pagina", Regiao());
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void F6_pula_a_regua_sem_marcas_e_o_painel_fechado()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1280, 768, true);
            await m.AbrirLivroAsync(112);
            m.Vista.AlternarPainelCommand.Execute(null); // fecha a coluna fixa
            m.Atualizar();
            Assert.False(m.Vista.PainelAberto);
            m.DentroDoViewer!.Focus();

            m.Viewer.Atalho("F6");
            await EsperarAsync(() => m.Vista.CampoDaPaginaDoLeitor.IsKeyboardFocused, "sem regua nem painel, F6 deveria ir direto a barra, no campo da pagina (primeira vez)");
            Atalho(m.Vista, Key.F6, ModifierKeys.None).Execute(null);
            await EsperarAsync(() => m.DentroDoViewer.IsKeyboardFocused, "F6 da barra deveria ir a pagina");
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Fechar_a_gaveta_devolve_o_foco_ao_viewer_quando_o_F9_veio_do_viewer()
    {
        Sta(async () =>
        {
            using var m = new Montagem(1100, 768, true, 97);
            await m.AbrirLivroAsync(112);
            m.DentroDoViewer!.Focus();
            m.Viewer.Atalho("F9");
            await EsperarAsync(() => m.Vista.BotaoFecharDaGaveta.IsKeyboardFocused, "a gaveta nao recebeu o foco");
            Atalho(m.Vista, Key.Escape, ModifierKeys.None).Execute(null);
            await EsperarAsync(() => m.DentroDoViewer.IsKeyboardFocused, "fechar a gaveta nao devolveu o foco ao viewer");
            await m.Vm.DisposeAsync();
        });
    }

    // ---------- AutomationProperties ----------

    [Fact]
    public void Campo_e_botoes_da_barra_tem_nome_acessivel_atalho_e_dica()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync(112, ZoomDoViewer.ComFator(1.25));

            Assert.Equal("Ir para a página", AutomationProperties.GetName(m.Campo));
            Assert.Equal("Ctrl+G", AutomationProperties.GetAcceleratorKey(m.Campo));
            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetHelpText(m.Campo)));
            Assert.Contains("Ctrl+G", m.Campo.ToolTip?.ToString());
            Assert.True(m.Campo.Focusable);
            Assert.Equal("Diminuir zoom", AutomationProperties.GetName(m.Vista.BotaoDeZoomMenos));
            Assert.Equal("Aumentar zoom", AutomationProperties.GetName(m.Vista.BotaoDeZoomMais));
            Assert.Equal("Zoom 125%", AutomationProperties.GetName(m.Vista.BotaoDoTextoDoZoom));
            Assert.Equal("Ajustar à largura", AutomationProperties.GetHelpText(m.Vista.BotaoDoTextoDoZoom));
            Assert.Equal("Ctrl+-", AutomationProperties.GetAcceleratorKey(m.Vista.BotaoDeZoomMenos));
            Assert.Equal("Ctrl++", AutomationProperties.GetAcceleratorKey(m.Vista.BotaoDeZoomMais));
            Assert.Equal("Ctrl+0", AutomationProperties.GetAcceleratorKey(m.Vista.BotaoDoTextoDoZoom));
            Assert.Equal("Total de páginas: 340", AutomationProperties.GetName((TextBlock)m.Vista.FindName("IndicadorDoTotal")));

            // O peer expõe o campo como edicao com o valor da pagina (leitor de tela le "Ir para a pagina, 112").
            var peer = UIElementAutomationPeer.CreatePeerForElement(m.Campo);
            Assert.Equal(AutomationControlType.Edit, peer.GetAutomationControlType());
            Assert.Equal("112", ((IValueProvider)peer.GetPattern(PatternInterface.Value)!).Value);
            await m.Vm.DisposeAsync();
        });
    }
}
