using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Janelas;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Views;

namespace Alexandria.Desktop.Tests.Janelas;

/// <summary>Marca do app: o farol (design/alexandria/icone/MARCA.md). Troca da esfera armilar, G6.</summary>
[Collection(ColecaoWpf.Nome)]
public sealed class MarcaDoAppTests
{
    private static void Sta(Action acao) => RegistroDeServicosTests.EmThreadSta(acao);

    private static ResourceDictionary Icones()
    {
        _ = System.Windows.Application.Current; // dispara o construtor estatico de Application, que registra o esquema pack://application
        return Dicionario();
    }

    private static ResourceDictionary Dicionario() => new() { Source = new Uri("/Alexandria;component/Tema/Icones.xaml", UriKind.Relative) };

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

    private static Color CorDe(DrawingBrush pincel, int indice) =>
        (Color)((SolidColorBrush)((GeometryDrawing)((DrawingGroup)pincel.Drawing).Children[indice]).Brush).Color;

    private sealed class AreaVazia : Alexandria.Desktop.Servicos.IAreaDeTransferencia
    {
        public bool CopiarTexto(string texto) => true;
    }

    private static JanelaDePartida Partida()
    {
        var modelo = TextosDePartida.Para(new FalhaDePartida(MotivoDaFalhaDePartida.BancoEmUso, @"C:\logs", null, "1.0.0"));
        var vm = new JanelaDePartidaViewModel(modelo, new AreaVazia(), new ExploradorFalso(), new DespachanteImediato(), TimeProvider.System);
        return new JanelaDePartida(vm) { Left = -20000, Top = 0, ShowInTaskbar = false };
    }

    [Fact]
    public void A_marca_nova_existe_nos_tres_tamanhos_e_a_esfera_sumiu()
    {
        Sta(() =>
        {
            var dic = Icones();

            Assert.False(dic.Contains("IcEsfera"));
            foreach (var (chave, lado) in new[] { ("MarcaFarol24", 24.0), ("MarcaFarol16", 16.0), ("MarcaFarol16Inativa", 16.0) })
            {
                var pincel = Assert.IsType<DrawingBrush>(dic[chave]);
                Assert.Equal(Stretch.None, pincel.Stretch);
                Assert.Equal(new Rect(0, 0, lado, lado), pincel.Viewbox);
                Assert.Equal(new Rect(0, 0, lado, lado), pincel.Viewport);
            }

            var cores = new ResourceDictionary { Source = new Uri("/Alexandria;component/Tema/Cores.xaml", UriKind.Relative) };
            var ouro = ((SolidColorBrush)cores["Ouro"]).Color;
            var pedra = ((SolidColorBrush)cores["Pedra"]).Color;
            var tinta3 = ((SolidColorBrush)cores["Tinta3"]).Color;
            Assert.Equal(ouro, CorDe((DrawingBrush)dic["MarcaFarol24"], 2));
            Assert.Equal(ouro, CorDe((DrawingBrush)dic["MarcaFarol16"], 2));
            Assert.Equal(tinta3, CorDe((DrawingBrush)dic["MarcaFarol16Inativa"], 0));
            Assert.Equal(pedra, CorDe((DrawingBrush)dic["MarcaFarol16Inativa"], 1)); // a luz apaga: a janela da lanterna fica da cor do fundo
        });
    }

    [Fact]
    public void A_barra_da_Estante_usa_o_farol_de_24_fora_da_arvore_de_automacao_e_mantem_o_nome()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var view = new EstanteView { DataContext = c.Estante, Width = 1280, Height = 800 };
            view.ApplyTemplate();
            view.Measure(new Size(1280, 800));
            view.Arrange(new Rect(0, 0, 1280, 800));
            view.UpdateLayout();

            var farol = Descendentes<Border>(view).Single(b => b.Width == 24 && b.Height == 24 && ReferenceEquals(b.Background, view.FindResource("MarcaFarol24")));
            Assert.True(farol.UseLayoutRounding);
            Assert.False(farol.Focusable);

            var pai = (StackPanel)farol.Parent;
            Assert.Equal("ALEXANDRIA", AutomationProperties.GetName(pai));
            Assert.Equal(string.Empty, AutomationProperties.GetName(farol));
            Assert.Equal(string.Empty, AutomationProperties.GetHelpText(farol));
            Assert.Empty(Descendentes<Image>(pai));

            // Border sem nome nao vira item de automacao no modo de controle (so conteudo/controle): o peer existe mas nao e conteudo nem controle.
            var peer = UIElementAutomationPeer.CreatePeerForElement(farol);
            Assert.True(peer is null || (!peer.IsControlElement() && !peer.IsContentElement()));
        });
    }

    private static JanelaDeNotaNaoSalva Nota() =>
        new(new JanelaDeNotaNaoSalvaViewModel(12, "Livro", () => true)) { Left = -20000, Top = 0, ShowInTaskbar = false };

    [Fact]
    public void A_faixa_das_janelas_pequenas_usa_o_farol_de_16_e_na_janela_inativa_a_luz_apaga()
    {
        Sta(() =>
        {
            foreach (var janela in new Window[] { Nota(), Partida() })
            {
            JanelasDeTeste.Mostrar(janela);
            try
            {
                janela.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                janela.UpdateLayout();
                var farol = (Border)((Control)janela).Template.FindName("Farol", janela);
                var ativa = (DrawingBrush)janela.FindResource("MarcaFarol16");
                var inativa = (DrawingBrush)janela.FindResource("MarcaFarol16Inativa");

                Assert.True(janela.IsActive);
                Assert.Equal((16d, 16d), (farol.Width, farol.Height));
                Assert.True(farol.UseLayoutRounding);
                Assert.False(farol.IsHitTestVisible || ((FrameworkElement)farol.Parent).IsHitTestVisible);
                Assert.Same(ativa, farol.Background);

                JanelasDeTeste.SimularDesativacao(janela);
                janela.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Assert.False(janela.IsActive);
                Assert.Same(inativa, farol.Background);

                var peer = UIElementAutomationPeer.CreatePeerForElement(farol);
                Assert.True(peer is null || (!peer.IsControlElement() && !peer.IsContentElement()));
                Assert.Empty(Descendentes<Image>((DependencyObject)farol.Parent));
            }
            finally
            {
                janela.Close();
            }
            }
        });
    }

    [Fact]
    public void Toda_janela_tem_o_Window_Icon_do_farol_e_a_principal_se_chama_ALEXANDRIA()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var principal = Alexandria.Desktop.Tests.Leitor.PilhaDoLeitor.JanelaPrincipal(c.Estante);
            var estilo = (Style)principal.FindResource("EstiloDeJanela");
            var setter = estilo.Setters.OfType<Setter>().Single(x => x.Property == Window.IconProperty);
            Assert.Equal("pack://application:,,,/Alexandria;component/Alexandria.ico", setter.Value?.ToString());

            Assert.Equal("ALEXANDRIA", principal.Title);
            foreach (var janela in new Window[] { principal, Nota(), Partida() })
            {
                Assert.Equal("ALEXANDRIA", janela.Title);
                var icone = Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapFrame>(janela.Icon);
                Assert.True(icone.Decoder.Frames.Count >= 8, janela.GetType().Name); // 16, 20, 24, 32, 40, 48, 64 e 256
            }
        });
    }
}
