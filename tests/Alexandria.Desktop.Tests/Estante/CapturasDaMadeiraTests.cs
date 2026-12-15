using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Alexandria.Application.Catalogo;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Estante;

/// <summary>
/// Capturas da estante de madeira para comparar com design/alexandria/estante-madeira/prints (so com ALEXANDRIA_CAPTURAS) e a medicao
/// do OnRender com 16 e 200 livros sinteticos (so com ALEXANDRIA_MEDIR). Sem as variaveis, nao faz nada.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class CapturasDaMadeiraTests(ITestOutputHelper saida)
{
    private static readonly string[][] Titulos =
    [
        ["Meditações", "Marco Aurélio"], ["A República", "Platão"], ["O Livro do Chá", "Kakuzo Okakura"], ["Elementos", "Euclides"],
        ["Odisseia", "Homero"], ["Cartas a Lucílio", "Sêneca"], ["A Arte da Guerra", "Sun Tzu"], ["Hagakure", "Yamamoto Tsunetomo"],
        ["Do Contrato Social", "Jean-Jacques Rousseau"], ["Ética a Nicômaco", "Aristóteles"], ["O Livro dos Cinco Anéis", "Miyamoto Musashi"],
        ["Ilíada", "Homero"], ["O Príncipe", "Maquiavel"], ["Crítica da Razão Pura", "Immanuel Kant"], ["Assim Falou Zaratustra", "Nietzsche"],
        ["Confissões", "Santo Agostinho"], ["Utopia", "Thomas More"], ["Leviatã", "Thomas Hobbes"], ["Discurso do Método", "Descartes"],
        ["Ensaios", "Montaigne"], ["Pensamentos", "Pascal"], ["Fédon", "Platão"], ["Poética", "Aristóteles"], ["Eneida", "Virgílio"],
    ];

    private static List<LivroResumo> Livros(int quantos, int comLidos = 0)
    {
        var lista = new List<LivroResumo>();
        for (var i = 0; i < quantos; i++)
        {
            var t = Titulos[i % Titulos.Length];
            var titulo = i < Titulos.Length ? t[0] : $"{t[0]} ({i / Titulos.Length + 1})";
            lista.Add(Dados.Resumo(titulo, t[1], pagina: i < comLidos ? 10 : 0));
        }

        return lista;
    }

    private static void Salvar(EstanteView view, string pasta, string nome, double largura, double altura, double dpi)
    {
        view.UpdateLayout();
        var f = dpi / 96.0;
        var rtb = new RenderTargetBitmap((int)Math.Round(largura * f), (int)Math.Round(altura * f), dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(Path.Combine(pasta, nome + ".png"));
        encoder.Save(fs);
    }

    private static (Window Janela, EstanteView View) Montar(Cenario c, double largura, double altura)
    {
        var view = new EstanteView { DataContext = c.Estante, Width = largura, Height = altura };
        var janela = new Window { Content = view, Width = largura + 40, Height = altura + 80, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Left = -9000 };
        JanelasDeTeste.Mostrar(janela);
        view.Measure(new Size(largura, altura));
        view.Arrange(new Rect(0, 0, largura, altura));
        view.UpdateLayout();
        Bombear(() => true);
        return (janela, view);
    }

    private static void Bombear(Func<bool> condicao)
    {
        var limite = DateTime.UtcNow.AddSeconds(5);
        while (!condicao() && DateTime.UtcNow < limite)
        {
            Esperar();
        }

        Esperar();
    }

    private static void Esperar()
    {
        var quadro = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => quadro.Continue = false);
        Dispatcher.PushFrame(quadro);
    }

    [Fact]
    public void Capturas()
    {
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_CAPTURAS");
        if (string.IsNullOrEmpty(pasta))
        {
            return;
        }

        Directory.CreateDirectory(pasta);
        RegistroDeServicosTests.EmThreadSta(() =>
        {
            var ontem = new DateTimeOffset(2026, 12, 11, 22, 40, 0, TimeSpan.Zero);
            var continuar = Dados.Resumo("Meditações", "Marco Aurélio", total: 340, pagina: 112, lidoEm: ontem);
            foreach (var dpi in new[] { 96.0, 120.0 })
            {
                var sufixo = dpi == 96 ? "100" : "125";
                void Tirar(string nome, double w, double h, Func<Cenario, EstadoDaEstante> estado, Action<Cenario, EstanteView>? preparo = null)
                {
                    using var c = new Cenario();
                    c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(estado(c));
                    c.Estante.CarregarAsync().GetAwaiter().GetResult();
                    var (janela, view) = Montar(c, w, h);
                    preparo?.Invoke(c, view);
                    Bombear(() => true);
                    Salvar(view, pasta, $"{nome}-{sufixo}", w, h, dpi);
                    janela.Close();
                }

                Tirar("varias", 1280, 800, _ => Dados.EstadoComContinuar(continuar, Livros(24, 8).ToArray()));
                Tirar("varias-1920", 1920, 1080, _ => Dados.EstadoComContinuar(continuar, Livros(24, 8).ToArray()));
                Tirar("varias-1366", 1366, 768, _ => Dados.EstadoComContinuar(continuar, Livros(24, 8).ToArray()));
                Tirar("uma", 1280, 800, _ => Dados.EstadoComContinuar(continuar, Livros(4, 2).ToArray()));
                Tirar("estreita", 1100, 760, _ => Dados.EstadoComContinuar(continuar, Livros(14, 4).ToArray()));
                Tirar("estreita-vazia", 1100, 760, _ => Dados.Vazio());
                Tirar("vazia", 1280, 800, _ => Dados.Vazio());
                Tirar("arrastar", 1280, 800, _ => Dados.EstadoComContinuar(continuar, Livros(24, 8).ToArray()),
                    (_, v) => { v.SetValue(EstanteView.EstaArrastandoProperty, true); v.SolteParaImportarParaTeste(); });
                Tirar("vazia-arrastar", 1280, 800, _ => Dados.Vazio(), (_, v) => v.SetValue(EstanteView.EstaArrastandoProperty, true));
                Tirar("foco", 1280, 800, _ => Dados.EstadoComContinuar(continuar, Livros(24, 8).ToArray()),
                    (_, v) => v.GradeDeTeste.FocarItem(3));
                Tirar("rolada-fim", 1280, 800, _ => Dados.EstadoComContinuar(continuar, Livros(24, 8).ToArray()),
                    (_, v) => { v.GradeDeTeste.UpdateLayout(); var sv = Achar<System.Windows.Controls.ScrollViewer>(v.GradeDeTeste); sv?.ScrollToEnd(); v.UpdateLayout(); });
                Tirar("erro-carga", 1280, 800, _ => throw new InvalidOperationException());
            }
        });
    }

    private static T? Achar<T>(DependencyObject raiz) where T : DependencyObject
    {
        if (raiz is T t)
        {
            return t;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            if (Achar<T>(VisualTreeHelper.GetChild(raiz, i)) is { } achado)
            {
                return achado;
            }
        }

        return null;
    }

    [Fact]
    public void Medicao_do_OnRender_com_16_e_200_livros()
    {
        if (Environment.GetEnvironmentVariable("ALEXANDRIA_MEDIR") is null)
        {
            return;
        }

        RegistroDeServicosTests.EmThreadSta(() =>
        {
            var imagens = ImagensDaMadeira.Instancia;
            saida.WriteLine($"Imagens decodificadas: {imagens.BytesDecodificados / 1024.0 / 1024.0:F2} MB em {imagens.Todas.Count} imagens");

            foreach (var quantos in new[] { 16, 200 })
            {
                using var c = new Cenario();
                c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(Livros(quantos, 4).ToArray()));
                c.Estante.CarregarAsync().GetAwaiter().GetResult();
                var (janela, view) = Montar(c, 1280, 800);
                var painel = Achar<PainelDePrateleira>(view)!;
                var memoriaAntes = GC.GetTotalMemory(true);

                // Tempo do OnRender (so o desenho da madeira) 50 vezes, e o quadro inteiro (InvalidateVisual + layout + render).
                var dc = new DrawingVisual();
                var tempos = new List<double>();
                for (var i = 0; i < 50; i++)
                {
                    var sw = Stopwatch.StartNew();
                    painel.InvalidateVisual();
                    painel.UpdateLayout();
                    Esperar();
                    sw.Stop();
                    tempos.Add(sw.Elapsed.TotalMilliseconds);
                }

                var rtb = new RenderTargetBitmap(1280, 800, 96, 96, PixelFormats.Pbgra32);
                var renders = new List<double>();
                for (var i = 0; i < 20; i++)
                {
                    var sw = Stopwatch.StartNew();
                    rtb.Render(view);
                    sw.Stop();
                    renders.Add(sw.Elapsed.TotalMilliseconds);
                }

                tempos.Sort();
                renders.Sort();
                var g = painel.Geometria;
                saida.WriteLine($"{quantos} livros: {g.Fileiras} fileiras, painel {painel.ActualWidth:F0} x {painel.ActualHeight:F0} DIP");
                saida.WriteLine($"  InvalidateVisual+layout+render do painel: mediana {tempos[tempos.Count / 2]:F2} ms, p95 {tempos[(int)(tempos.Count * 0.95)]:F2} ms");
                saida.WriteLine($"  RenderTargetBitmap.Render da view inteira: mediana {renders[renders.Count / 2]:F2} ms, maximo {renders[^1]:F2} ms");
                saida.WriteLine($"  Memoria gerenciada depois de montar: {(GC.GetTotalMemory(true) - memoriaAntes) / 1024.0:F0} KB a mais que antes das medicoes");
                janela.Close();
            }
        });
    }
}
