using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Alexandria.Application.Capas;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>O menu da pagina e o aviso de "Usar esta pagina como capa" na tela do Leitor (CAPA-DO-LIVRO 5): textos exatos, medidas e estados.</summary>
[Collection(ColecaoWpf.Nome)]
public sealed class LeitorCapaUiTests
{
    private sealed class Montagem : IDisposable
    {
        private readonly Cenario _c = new();

        public Montagem()
        {
            var registro = new Registro();
            var salvar = new SalvarEmMemoria(registro);
            Abrir = new AbrirEmMemoria(salvar);
            Viewer = new ViewerFalso(registro);
            Capa = new CapaFalsa();
            Vm = new LeitorViewModel(
                Abrir, salvar, new MarcadoresEmMemoria(), new MarcadoresEmMemoria(), new JanelaFalsa(registro, Viewer), new ShellFalso(registro), new RelogioManual(), NullLoggerFactory.Instance,
                null, new ColaboradoresDoLeitor { ObterCapa = Capa, DefinirCapa = Capa });
            Vista = new LeitorView { DataContext = Vm, Width = 1280, Height = 768 };
            Vista.Measure(new Size(1280, 768));
            Vista.Arrange(new Rect(0, 0, 1280, 768));
            Vista.UpdateLayout();
        }

        public AbrirEmMemoria Abrir { get; }

        public ViewerFalso Viewer { get; }

        public CapaFalsa Capa { get; }

        public LeitorViewModel Vm { get; }

        public LeitorView Vista { get; }

        public async Task AbrirLivroAsync()
        {
            var livro = Abrir.Semear(340);
            Capa.Atual = new CapaDoLivro(livro.Id, EscolhaDaCapa.Primeira, 340);
            await Vm.AbrirAsync(livro.Id);
        }

        public void Dispose() => _c.Dispose();
    }

    private static MenuItem Item(Montagem m) => Assert.IsType<MenuItem>(m.Vista.MenuDaPaginaDoLeitor.Items[0]);

    [Fact]
    public void O_menu_da_pagina_tem_260_de_largura_o_item_de_32_e_o_texto_exato()
    {
        LeitorViewUiTests.Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync();
            m.Viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(7, 100, 100));
            await AjudaDeUi.EsperarAsync(() => m.Vm.TextoDoItemDoMenuDaCapa == "Usar esta página como capa", "texto do item");

            var menu = m.Vista.MenuDaPaginaDoLeitor;
            Assert.Equal(260, menu.Width);
            Assert.Single(menu.Items);
            var item = Item(m);
            Assert.Equal("Usar esta página como capa", item.Header);
            Assert.Equal(32, item.Height);
            Assert.True(item.IsEnabled);
            Assert.Same(m.Vm.UsarPaginaComoCapaCommand, item.Command);
        });
    }

    [Fact]
    public void Na_pagina_que_ja_e_a_capa_o_item_fica_desabilitado_com_o_texto_trocado()
    {
        LeitorViewUiTests.Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync();
            m.Viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(1, 100, 100)); // a pagina 1 e a capa padrao
            await AjudaDeUi.EsperarAsync(() => m.Vm.PaginaDoMenuJaEhACapa, "pagina ja e a capa");

            var item = Item(m);
            Assert.Equal("Esta página é a capa", item.Header);
            Assert.False(item.IsEnabled);
        });
    }

    [Fact]
    public void Depois_de_escolher_o_aviso_diz_a_pagina_e_a_orientacao_sem_nenhuma_acao()
    {
        LeitorViewUiTests.Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync();
            m.Viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(37, 100, 100));
            await AjudaDeUi.EsperarAsync(() => m.Vm.TextoDoItemDoMenuDaCapa.Length > 0 && !m.Vm.PaginaDoMenuJaEhACapa, "menu pedido");

            await m.Vm.UsarPaginaComoCapaAsync();
            m.Vista.UpdateLayout();

            var aviso = m.Vista.AvisoDaCapaDoLeitor;
            // O Popup so abre de verdade dentro de uma janela carregada: aqui conferimos o que o liga ao ViewModel.
            Assert.True(m.Vm.AvisoDaCapaVisivel);
            Assert.Equal(System.Windows.Data.BindingStatus.Active, System.Windows.Data.BindingOperations.GetBindingExpression(aviso, System.Windows.Controls.Primitives.Popup.IsOpenProperty)!.Status);
            var textos = AjudaDeUi.Descendentes<TextBlock>(m.Vista.BlocoDoAvisoDaCapa).Select(t => t.Text).ToList();
            Assert.Equal(["A página 37 agora é a capa deste livro.", "Para voltar à página 1: Editar informações, na Estante."], textos);
            Assert.Empty(AjudaDeUi.Descendentes<Button>(m.Vista.BlocoDoAvisoDaCapa)); // sem acao: nao ha botao nem link
            Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(m.Vista.BlocoDoAvisoDaCapa));
            Assert.Equal(3, m.Vista.BlocoDoAvisoDaCapa.BorderThickness.Left);
            Assert.Equal(Color.FromRgb(0xD9, 0xA4, 0x41), ((SolidColorBrush)m.Vista.BlocoDoAvisoDaCapa.BorderBrush).Color);
        });
    }

    [Fact]
    public void O_aviso_de_falha_usa_o_terracota()
    {
        LeitorViewUiTests.Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirLivroAsync();
            m.Capa.Falhar = true;
            m.Viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(37, 100, 100));
            await AjudaDeUi.EsperarAsync(() => !m.Vm.PaginaDoMenuJaEhACapa && m.Vm.TextoDoItemDoMenuDaCapa == "Usar esta página como capa", "menu pedido");

            await m.Vm.UsarPaginaComoCapaAsync();
            m.Vista.UpdateLayout();

            Assert.True(m.Vm.AvisoDaCapaVisivel);
            Assert.NotEqual(Color.FromRgb(0xD9, 0xA4, 0x41), ((SolidColorBrush)m.Vista.BlocoDoAvisoDaCapa.BorderBrush).Color);
        });
    }
}
