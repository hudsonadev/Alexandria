using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Alexandria.Application.Capas;
using Alexandria.Application.Configuracao;
using Alexandria.Application.Catalogo;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Viewer;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Configuracao;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Logs;
using Microsoft.Extensions.DependencyInjection;

namespace Alexandria.Desktop.Tests.Estante;

/// <summary>
/// Capturas da capa do livro com a COMPOSICAO REAL do app (DI de verdade, SQLite, extrator PDFium em processo separado, cache de capas), numa raiz de dados isolada e com PDFs
/// sinteticos: importa os PDFs, espera as capas serem geradas e desenha a Estante e Editar informacoes em 1280 x 720 e 1024 x 700 (96 dpi). So roda com ALEXANDRIA_CAPTURAS_CAPA
/// apontando para uma pasta (a raiz de dados fica em uma subpasta dela); sem a variavel nao faz nada.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class CapturasDasCapasTests
{
    private static void Salvar(FrameworkElement raiz, double largura, double altura, string arquivo)
    {
        raiz.Measure(new Size(largura, altura));
        raiz.Arrange(new Rect(0, 0, largura, altura));
        raiz.UpdateLayout();
        Bombear(() => false, 600);
        raiz.UpdateLayout();
        var rtb = new RenderTargetBitmap((int)largura, (int)altura, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(raiz);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(arquivo);
        encoder.Save(fs);
    }

    private static void Bombear(Func<bool> condicao, int maxMs = 15000)
    {
        var limite = DateTime.UtcNow.AddMilliseconds(maxMs);
        while (!condicao() && DateTime.UtcNow < limite)
        {
            var quadro = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => { Thread.Sleep(15); quadro.Continue = false; });
            Dispatcher.PushFrame(quadro);
        }
    }

    private static void EsperarTarefa(Task tarefa)
    {
        Bombear(() => tarefa.IsCompleted, 30000);
        tarefa.GetAwaiter().GetResult();
    }

    private static Grid Janela(EstanteViewModel estante, double largura, double altura)
    {
        var grade = new Grid { Width = largura, Height = altura };
        grade.Children.Add(new EstanteView { DataContext = estante });
        grade.Children.Add(new CamadaDeDialogos { DataContext = estante });
        var janela = new Window { Content = grade, Width = largura, Height = altura, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Left = -5000 };
        JanelasDeTeste.Mostrar(janela);
        return grade;
    }

    [Fact]
    public void Capturas()
    {
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_CAPTURAS_CAPA");
        if (string.IsNullOrEmpty(pasta))
        {
            return;
        }

        Directory.CreateDirectory(pasta);
        var raiz = Path.Combine(pasta, "dados");
        var pdfs = Path.Combine(pasta, "pdfs");
        Directory.CreateDirectory(pdfs);

        // O extrator (PDFium) mora ao lado do aplicativo, nao do teste: copia a pasta do build do Desktop para onde o teste a procura.
        // Atencao: sem o ultimo passo (apagar a copia) o teste ExtratorNoDesktopTests ("sem o Extractor ao lado") falharia.
        var destinoDoExtrator = Path.Combine(AppContext.BaseDirectory, "extractor");
        var copiou = false;
        if (!Directory.Exists(destinoDoExtrator))
        {
            copiou = true;
            var origem = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Alexandria.Desktop", "bin", "Release", "net10.0-windows", "extractor"));
            Assert.True(Directory.Exists(origem), "Compile o Desktop em Release antes: " + origem);
            CopiarPasta(origem, destinoDoExtrator);
        }

        (string Nome, double L, double A, int Paginas)[] sinteticos =
        [
            ("Meditações", 595, 842, 8), ("A República", 420, 595, 6), ("O Livro do Chá", 500, 600, 5), ("Elementos", 842, 595, 4), ("Odisseia", 612, 792, 7),
            ("Cartas a Lucílio", 360, 640, 5), ("A Arte da Guerra", 595, 842, 3), ("Hagakure", 300, 842, 4), ("Do Contrato Social", 595, 842, 6),
            ("Ética a Nicômaco", 595, 842, 5), ("Cinco Anéis", 420, 595, 4), ("Ensaios", 612, 792, 3),
        ];
        foreach (var (nome, l, a, paginas) in sinteticos)
        {
            var bytes = PdfsDeTeste.Gerar([.. Enumerable.Range(1, paginas).Select(i => new PdfsDeTeste.Pagina($"{nome} - pagina {i}", 0, l, a))]);
            File.WriteAllBytes(Path.Combine(pdfs, nome + ".pdf"), bytes);
        }

        try
        {
            Executar(pasta, raiz, pdfs);
        }
        finally
        {
            if (copiou)
            {
                Directory.Delete(destinoDoExtrator, recursive: true);
            }
        }
    }

    private static void Executar(string pasta, string raiz, string pdfs)
    {
        var pastas = new PastasDoAplicativo(raiz);
        pastas.GarantirCriadas();
        using var instancia = InstanciaUnica.Adquirir(RaizTemporaria.NovoIdentificador());
        using var log = FabricaDeLog.Criar(pastas.Logs);
        var contexto = new ContextoDePartida(
            instancia, pastas, new ArquivoDeConfiguracaoLocal(pastas.ArquivoDeConfiguracao), ConfiguracaoLocal.Padrao,
            FabricaDeLog.ComoFabricaDeLoggers(log), new AvisoGravador(), new WebView2Falso("1"), "1.1.0", RaizDosDadosDoAmbiente: raiz);
        var colecao = new ServiceCollection();
        RegistroDeServicos.Registrar(colecao, contexto);
        using var provedor = colecao.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        RegistroDeServicosTests.EmThreadSta(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var migrador = provedor.GetRequiredService<Alexandria.Infrastructure.Persistencia.MigradorDeBanco>();
            migrador.Migrar();
            var importar = provedor.GetRequiredService<IImportarLivros>();
            var resumo = importar.ExecutarAsync([.. Directory.GetFiles(pdfs, "*.pdf")], null, null, CancellationToken.None);
            EsperarTarefa(resumo);

            // Uma pagina escolhida diferente da 1 (a 3 de "Meditações") e uma capa desenhada ("Ensaios"), para mostrar os tres estados.
            var consultas = provedor.GetRequiredService<Alexandria.Application.Persistencia.IConsultasDeLivros>();
            var definir = provedor.GetRequiredService<IDefinirCapaDoLivro>();
            var salvar = provedor.GetRequiredService<Alexandria.Application.Leitura.ISalvarPosicao>();
            var estante = provedor.GetRequiredService<EstanteViewModel>();
            EsperarTarefa(estante.CarregarAsync());
            // Progresso de leitura em alguns livros (o ultimo lido vira o "Continuar").
            var progresso = new Dictionary<string, int> { ["Odisseia"] = 5, ["Meditações"] = 4, ["Elementos"] = 2, ["A República"] = 3, ["Do Contrato Social"] = 2 };
            foreach (var (titulo, pagina) in progresso)
            {
                var item = estante.Livros.First(l => l.Titulo == titulo);
                EsperarTarefa(salvar.ExecutarAsync(item.Id!.Value, new Alexandria.Application.Leitura.PontoDeLeitura(new NumeroPagina(pagina), 0.2, Alexandria.Domain.ModoZoom.Ajustar), CancellationToken.None));
                Thread.Sleep(1100);
            }

            EsperarTarefa(estante.CarregarAsync());
            var meditacoes = estante.Livros.First(l => l.Titulo.Contains("Medita", StringComparison.Ordinal));
            var ensaios = estante.Livros.First(l => l.Titulo.Contains("Ensaios", StringComparison.Ordinal));
            EsperarTarefa(definir.EscolherPaginaAsync(meditacoes.Id!.Value, 3, CancellationToken.None));
            EsperarTarefa(definir.ExecutarAsync(ensaios.Id!.Value, EscolhaDaCapa.Desenhada, CancellationToken.None));
            _ = consultas;
            EsperarTarefa(estante.CarregarAsync());

            foreach (var (largura, altura, sufixo) in new[] { (1280.0, 720.0, "1280x720"), (1024.0, 700.0, "1024x700") })
            {
                var grade = Janela(estante, largura, altura);
                Bombear(() => estante.GerenteDeCapas!.EmGeracao == 0, 30000);
                EsperarTarefa(estante.GerenteDeCapas!.AguardarAsync());
                Bombear(() => estante.Livros.Count(l => l.Capa.TemImagem) >= 9, 30000);
                Salvar(grade, largura, altura, Path.Combine(pasta, "estante-" + sufixo + ".png"));

                var tarefa = estante.EditarLivroCommand.ExecuteAsync(meditacoes);
                Bombear(() => estante.Dialogos.Atual is EdicaoViewModel e && e.Capa is { } c && c.Miniatura.TemImagem, 20000);
                Salvar(grade, largura, altura, Path.Combine(pasta, "editar-pagina-escolhida-" + sufixo + ".png"));
                ((EdicaoViewModel)estante.Dialogos.Atual!).Capa!.EhPrimeira = true;
                Bombear(() => ((EdicaoViewModel)estante.Dialogos.Atual!).Capa!.Miniatura.TemImagem, 20000);
                Salvar(grade, largura, altura, Path.Combine(pasta, "editar-pagina-1-" + sufixo + ".png"));
                ((EdicaoViewModel)estante.Dialogos.Atual!).Cancelar();
                EsperarTarefa(tarefa);
            }
        });
    }

    private static void CopiarPasta(string origem, string destino)
    {
        Directory.CreateDirectory(destino);
        foreach (var arquivo in Directory.GetFiles(origem))
        {
            File.Copy(arquivo, Path.Combine(destino, Path.GetFileName(arquivo)), overwrite: true);
        }

        foreach (var sub in Directory.GetDirectories(origem))
        {
            CopiarPasta(sub, Path.Combine(destino, Path.GetFileName(sub)));
        }
    }
}
