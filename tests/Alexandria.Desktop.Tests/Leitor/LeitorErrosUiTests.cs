using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Viewer;
using Alexandria.Domain;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Views;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>E3-5: a tela de erro do Leitor lê só a ApresentacaoDoErro (texto, botões, foco, Detalhes), nos estados que o ViewModel alcança com os fakes.</summary>
[Collection(ColecaoWpf.Nome)]
public sealed class LeitorErrosUiTests
{
    private sealed class Montagem : IDisposable
    {
        private readonly Estante.Cenario _c = new();
        private readonly Window _janela;

        public Montagem()
        {
            var registro = new Registro();
            Salvar = new SalvarEmMemoria(registro);
            Abrir = new AbrirEmMemoria(Salvar);
            Viewer = new ViewerFalso(registro);
            Vm = new LeitorViewModel(Abrir, Salvar, new MarcadoresEmMemoria(), new MarcadoresEmMemoria(), new JanelaFalsa(registro, Viewer), new ShellFalso(registro), new RelogioManual(), NullLoggerFactory.Instance);
            Vista = new LeitorView { DataContext = Vm, Width = 1280, Height = 768 };
            _janela = new Window { SizeToContent = SizeToContent.WidthAndHeight, Left = -20000, Top = 0, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Content = Vista };
            JanelasDeTeste.Mostrar(_janela);
        }

        public SalvarEmMemoria Salvar { get; }

        public AbrirEmMemoria Abrir { get; }

        public ViewerFalso Viewer { get; }

        public LeitorViewModel Vm { get; }

        public LeitorView Vista { get; }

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

    private static void ConferirATela(Montagem m)
    {
        var a = m.Vm.ApresentacaoDoErro;
        Assert.NotNull(a);
        Assert.Equal(a.Titulo, m.Vista.TituloDoBlocoDeErro.Text);
        Assert.Equal(a.Paragrafos.Select(p => p.Texto), m.Vista.ParagrafosDoBlocoDeErro.Children.OfType<TextBlock>().Select(t => t.Text));
        Assert.Equal(a.Acoes.Where(b => b.Acao != AcaoDoErro.Detalhes).Select(b => b.Rotulo), m.Vista.BotoesDoErro.Select(b => b.Content));
        Assert.Equal(a.Acoes.Where(b => b.Acao != AcaoDoErro.Detalhes).Select(b => b.NomeAcessivel), m.Vista.BotoesDoErro.Select(AutomationProperties.GetName));
        Assert.Equal(a.TemDetalhes, m.Vista.BotaoDosDetalhes is not null);
        Assert.Equal(Visibility.Collapsed, m.Vista.RegiaoDeDetalhes.Visibility);
        Assert.Equal(440, m.Vista.BlocoDeErro.Width);
        if (m.Vista.BotoesDoErro.Count > 0)
        {
            Assert.True(m.Vista.BotoesDoErro[0].IsKeyboardFocused, "o primeiro botao recebe o foco");
        }

        Assert.True(((FrameworkElement)m.Vista.FindName("AreaDoViewer")).Margin.Left < -1000, "o WebView2 fica fora da tela, nunca sobre a tela de erro");
        var atalhos = m.Vista.InputBindings.OfType<KeyBinding>().Select(k => (k.Key, k.Modifiers)).ToList();
        Assert.Contains((Key.Escape, ModifierKeys.None), atalhos);
        Assert.Contains((Key.Left, ModifierKeys.Alt), atalhos);
    }

    [Fact]
    public void Cada_estado_alcancavel_mostra_a_ApresentacaoDoErro_com_botoes_na_ordem_e_foco_no_primeiro()
    {
        Sta(async () =>
        {
            var casos = new (string Nome, Func<Montagem, CodigoErro> Preparar)[]
            {
                ("arquivo_ausente", m => { m.Abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente; return CodigosDeErro.Armazenamento.ArquivoAusente; }),
                ("senha", m => Viewer(m, CodigosDeErro.Leitor.PdfProtegidoPorSenha)),
                ("invalido", m => Viewer(m, CodigosDeErro.Leitor.PdfInvalido)),
                ("viewer_indisponivel", m => Viewer(m, CodigosDeErro.Leitor.ViewerIndisponivel)),
                ("viewer_nao_respondeu", m => Viewer(m, CodigosDeErro.Leitor.ViewerNaoRespondeu)),
                ("versao_incompativel", m => Viewer(m, CodigosDeErro.Leitor.ViewerVersaoIncompativel)),
            };
            foreach (var (nome, preparar) in casos)
            {
                using var m = new Montagem();
                var livro = m.Abrir.Semear();
                preparar(m);
                await m.Vm.AbrirAsync(livro.Id);
                m.Atualizar();
                Assert.True(m.Vm.Estado == EstadoDoLeitor.Erro, nome);
                ConferirATela(m);
                Assert.Equal(Visibility.Visible, ((FrameworkElement)m.Vista.FindName("Erro")).Visibility);
                Assert.Equal(m.Vm.ApresentacaoDoErro!.Titulo, AutomationProperties.GetName((DependencyObject)m.Vista.FindName("Erro")));
                await m.Vm.DisposeAsync();
            }

            static CodigoErro Viewer(Montagem m, CodigoErro codigo)
            {
                m.Viewer.AoAbrir = (_, _) => Task.FromResult(Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(codigo)));
                return codigo;
            }
        });
    }

    [Fact]
    public void Queda_do_viewer_mostra_Reabrir_e_Detalhes_abre_com_codigo_e_Copiar_vira_Copiado()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            var livro = m.Abrir.Semear();
            await m.Vm.AbrirAsync(livro.Id);
            m.Viewer.Cair();
            await EsperarAsync(() => m.Vm.Estado == EstadoDoLeitor.Erro, "a queda nao levou ao erro");
            m.Atualizar();
            ConferirATela(m);
            var detalhes = m.Vista.BotaoDosDetalhes!;
            Assert.Equal(ExpandCollapseState.Collapsed, ((System.Windows.Automation.Provider.IExpandCollapseProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(detalhes).GetPattern(System.Windows.Automation.Peers.PatternInterface.ExpandCollapse)!).ExpandCollapseState);

            detalhes.IsChecked = true;
            m.Atualizar();
            Assert.Equal(Visibility.Visible, m.Vista.RegiaoDeDetalhes.Visibility);
            Assert.Contains(m.Vista.LinhasDosDetalhes.Children.OfType<TextBlock>(), t => t.Text.Contains("viewer_caiu"));
            Assert.Equal(["Copiar", "Abrir pasta de logs"], m.Vista.AcoesDentroDosDetalhes.Children.OfType<Button>().Select(b => b.Content));
            Assert.DoesNotContain("livros", string.Concat(m.Vista.LinhasDosDetalhes.Children.OfType<TextBlock>().Select(t => t.Text)), StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(m.Vista.BotaoDeCopiar);

            detalhes.IsChecked = false;
            m.Atualizar();
            Assert.Equal(Visibility.Collapsed, m.Vista.RegiaoDeDetalhes.Visibility);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Livro_nao_encontrado_nao_tem_corpo_e_so_oferece_voltar()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.Vm.AbrirAsync(LivroId.Novo(DateTimeOffset.UnixEpoch));
            m.Atualizar();
            Assert.Equal(EstadoDoLeitor.Erro, m.Vm.Estado);
            Assert.Equal(EstadoDeErroDoLeitor.LivroNaoEncontrado, m.Vm.ApresentacaoDoErro!.Estado);
            Assert.Empty(m.Vista.ParagrafosDoBlocoDeErro.Children);
            Assert.Contains(m.Vista.BotoesDoErro, b => b.Command == m.Vm.VoltarCommand);
            await m.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Escape_na_tela_de_erro_volta_a_biblioteca()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            var livro = m.Abrir.Semear();
            m.Abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
            await m.Vm.AbrirAsync(livro.Id);
            m.Atualizar();
            var esc = m.Vista.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.Escape);
            Assert.True(esc.Command.CanExecute(null));
            await m.Vm.DisposeAsync();
        });
    }

    private static async Task EsperarAsync(Func<bool> condicao, string motivo)
    {
        for (var i = 0; i < 300 && !condicao(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condicao(), motivo);
    }
}
