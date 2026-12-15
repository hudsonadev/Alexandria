using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Composicao;
using Alexandria.Domain;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Views;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>LeitorView (E3-2) em thread STA com um Dispatcher de verdade: estados, foco do Voltar, acessibilidade e o que NAO deve existir.</summary>
[Collection(ColecaoWpf.Nome)]
public sealed class LeitorViewUiTests
{
    /// <summary>Roda um teste assincrono numa thread STA cujo Dispatcher e bombeado enquanto a tarefa nao termina.</summary>
    internal static void Sta(Func<Task> teste) => RegistroDeServicosTests.EmThreadSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var quadro = new DispatcherFrame();
        var despachante = Dispatcher.CurrentDispatcher;
        var tarefa = teste();
        _ = tarefa.ContinueWith(_ => despachante.BeginInvoke(() => quadro.Continue = false), TaskScheduler.Default);
        Dispatcher.PushFrame(quadro);
        tarefa.GetAwaiter().GetResult();
    });

    private sealed class Montagem : IDisposable
    {
        private readonly Cenario _c = new();

        public Montagem(bool limiteCurto = false)
        {
            var registro = new Registro();
            Salvar = new SalvarEmMemoria(registro);
            Abrir = new AbrirEmMemoria(Salvar);
            Viewer = new ViewerFalso(registro);
            var shell = new ShellFalso(registro);
            Vm = new LeitorViewModel(Abrir, Salvar, new MarcadoresEmMemoria(), new MarcadoresEmMemoria(), new JanelaFalsa(registro, Viewer), shell, new RelogioManual(), NullLoggerFactory.Instance);
            Vista = new LeitorView { DataContext = Vm, Width = 1280, Height = 768 };
            if (limiteCurto)
            {
                Vista.TempoParaDizerVoltando = TimeSpan.FromMilliseconds(30);
            }

            Vista.Measure(new Size(1280, 768));
            Vista.Arrange(new Rect(0, 0, 1280, 768));
            Vista.UpdateLayout();
        }

        public SalvarEmMemoria Salvar { get; }

        public AbrirEmMemoria Abrir { get; }

        public ViewerFalso Viewer { get; }

        public LeitorViewModel Vm { get; }

        public LeitorView Vista { get; }

        public void Atualizar()
        {
            Vista.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
            Vista.UpdateLayout();
        }

        public void Dispose() => _c.Dispose();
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

    private static T Achar<T>(FrameworkElement raiz, string nome) where T : class => (raiz.FindName(nome) as T) ?? throw new InvalidOperationException(nome);

    [Fact]
    public void Abrindo_mostra_o_esqueleto_com_o_texto_e_esconde_erro_e_viewer()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            var livro = m.Abrir.Semear(totalPaginas: 340);
            await m.Salvar.ExecutarAsync(livro.Id, new Alexandria.Application.Leitura.PontoDeLeitura(new Alexandria.Domain.NumeroPagina(112), 0, Alexandria.Domain.ModoZoom.ComFator(1)), CancellationToken.None);
            var pendente = new TaskCompletionSource<Resultado<Alexandria.Desktop.Viewer.AberturaDoDocumento>>();
            m.Viewer.AoAbrir = (_, ct) => pendente.Task.WaitAsync(ct);

            var abrindo = m.Vm.AbrirAsync(livro.Id);
            m.Atualizar();

            Assert.Equal(EstadoDoLeitor.Abrindo, m.Vm.Estado);
            Assert.Equal(Visibility.Visible, Achar<Grid>(m.Vista, "Esqueleto").Visibility);
            Assert.Equal(Visibility.Collapsed, Achar<Grid>(m.Vista, "Erro").Visibility);
            Assert.Equal("Abrindo na p. 112", Achar<TextBlock>(m.Vista, "TextoDoEsqueletoBloco").Text);
            Assert.Equal("Meditações", m.Vm.Titulo);

            await m.Vm.EncerrarAsync();
            pendente.TrySetCanceled();
            try { await abrindo; } catch (OperationCanceledException) { }
        });
    }

    [Fact]
    public void Lendo_mostra_o_viewer_a_pagina_e_o_zoom_e_nao_tem_busca_campos_nem_destaques()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            var livro = m.Abrir.Semear(totalPaginas: 340);
            await m.Vm.AbrirAsync(livro.Id);
            m.Viewer.Mudou(112, 0.2, new Alexandria.Desktop.Viewer.Protocolo.ZoomDoViewer(Alexandria.Desktop.Viewer.Protocolo.ModoDeZoomDoViewer.Ajustar, 1.25));
            await Task.Delay(50);
            m.Atualizar();

            Assert.Equal(EstadoDoLeitor.Lendo, m.Vm.Estado);
            Assert.Equal(Visibility.Collapsed, Achar<Grid>(m.Vista, "Esqueleto").Visibility);
            Assert.Equal(Visibility.Collapsed, Achar<Grid>(m.Vista, "Erro").Visibility);
            var area = Achar<Grid>(m.Vista, "AreaDoViewer");
            Assert.Equal(new Thickness(6, 0, 6, 0), area.Margin); // a regua fica abaixo: so as laterais guardam os 6 px
            Assert.Equal("112", Achar<TextBox>(m.Vista, "CampoDaPagina").Text);
            Assert.Equal("de 340", Achar<TextBlock>(m.Vista, "IndicadorDoTotal").Text);
            Assert.Equal("Total de páginas: 340", AutomationProperties.GetName(Achar<TextBlock>(m.Vista, "IndicadorDoTotal")));
            Assert.Equal("125%", Achar<TextBlock>(m.Vista, "IndicadorDeZoom").Text);

            // Fora do escopo: lista de selecao, slider. Os campos de texto sao o da pagina (Ctrl+G) e o da busca no livro (Ctrl+F, E5-4); botoes: Voltar e os tres do zoom
            // (marcador e painel sao BotaoAlternado; as setas da busca so aparecem com ocorrencias; nenhum destaque/nota no painel).
            Assert.Equal(["CampoDaPagina", "CampoDeBusca"], Descendentes<TextBox>(m.Vista).Where(c => c.Name is "CampoDaPagina" or "CampoDeBusca").Select(c => c.Name).OrderBy(n => n));
            Assert.Equal(2, Descendentes<TextBox>(m.Vista).Count());
            Assert.Empty(Descendentes<ListBox>(m.Vista));
            Assert.Empty(Descendentes<System.Windows.Controls.Slider>(m.Vista));
            // As setas da busca (E5-4) existem, mas o grupo delas fica recolhido enquanto nao ha ocorrencias.
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)Achar<Button>(m.Vista, "BotaoProximaOcorrencia").Parent).Visibility);
            Assert.Equal(4, Descendentes<Button>(m.Vista).Count(b => b.ActualWidth > 0 && b.Name is not ("BotaoOcorrenciaAnterior" or "BotaoProximaOcorrencia")));
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Voltar_tem_foco_visivel_nome_acessivel_e_atalhos_Esc_e_Alt_Esquerda()
    {
        Sta(() =>
        {
            using var m = new Montagem();
            var voltar = m.Vista.BotaoVoltarDaBarra;

            Assert.Equal("Voltar para a biblioteca", AutomationProperties.GetName(voltar));
            Assert.True(voltar.Focusable);
            Assert.Same(m.Vm.VoltarCommand, voltar.Command);
            Assert.NotNull(voltar.TryFindResource(typeof(Button)) ?? m.Vista.TryFindResource("FocoOuro"));
            var atalhos = m.Vista.InputBindings.OfType<KeyBinding>().Select(k => (k.Key, k.Modifiers)).ToList();
            Assert.Contains((Key.Escape, ModifierKeys.None), atalhos);
            Assert.Contains((Key.Left, ModifierKeys.Alt), atalhos);
            Assert.Contains((Key.D, ModifierKeys.Control), atalhos);
            Assert.Contains((Key.F9, ModifierKeys.None), atalhos);
            // E3-4: Ctrl+G, zoom (Ctrl+= / Ctrl++ / Ctrl+- / Ctrl+0, com as teclas do teclado numerico) e F6; PageUp/PageDown/setas/Home/End sao do viewer.
            Assert.Contains((Key.G, ModifierKeys.Control), atalhos);
            Assert.Contains((Key.F6, ModifierKeys.None), atalhos);
            Assert.Contains((Key.F6, ModifierKeys.Shift), atalhos);
            Assert.Contains((Key.O, ModifierKeys.Control), atalhos); // E3-5: Ctrl+O abre o seletor de importacao (13.1)
            Assert.Contains((Key.H, ModifierKeys.Control), atalhos); // E4-2: Ctrl+H destaca a selecao (fora do viewer)
            Assert.Equal(18, atalhos.Count); // + Ctrl+J (E4-3) + Ctrl+F (E5-4, busca no livro)
            Assert.Same(m.Vm.VoltarCommand, m.Vista.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.Left).Command);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void Voltar_que_demora_mais_de_300_ms_mostra_Voltando()
    {
        Sta(async () =>
        {
            using var m = new Montagem(limiteCurto: true);
            var livro = m.Abrir.Semear();
            await m.Vm.AbrirAsync(livro.Id);
            var solto = new TaskCompletionSource<Resultado>();
            m.Viewer.AoFechar = () => solto.Task;

            var voltando = m.Vm.VoltarAsync();
            m.Atualizar();
            Assert.Equal(EstadoDoLeitor.Fechando, m.Vm.Estado);
            Assert.Equal(Visibility.Collapsed, Achar<Grid>(m.Vista, "Esqueleto").Visibility); // Voltar rapido nao pisca esqueleto

            await Task.Delay(120);
            m.Atualizar();
            Assert.Equal(Visibility.Visible, Achar<Grid>(m.Vista, "Esqueleto").Visibility);
            Assert.Equal("Voltando…", Achar<TextBlock>(m.Vista, "TextoDoEsqueletoBloco").Text);

            solto.SetResult(Resultado.Ok());
            await voltando;
        });
    }

    [Fact]
    public void O_esqueleto_escala_com_a_area_e_a_barra_tem_52_px()
    {
        Sta(() =>
        {
            using var m = new Montagem();
            m.Vista.Width = 1280;
            m.Vista.Height = 800;
            m.Vista.Measure(new Size(1280, 800));
            m.Vista.Arrange(new Rect(0, 0, 1280, 800));
            m.Vista.UpdateLayout();
            Assert.Equal(52, Achar<Border>(m.Vista, "Barra").ActualHeight);
            var pagina = Achar<Border>(m.Vista, "PaginaDoEsqueleto");
            // A area da pagina e o que sobra ao lado do painel (340 com 1280) e acima da regua (28).
            var area = m.Vista.AreaDaPaginaDoLeitor;
            Assert.Equal(1280 - 340, area.ActualWidth);
            Assert.Equal(748 - 28, area.ActualHeight);
            Assert.Equal(Math.Round(520 * LeitorView.EscalaDoEsqueleto(area.ActualWidth, area.ActualHeight)), pagina.Width);
            Assert.Equal(Math.Round(680 * LeitorView.EscalaDoEsqueleto(area.ActualWidth, area.ActualHeight)), pagina.Height);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public void A_MainWindow_alterna_Estante_e_Leitor_pelo_shell_e_foca_a_Estante_ao_voltar()
    {
        Sta(async () =>
        {
            using var c = new Cenario();
            await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações")));
            var (janela, _, shell, _, _) = PilhaDoLeitor.Montar(c.Estante);
            janela.Left = -20000;
            janela.ShowInTaskbar = false;
            JanelasDeTeste.Mostrar(janela);
            try
            {
                Assert.Equal(Visibility.Visible, janela.EstanteView.Visibility);
                Assert.Equal(Visibility.Collapsed, janela.LeitorView.Visibility);
                shell.MostrarLeitor();
                Assert.Equal(Visibility.Collapsed, janela.EstanteView.Visibility);
                Assert.Equal(Visibility.Visible, janela.LeitorView.Visibility);
                shell.MostrarEstante();
                await shell.RecargaDaEstante;
                Assert.Equal(Visibility.Visible, janela.EstanteView.Visibility);
                Assert.Equal(Visibility.Collapsed, janela.LeitorView.Visibility);
            }
            finally
            {
                janela.Close();
            }
        });
    }
}

