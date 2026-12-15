using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Alexandria.Desktop.Servicos;
using Microsoft.Extensions.Logging.Abstractions;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Views;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Estante;

/// <summary>
/// Gera PNGs de 1280 x 800 a 96 dpi (100%) de cada estado da Estante para comparar com design/alexandria/estados.
/// So roda quando ALEXANDRIA_CAPTURAS aponta para uma pasta; sem a variavel, nao faz nada (nao e teste de regressao).
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class CapturasDaEstanteTests
{
    private static void Salvar(EstanteView view, string pasta, string nome)
    {
        view.UpdateLayout();
        var rtb = new RenderTargetBitmap(1280, 800, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(Path.Combine(pasta, nome + ".png"));
        encoder.Save(fs);
    }

    private static EstanteView Montar(Cenario c)
    {
        var view = new EstanteView { DataContext = c.Estante, Width = 1280, Height = 800 };
        var janela = new Window { Content = view, Width = 1280, Height = 800, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Left = -5000 };
        JanelasDeTeste.Mostrar(janela);
        view.Measure(new Size(1280, 800));
        view.Arrange(new Rect(0, 0, 1280, 800));
        view.UpdateLayout();
        return view;
    }

    private static void Bombear(Func<bool> condicao)
    {
        var limite = DateTime.UtcNow.AddSeconds(5);
        while (!condicao() && DateTime.UtcNow < limite)
        {
            var quadro = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => { Thread.Sleep(10); quadro.Continue = false; });
            Dispatcher.PushFrame(quadro);
        }

        Assert.True(condicao());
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
            string[][] titulos =
            [
                ["Meditações", "Marco Aurélio"], ["A República", "Platão"], ["O Livro do Chá", "Kakuzo Okakura"], ["Elementos", "Euclides"],
                ["Odisseia", "Homero"], ["Cartas a Lucílio", "Sêneca"], ["A Arte da Guerra", "Sun Tzu"], ["Hagakure", "Yamamoto Tsunetomo"],
                ["Do Contrato Social", "Jean-Jacques Rousseau"], ["Ética a Nicômaco", "Aristóteles"], ["O Livro dos Cinco Anéis", "Miyamoto Musashi"],
            ];
            var ontem = new DateTimeOffset(2026, 12, 11, 22, 40, 0, TimeSpan.Zero);
            var meditacoes = Dados.Resumo("Meditações", "Marco Aurélio", total: 340, pagina: 112, lidoEm: ontem);
            var livros = new List<LivroResumo> { meditacoes };
            livros.AddRange(titulos.Skip(1).Take(8).Select(t => Dados.Resumo(t[0], t[1], pagina: 10)));
            livros.Insert(8, Dados.Resumo("Estatística — apostila", null, situacao: SituacaoTexto.SemCamadaDeTexto));
            livros.AddRange(titulos.Skip(9).Select(t => Dados.Resumo(t[0], t[1])));

            using (var c = new Cenario())
            {
                c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.EstadoComContinuar(meditacoes, livros.ToArray()));
                c.Estante.CarregarAsync().GetAwaiter().GetResult();
                var v = Montar(c);
                Salvar(v, pasta, "lista");

                c.Estante.Dialogos.MostrarAsync(new DuplicataViewModel("Meditações", "Meditacoes (1).pdf", "3 nov", 3));
                Salvar(v, pasta, "duplicata");
            }

            using (var c = new Cenario())
            {
                c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(livros.ToArray()));
                c.Estante.CarregarAsync().GetAwaiter().GetResult();
                var v = Montar(c);
                c.Estante.Dialogos.MostrarAsync(new RemocaoViewModel("Meditações", new ContagemRemocao(3, 1, 0)));
                Salvar(v, pasta, "remocao");
            }

            using (var c = new Cenario())
            {
                c.Consultar.Resposta = q => Resultado<EstadoDaEstante>.Ok(
                    q.Texto == "xyz" ? Dados.Busca(12, []) : Dados.Estado(livros.ToArray()));
                c.Estante.CarregarAsync().GetAwaiter().GetResult();
                var v = Montar(c);
                c.Estante.TextoDeBusca = "xyz";
                c.Relogio.Avancar(TimeSpan.FromMilliseconds(400));
                System.Threading.Thread.Sleep(100);
                Salvar(v, pasta, "busca-sem-resultado");
            }

            using (var c = new Cenario())
            {
                c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Vazio());
                c.Estante.CarregarAsync().GetAwaiter().GetResult();
                var v = Montar(c);
                Salvar(v, pasta, "vazia");
                c.Estante.Dialogos.MostrarAsync(new ErroDeImportacaoViewModel("Relatorio.pdf", CodigosDeErro.Importacao.PdfDanificado, null, null));
                Salvar(v, pasta, "erro-importacao");
            }

            using (var c = new Cenario())
            {
                var meditacoes2 = Dados.Resumo("Meditações", "Marco Aurélio", total: 340, pagina: 112, lidoEm: ontem);
                c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.EstadoComContinuar(meditacoes2, livros.ToArray()));
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                var vm = new EstanteViewModel(c.Consultar, c.Previsao, c.Remover, c.Editar, c.Importar, new DespachanteWpf(), c.Seletor, c.Explorador,
                    TimeProvider.System, NullLogger<EstanteViewModel>.Instance);
                var viu = false;
                var solta = new TaskCompletionSource();
                c.Importar.Roteiro = async (_, resolvedor, progresso, ct) =>
                {
                    progresso!.Report(Dados.Progresso(2, 5, "politica.pdf", FaseDoItem.Copiando, bytes: 620));
                    viu = true;
                    await resolvedor!.ResolverAsync(Dados.Livro("Meditações"), @"C:\origem\meditacoes-2ed.pdf", 3, ct);
                    await solta.Task;
                    return Resultado<ResumoDoLote>.Ok(Dados.Lote(5));
                };
                _ = vm.CarregarAsync();
                var janela = new Window { Content = new EstanteView { DataContext = vm }, Width = 1280, Height = 800, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Left = -5000 };
                var view = (EstanteView)janela.Content;
                JanelasDeTeste.Mostrar(janela);
                Bombear(() => vm.Livros.Count == 12);
                vm.ImportarCaminhosCommand.Execute(new[] { @"C:\origem.pdf", @"C:\origem.pdf", @"C:\origem\c.pdf", @"C:\origem\d.pdf", @"C:\origem\e.pdf" });
                Bombear(() => viu && vm.Dialogos.TemDialogo && vm.Livros.Count > 12);
                Salvar(view, pasta, "importando-duplicata");
                ((DuplicataViewModel)vm.Dialogos.Atual!).PularCommand.Execute(null);
                Bombear(() => !vm.Dialogos.TemDialogo);
                Salvar(view, pasta, "importando");
                solta.SetResult();
                Bombear(() => !vm.ImportacaoEmAndamento);
                Salvar(view, pasta, "importado");
                vm.Dispose();
            }
        });
    }
}
