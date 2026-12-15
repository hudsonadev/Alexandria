using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Views;

namespace Alexandria.Desktop.Tests.Estante;

[Collection(ColecaoWpf.Nome)]
public sealed class MadeiraUiTests
{
    [Fact]
    public void Imagens_da_madeira_carregam_e_cabem_em_2_MB_decodificadas()
    {
        RegistroDeServicosTests.EmThreadSta(() =>
        {
            var imagens = ImagensDaMadeira.Instancia;
            Assert.Equal(9, imagens.Todas.Count);
            Assert.All(imagens.Todas, i => Assert.True(i.IsFrozen));
            Assert.InRange(imagens.BytesDecodificados, 1, 2L * 1024 * 1024);
        });
    }

    [Fact]
    public void Controles_xaml_resolve_sozinho_seus_recursos_o_menu_abre_numa_janela_propria()
    {
        // Achado no app real: o menu Ordenar (popup) quebrava com "nao encontra IcOk" porque Controles.xaml nao trazia Icones.xaml.
        RegistroDeServicosTests.EmThreadSta(() =>
        {
            var dic = new ResourceDictionary { Source = new Uri("/Alexandria;component/Tema/Controles.xaml", UriKind.Relative) };
            var item = new MenuItem { Header = "Titulo", IsChecked = true, Style = (Style)dic["ItemDeMenu"] };
            var menu = new ContextMenu { Style = (Style)dic["MenuDoLivro"] };
            menu.Items.Add(item);
            var ex = Record.Exception(() => { menu.ApplyTemplate(); item.ApplyTemplate(); });
            Assert.Null(ex);
        });
    }

    [Fact]
    public void Menu_de_mais_opcoes_sem_o_ViewModel_de_backup_nao_promete_nada_com_Em_breve()
    {
        RegistroDeServicosTests.EmThreadSta(() =>
        {
            // O menu agora nasce do BackupDaEstanteViewModel (E6-5); sem ele, vazio, e nunca os tres itens "Em breve" de antes.
            var view = new EstanteView();
            var menu = view.CriarMenuDeMaisOpcoes(new Button());
            Assert.DoesNotContain(menu.Items.OfType<MenuItem>(), m => m.InputGestureText == "Em breve");
        });
    }

    [Fact]
    public void Painel_posiciona_os_itens_nas_posicoes_da_geometria()
    {
        RegistroDeServicosTests.EmThreadSta(() =>
        {
            using var c = new Cenario();
            var livros = Enumerable.Range(0, 13).Select(i => Dados.Resumo($"Livro {i}", "Autor")).ToArray();
            c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(livros));
            c.Estante.CarregarAsync().GetAwaiter().GetResult();
            var view = new EstanteView { DataContext = c.Estante, Width = 1280, Height = 800 };
            var janela = new Window { Content = view, Width = 1320, Height = 880, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Left = -9000 };
            JanelasDeTeste.Mostrar(janela);
            view.UpdateLayout();
            var painel = Achar<PainelDePrateleira>(view)!;
            var g = painel.Geometria;
            Assert.Equal(13, painel.Children.Count);
            for (var i = 0; i < 13; i++)
            {
                var r = g.Item(i);
                var p = ((UIElement)painel.Children[i]).TranslatePoint(new Point(0, 0), painel);
                Assert.Equal(r.X, p.X, 1);
                Assert.Equal(r.Y, p.Y, 1);
            }

            janela.Close();
        });
    }

    [Fact]
    public void Madeira_acompanha_as_capas_quando_livros_entram_sem_redimensionar_a_janela()
    {
        // Bug do app real: depois de importar, o livro novo ficava fora da moldura ate a janela ser redimensionada.
        RegistroDeServicosTests.EmThreadSta(() =>
        {
            using var c = new Cenario();
            var sete = Enumerable.Range(0, 7).Select(i => Dados.Resumo($"Livro {i}", "Autor")).ToArray();
            c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(sete));
            c.Estante.CarregarAsync().GetAwaiter().GetResult();
            var view = new EstanteView { DataContext = c.Estante, Width = 1870, Height = 900 };
            var janela = new Window { Content = view, Width = 1900, Height = 940, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Left = -9000 };
            JanelasDeTeste.Mostrar(janela);
            view.UpdateLayout();
            Desenhar(view);
            var painel = Achar<PainelDePrateleira>(view)!;
            Assert.Equal(7, painel.GeometriaDesenhada!.ColunasUsadas);

            var oito = Enumerable.Range(0, 8).Select(i => Dados.Resumo($"Livro {i}", "Autor")).ToArray();
            c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(oito));
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
            Bombear(c.Estante.CarregarAsync());
            view.UpdateLayout();
            Desenhar(view);

            Assert.Equal(8, painel.Children.Count);
            Assert.Equal(8, painel.Geometria.ColunasUsadas);
            Assert.Equal(painel.Geometria.Direita, painel.GeometriaDesenhada!.Direita);
            Assert.Equal(8, painel.GeometriaDesenhada.ColunasUsadas);
            janela.Close();
        });
    }

    /// <summary>Roda o dispatcher ate a tarefa acabar (a continuacao volta ao thread da UI, como no app).</summary>
    private static void Bombear(Task tarefa)
    {
        var quadro = new System.Windows.Threading.DispatcherFrame();
        _ = tarefa.ContinueWith(_ => quadro.Continue = false, TaskScheduler.Default);
        System.Windows.Threading.Dispatcher.PushFrame(quadro);
        tarefa.GetAwaiter().GetResult();
    }

    private static void Desenhar(FrameworkElement e)
    {
        var rtb = new RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(e);
    }

    private static T? Achar<T>(DependencyObject raiz) where T : DependencyObject
    {
        if (raiz is T t)
        {
            return t;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            if (Achar<T>(VisualTreeHelper.GetChild(raiz, i)) is { } a)
            {
                return a;
            }
        }

        return null;
    }
}
