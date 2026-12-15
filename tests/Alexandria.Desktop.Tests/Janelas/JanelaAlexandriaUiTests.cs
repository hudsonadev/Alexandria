using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Janelas;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Estante;

namespace Alexandria.Desktop.Tests.Janelas;

/// <summary>Barra de titulo propria e janelas de partida em thread STA (PARTIDA.md secoes 4, 6 e 10; DEC-026).</summary>
[Collection(ColecaoWpf.Nome)]
public sealed class JanelaAlexandriaUiTests
{
    private static void Sta(Action acao) => RegistroDeServicosTests.EmThreadSta(acao);

    private static MainWindow Principal(Cenario c)
    {
        var janela = Alexandria.Desktop.Tests.Leitor.PilhaDoLeitor.JanelaPrincipal(c.Estante);
        janela.ApplyTemplate();
        return janela;
    }

    private static T Parte<T>(Control janela, string nome) where T : class =>
        (janela.Template.FindName(nome, janela) as T) ?? throw new InvalidOperationException("Parte do template ausente: " + nome);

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

    /// <summary>
    /// Mostra a janela fora da tela (como as capturas) para o WPF medir e organizar de verdade; uma Window sem HWND nao faz layout.
    /// Fecha ao fim, mesmo se o teste falhar.
    /// </summary>
    private static void Mostrar(Window janela, Action<Window> aoVivo)
    {
        janela.Left = -20000;
        janela.Top = 0;
        janela.ShowInTaskbar = false;
        JanelasDeTeste.Mostrar(janela);
        try
        {
            janela.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            janela.UpdateLayout();
            aoVivo(janela);
        }
        finally
        {
            janela.Close();
        }
    }

    [Fact]
    public void A_janela_principal_usa_o_WindowChrome_validado_no_spike()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var janela = Principal(c);

            var chrome = WindowChrome.GetWindowChrome(janela);

            Assert.NotNull(chrome);
            Assert.Equal(32, chrome.CaptionHeight);
            Assert.Equal(new Thickness(6), chrome.ResizeBorderThickness);
            Assert.Equal(new Thickness(1), chrome.GlassFrameThickness); // 0 perderia a sombra do Windows 10
            Assert.Equal(new CornerRadius(0), chrome.CornerRadius);
            Assert.False(chrome.UseAeroCaptionButtons);
            Assert.Equal(WindowStyle.SingleBorderWindow, janela.WindowStyle); // mantem Alt+Espaco e Snap
            Assert.Equal(((SolidColorBrush)janela.FindResource("Noite")).Color, ((SolidColorBrush)janela.Background).Color);
        });
    }

    [Fact]
    public void Os_tres_botoes_tem_46_por_32_nome_acessivel_e_ficam_fora_do_Tab()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            Mostrar(Principal(c), janela =>
            {
                var esperados = new[] { ("BotaoMinimizar", "Minimizar"), ("BotaoMaximizar", "Maximizar"), ("BotaoFechar", "Fechar") };
                foreach (var (parte, nome) in esperados)
                {
                    var botao = Parte<Button>((Control)janela, parte);
                    Assert.Equal(46, botao.ActualWidth, 0.5); // o arredondamento de layout pode dar 46,4 DIP a 125%
                    Assert.Equal(32, botao.ActualHeight, 0.5);
                    Assert.Equal(nome, AutomationProperties.GetName(botao));
                    Assert.False(botao.Focusable);
                    Assert.False(botao.IsTabStop);
                    Assert.True(WindowChrome.GetIsHitTestVisibleInChrome(botao), nome); // senao o clique viraria "arrastar"
                }

                var restaurar = Parte<Button>((Control)janela, "BotaoRestaurar");
                Assert.Equal("Restaurar", AutomationProperties.GetName(restaurar));
                Assert.Equal(Visibility.Collapsed, restaurar.Visibility);
                Assert.False(restaurar.IsTabStop);
                Assert.Equal(32, Parte<Grid>((Control)janela, "Faixa").ActualHeight, 0.5);
            });
        });
    }

    [Fact]
    public void Os_botoes_ficam_a_direita_e_o_resto_da_faixa_e_de_arrastar()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            Mostrar(Principal(c), janela =>
            {
                var fechar = Parte<Button>((Control)janela, "BotaoFechar");
                var posicao = fechar.TransformToAncestor(janela).Transform(new Point(0, 0));

                Assert.Equal(janela.ActualWidth - 1 - 46, posicao.X, 0.5); // 1 px da borda de 1 px
                Assert.Equal(1, posicao.Y, 0.3); // 1 px de dispositivo (0,8 DIP a 125%)
            });
        });
    }

    private static IEnumerable<T> NoGlifo<T>(Control janela, string botao) where T : UIElement =>
        ((Panel)Parte<Button>(janela, botao).Content).Children.OfType<T>();

    [Fact]
    public void Glifos_sao_retangulos_de_1_DIP_com_snap_e_o_X_do_Fechar_e_um_Path()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var janela = Principal(c);

            var minimizar = NoGlifo<Rectangle>(janela, "BotaoMinimizar").ToList();
            var linha = Assert.Single(minimizar);
            Assert.Equal((10, 1), (linha.Width, linha.Height));
            Assert.Equal(5, linha.Margin.Top); // y = 5 dentro da caixa de 10 x 10

            var maximizar = NoGlifo<Rectangle>(janela, "BotaoMaximizar").ToList();
            Assert.Equal(4, maximizar.Count);
            Assert.All(maximizar, r => Assert.True(r.Width == 1 || r.Height == 1));

            var restaurar = NoGlifo<Rectangle>(janela, "BotaoRestaurar").ToList();
            Assert.Equal(6, restaurar.Count);
            Assert.All(restaurar, r => Assert.True(r.Width == 1 || r.Height == 1));

            Assert.All(minimizar.Concat(maximizar).Concat(restaurar), r =>
            {
                Assert.True(r.SnapsToDevicePixels);
                Assert.True(r.UseLayoutRounding);
            });

            var x = Assert.Single(NoGlifo<System.Windows.Shapes.Path>(janela, "BotaoFechar"));
            Assert.Equal(1, x.StrokeThickness);
            Assert.Empty(NoGlifo<Rectangle>(janela, "BotaoFechar"));
            Assert.Equal(10, ((Panel)Parte<Button>(janela, "BotaoFechar").Content).Width);
        });
    }

    [Fact]
    public void Glifo_em_repouso_e_tinta2_e_o_pintado_vem_da_cor_do_botao()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            Mostrar(Principal(c), j =>
            {
                var janela = (Control)j;
                var botao = Parte<Button>(janela, "BotaoMinimizar");

                var tinta2 = ((SolidColorBrush)janela.FindResource("Tinta2")).Color;
                Assert.Equal(tinta2, ((SolidColorBrush)botao.Foreground).Color);
                var linha = Assert.Single(NoGlifo<Rectangle>(janela, "BotaoMinimizar"));
                Assert.Equal(tinta2, ((SolidColorBrush)linha.Fill).Color);
            });
        });
    }

    [Fact]
    public void Estados_dos_botoes_seguem_a_secao_4()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var janela = Principal(c);
            Color Cor(string chave) => ((SolidColorBrush)janela.FindResource(chave)).Color;
            Color Do(object valor) => ((SolidColorBrush)valor).Color;

            object? Valor(Style estilo, string propriedade, DependencyProperty gatilho)
            {
                var propriedadeDoSetter = propriedade == "Background" ? Control.BackgroundProperty : Control.ForegroundProperty;
                foreach (var t in estilo.Triggers.OfType<Trigger>().Where(t => t.Property == gatilho))
                {
                    return t.Setters.OfType<Setter>().FirstOrDefault(s => s.Property == propriedadeDoSetter)?.Value;
                }

                return null;
            }

            var comum = (Style)janela.FindResource("BotaoDeJanela");
            Assert.Equal(Cor("Linha"), Do(Valor(comum, "Background", UIElement.IsMouseOverProperty)!));
            Assert.Equal(Cor("Marmore"), Do(Valor(comum, "Foreground", UIElement.IsMouseOverProperty)!));
            Assert.Equal(Cor("Pedra"), Do(Valor(comum, "Background", System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty)!));
            Assert.Equal(Cor("Marmore"), Do(Valor(comum, "Foreground", System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty)!));
            // Janela inativa: glifo tinta3.
            var inativa = comum.Triggers.OfType<DataTrigger>().Single();
            Assert.Equal(Cor("Tinta3"), Do(inativa.Setters.OfType<Setter>().Single().Value));

            var fechar = (Style)janela.FindResource("BotaoDeJanelaFechar");
            Assert.Equal(Cor("Terracota"), Do(Valor(fechar, "Background", UIElement.IsMouseOverProperty)!));
            Assert.Equal(Cor("OuroTinta"), Do(Valor(fechar, "Foreground", UIElement.IsMouseOverProperty)!));
            Assert.Equal(Color.FromRgb(0xBF, 0x6A, 0x50), Do(Valor(fechar, "Background", System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty)!));
            Assert.Equal(Cor("OuroTinta"), Do(Valor(fechar, "Foreground", System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty)!));
        });
    }

    [Fact]
    public void Maximizada_a_margem_e_2x_a_borda_de_redimensionar_e_o_botao_vira_Restaurar()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var janela = Principal(c);

            janela.WindowState = WindowState.Maximized;
            janela.ApplyTemplate();

            var raiz = Parte<Border>(janela, "Raiz");
            Assert.Equal(MargensDaJanela.Maximizada, raiz.Margin);
            Assert.Equal(new Thickness(0), raiz.BorderThickness); // a borda de 1 px some
            Assert.Equal(Visibility.Collapsed, Parte<Button>(janela, "BotaoMaximizar").Visibility);
            Assert.Equal(Visibility.Visible, Parte<Button>(janela, "BotaoRestaurar").Visibility);

            janela.WindowState = WindowState.Normal;
            Assert.Equal(new Thickness(0), raiz.Margin);
            Assert.Equal(new Thickness(1), raiz.BorderThickness);
            Assert.Equal(Visibility.Visible, Parte<Button>(janela, "BotaoMaximizar").Visibility);
        });
    }

    [Theory]
    [InlineData(1.0, 8.0)]
    [InlineData(1.25, 7.2)]
    [InlineData(1.5, 6.666666666666667)]
    public void A_margem_de_maximizada_e_a_moldura_mais_o_enchimento_em_DIP(double escala, double esperado)
    {
        // Medido no app real: 8 px a 100% (4+4) e 9 px a 125% (4+5). A conta antiga (2 x WindowResizeBorderThickness) dava 8 px a 125%.
        var px = escala == 1.0 ? 8.0 : escala == 1.25 ? 9.0 : 10.0;
        var m = MargensDaJanela.Calcular(4, 4, px - 4, escala);
        Assert.Equal(esperado, m.Left, 6);
        Assert.Equal(esperado, m.Top, 6);
    }

    [Fact]
    public void A_conta_da_margem_dobra_a_borda_do_sistema()
    {
        var margem = MargensDaJanela.Calcular(new Thickness(3.2, 3.2, 3.2, 3.2)); // 125% no Windows 10

        Assert.Equal(new Thickness(6.4, 6.4, 6.4, 6.4), margem);
        Assert.Equal(new Thickness(2, 4, 6, 8), MargensDaJanela.Calcular(new Thickness(1, 2, 3, 4)));
    }

    [Fact]
    public void O_conteudo_pode_ser_afastado_6_px_para_um_WebView2()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var principal = Principal(c);
            Assert.Equal(6, JanelaAlexandria.AfastamentoDoWebView2);
            Assert.Equal(new Thickness(0), principal.AfastamentoDoConteudo); // a Estante vai de ponta a ponta (G3)

            principal.AfastamentoDoConteudo = new Thickness(JanelaAlexandria.AfastamentoDoWebView2);
            Mostrar(principal, janela =>
            {
                var apresentador = Descendentes<ContentPresenter>(janela).First(p => p.Content is Grid g && g.Children.OfType<Alexandria.Desktop.Views.EstanteView>().Any());
                Assert.Equal(new Thickness(6), apresentador.Margin);
                Assert.Equal(janela.ActualWidth - 2 - 12, ((FrameworkElement)apresentador.Content).ActualWidth, 0.5);
            });
        });
    }

    [Fact]
    public void O_tamanho_minimo_da_area_util_e_1024_por_700_abaixo_da_faixa()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            Mostrar(Principal(c), janela =>
            {
                var estante = (FrameworkElement)janela.Content;
                // Moldura propria: 2 px de borda na largura; 32 + 2 px na altura. A area util (a Estante) e 1024 x 700.
                Assert.Equal(1024 + 2, janela.MinWidth, 0.5);
                Assert.Equal(700 + 32 + 2, janela.MinHeight, 0.5);
                Assert.Equal(janela.ActualWidth - 2, estante.ActualWidth, 0.5);
                Assert.Equal(janela.ActualHeight - 34, estante.ActualHeight, 0.5);
            });
        });
    }

    // ---- Janelas de partida --------------------------------------------------------------------------------------------

    private static JanelaDePartida Partida(MotivoDaFalhaDePartida motivo, out JanelaDePartidaViewModel vm)
    {
        var modelo = TextosDePartida.Para(new FalhaDePartida(motivo, @"C:\logs", null, "1.0.0"));
        vm = new JanelaDePartidaViewModel(modelo, new AreaDeTransferenciaVazia(), new ExploradorFalso(), new DespachanteImediato(), TimeProvider.System);
        var janela = new JanelaDePartida(vm);
        janela.ApplyTemplate();
        return janela;
    }

    private sealed class AreaDeTransferenciaVazia : Alexandria.Desktop.Servicos.IAreaDeTransferencia
    {
        public bool CopiarTexto(string texto) => true;
    }

    [Fact]
    public void Toda_janela_de_partida_abre_com_a_faixa_pequena_so_com_Fechar_e_a_marca()
    {
        Sta(() =>
        {
            foreach (var motivo in Enum.GetValues<MotivoDaFalhaDePartida>())
            {
                var janela = Partida(motivo, out _);

                Assert.True(janela.Pequena, motivo.ToString());
                Assert.Equal(ResizeMode.NoResize, janela.ResizeMode);
                Assert.Equal(SizeToContent.Height, janela.SizeToContent);
                Assert.True(janela.ShowInTaskbar);
                Assert.Equal(WindowStartupLocation.CenterScreen, janela.WindowStartupLocation);
                Assert.Equal(Visibility.Visible, Parte<Button>(janela, "BotaoFechar").Visibility);
                Assert.Equal(Visibility.Collapsed, Parte<Button>(janela, "BotaoMinimizar").Visibility);
                Assert.Equal(Visibility.Collapsed, Parte<Button>(janela, "BotaoMaximizar").Visibility);
                Assert.Equal(Visibility.Collapsed, Parte<Button>(janela, "BotaoRestaurar").Visibility);
                Assert.Equal(Visibility.Visible, Parte<StackPanel>(janela, "Marca").Visibility);
                Assert.Equal(((SolidColorBrush)janela.FindResource("Pedra")).Color, ((SolidColorBrush)janela.Background).Color);
                Assert.Contains(Descendentes<TextoEspacado>(janela), t => t.Texto == "Alexandria");
            }
        });
    }

    [Theory]
    [InlineData(MotivoDaFalhaDePartida.WebView2Ausente, 480)]
    [InlineData(MotivoDaFalhaDePartida.BancoEmUso, 480)]
    [InlineData(MotivoDaFalhaDePartida.SegundaInstanciaSemResposta, 400)]
    public void A_largura_e_480_e_400_na_segunda_instancia(MotivoDaFalhaDePartida motivo, double largura)
    {
        Sta(() =>
        {
            var janela = Partida(motivo, out _);

            Assert.Equal(largura, janela.Width);
        });
    }

    private static Button Nomeado(Window janela, string nome) => (Button)janela.FindName(nome);

    private static void ComPartida(MotivoDaFalhaDePartida motivo, Action<JanelaDePartida, JanelaDePartidaViewModel> verifica)
    {
        var janela = Partida(motivo, out var vm);
        Mostrar(janela, _ => verifica(janela, vm)); // as ligacoes (Binding) so se ativam com a janela aberta
    }

    [Fact]
    public void Janela_do_WebView2_tem_campo_selecionavel_Copiar_como_principal_e_foco_nele()
    {
        Sta(() => ComPartida(MotivoDaFalhaDePartida.WebView2Ausente, (janela, vm) =>
        {
            var copiar = Nomeado(janela, "BotaoCopiar");
            var sair = Nomeado(janela, "BotaoSaida");
            Assert.True(copiar.IsDefault);
            Assert.True(sair.IsCancel);
            Assert.True(FocoInicial.GetAtivo(copiar));
            Assert.False(FocoInicial.GetAtivo(sair));
            Assert.Equal(Visibility.Visible, copiar.Visibility);
            Assert.Equal("Copiar endereço", copiar.Content);
            Assert.Equal(Visibility.Collapsed, Nomeado(janela, "BotaoLogs").Visibility);
            Assert.Equal(vm.Titulo, AutomationProperties.GetName(janela));

            var campo = Assert.Single(Descendentes<TextBox>(janela));
            Assert.True(campo.IsReadOnly); // selecionavel com o mouse, nunca editavel
            Assert.Equal("https://developer.microsoft.com/microsoft-edge/webview2/", campo.Text);
            Assert.Equal("Copiar endereço", copiar.Content);
        }));
    }

    [Fact]
    public void O_botao_Copiar_vira_Copiado_na_tela()
    {
        Sta(() => ComPartida(MotivoDaFalhaDePartida.WebView2Ausente, (janela, vm) =>
        {
            var copiar = Nomeado(janela, "BotaoCopiar");
            Assert.Equal("Copiar endereço", copiar.Content);

            vm.Copiado = true;

            Assert.Equal("✓ Copiado", copiar.Content);
        }));
    }

    [Fact]
    public void Janela_de_banco_tem_Abrir_pasta_de_logs_a_esquerda_e_foco_em_Fechar()
    {
        Sta(() => ComPartida(MotivoDaFalhaDePartida.BancoDanificado, (janela, vm) =>
        {
            var logs = Nomeado(janela, "BotaoLogs");
            Assert.Equal(Visibility.Visible, logs.Visibility);
            Assert.Equal(HorizontalAlignment.Left, logs.HorizontalAlignment);
            Assert.Equal("Abrir pasta de logs", logs.Content);
            var sair = Nomeado(janela, "BotaoSaida");
            Assert.True(FocoInicial.GetAtivo(sair));
            Assert.True(sair.IsCancel);
            Assert.Equal("Fechar", sair.Content);
            Assert.Equal("A biblioteca está danificada", AutomationProperties.GetName(janela));
            Assert.Contains("Nada foi alterado.", AutomationProperties.GetHelpText(janela));
            Assert.Equal(vm.Titulo, AutomationProperties.GetName(janela));
            Assert.Equal(Visibility.Collapsed, Nomeado(janela, "BotaoCopiar").Visibility);
        }));
    }

    [Fact]
    public void Se_o_Explorer_falhar_o_botao_Abrir_pasta_de_logs_some_da_tela()
    {
        Sta(() => ComPartida(MotivoDaFalhaDePartida.BancoEmUso, (janela, vm) =>
        {
            var logs = Nomeado(janela, "BotaoLogs");
            Assert.Equal(Visibility.Visible, logs.Visibility);

            vm.PodeAbrirLogs = false;

            Assert.Equal(Visibility.Collapsed, logs.Visibility);
        }));
    }

    [Fact]
    public void A_falha_geral_que_continua_foca_Continuar_e_nao_mostra_a_marca_na_faixa()
    {
        Sta(() =>
        {
            var modelo = TextosDePartida.FalhaGeralQueContinua(@"C:\logs");
            var vm = new JanelaDePartidaViewModel(modelo, new AreaDeTransferenciaVazia(), new ExploradorFalso(), new DespachanteImediato(), TimeProvider.System);
            var janela = new JanelaDePartida(vm);
            Mostrar(janela, _ =>
            {
                Assert.Equal(440, janela.Width);
                Assert.Equal(Visibility.Collapsed, Parte<StackPanel>(janela, "Marca").Visibility);
                var continuar = Nomeado(janela, "BotaoSaida");
                Assert.Equal("Continuar", continuar.Content);
                Assert.True(FocoInicial.GetAtivo(continuar));
                Assert.Equal(Visibility.Visible, Nomeado(janela, "BotaoLogs").Visibility);
            });
        });
    }

    [Fact]
    public void Os_blocos_aparecem_com_os_papeis_de_cor()
    {
        Sta(() => ComPartida(MotivoDaFalhaDePartida.BancoEmUso, (janela, _) =>
        {
            var textos = Descendentes<TextBlock>(janela).Where(t => t.Text.Length > 0).ToList();
            Color Cor(string trecho) => ((SolidColorBrush)textos.First(t => t.Text.StartsWith(trecho, StringComparison.Ordinal)).Foreground).Color;
            Color Do(string chave) => ((SolidColorBrush)janela.FindResource(chave)).Color;
            Assert.Equal(Do("Marmore"), Cor("Nada foi alterado."));
            Assert.Equal(Do("Tinta2"), Cor("Outro programa"));
            Assert.Equal(Do("Tinta3"), Cor("Detalhes no log:"));
            Assert.Equal(Do("Marmore"), Cor("A biblioteca está em uso"));
            var ordem = textos.Select(t => t.Text).ToList();
            Assert.True(ordem.FindIndex(t => t.StartsWith("Outro programa")) < ordem.FindIndex(t => t.StartsWith("Nada foi alterado.")));
            Assert.True(ordem.FindIndex(t => t.StartsWith("Nada foi alterado.")) < ordem.FindIndex(t => t.StartsWith("Detalhes no log:")));
        }));
    }

    [Fact]
    public void O_veu_cobre_so_a_area_abaixo_da_faixa()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var janela = Principal(c);
            var veu = Parte<Border>(janela, "Veu");
            Assert.Equal(Visibility.Collapsed, veu.Visibility);

            janela.VeuAtivo = true;

            Assert.Equal(Visibility.Visible, veu.Visibility);
            Assert.Equal(1, Grid.GetRow(veu));
            Assert.Equal(Color.FromArgb(0x99, 0x05, 0x0A, 0x0F), ((SolidColorBrush)veu.Background).Color);
        });
    }
}
