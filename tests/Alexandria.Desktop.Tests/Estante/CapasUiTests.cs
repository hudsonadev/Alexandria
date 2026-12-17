using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Alexandria.Application.Capas;
using Alexandria.Application.Catalogo;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Leitor;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Estante;

/// <summary>A capa com imagem na grade e no Continuar, e a secao "Capa" de Editar informacoes, na tela real (CAPA-DO-LIVRO 2, 4 e 6).</summary>
[Collection(ColecaoWpf.Nome)]
public sealed class CapasUiTests
{
    private static void Sta(Action acao) => RegistroDeServicosTests.EmThreadSta(acao);

    private static List<T> Todos<T>(DependencyObject raiz) where T : DependencyObject
    {
        var lista = new List<T>();
        void Visitar(DependencyObject o)
        {
            if (o is T t)
            {
                lista.Add(t);
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                Visitar(VisualTreeHelper.GetChild(o, i));
            }
        }

        Visitar(raiz);
        return lista;
    }

    /// <summary>Congelada, como as do app: pode ser criada em qualquer thread.</summary>
    private static ImageSource Imagem()
    {
        var imagem = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Gray8, null, new byte[4], 2);
        imagem.Freeze();
        return imagem;
    }

    private static EstanteView Montar(Cenario c, double largura, double altura)
    {
        var view = new EstanteView { DataContext = c.Estante, Width = largura, Height = altura };
        view.Measure(new Size(largura, altura));
        view.Arrange(new Rect(0, 0, largura, altura));
        view.UpdateLayout();
        return view;
    }

    private static void Reorganizar(UIElement view, double largura, double altura)
    {
        view.Measure(new Size(largura, altura));
        view.Arrange(new Rect(0, 0, largura, altura));
        view.UpdateLayout();
    }

    private static async Task<Cenario> ComLivros(int quantos, bool comContinuar = false)
    {
        var c = new Cenario();
        var livros = Enumerable.Range(1, quantos).Select(i => Dados.Resumo("Livro " + i, "Autor " + i, pagina: i == 1 ? 12 : null)).ToArray();
        await c.CarregarCom(comContinuar ? Dados.EstadoComContinuar(livros[0], livros) : Dados.Estado(livros));
        return c;
    }

    [Fact]
    public async Task A_grade_tem_6_colunas_em_1280_e_5_em_1024()
    {
        using var c = await ComLivros(14);
        var colunas = new List<int>();
        Sta(() =>
        {
            foreach (var (largura, altura) in new[] { (1280.0, 720.0), (1024.0, 700.0) })
            {
                var view = Montar(c, largura, altura);
                var itens = Todos<CapaDaGrade>(view);
                Assert.Equal(14, itens.Count);
                var primeiraFileira = itens.Select(i => i.TranslatePoint(new Point(0, 0), view).Y).Min();
                colunas.Add(itens.Count(i => Math.Abs(i.TranslatePoint(new Point(0, 0), view).Y - primeiraFileira) < 1));
            }
        });

        Assert.Equal([6, 5], colunas);
    }

    [Fact]
    public async Task Livro_com_imagem_mostra_a_capa_com_a_largura_da_pagina_a_esquerda_da_coluna_de_132_e_a_legenda_de_120()
    {
        using var c = await ComLivros(2);
        c.Estante.Livros[0].Capa.Definir(Imagem(), 236, 336, animar: false); // 118
        Sta(() =>
        {
            var view = Montar(c, 1280, 720);
            var com = Todos<CapaDaGrade>(view).First(i => ReferenceEquals(i.DataContext, c.Estante.Livros[0]));
            var sem = Todos<CapaDaGrade>(view).First(i => ReferenceEquals(i.DataContext, c.Estante.Livros[1]));

            var capa = Assert.Single(Todos<CapaComImagem>(com), x => x.Visibility == Visibility.Visible);
            Assert.InRange(capa.ActualWidth, 117, 119);
            Assert.InRange(capa.ActualHeight, 167, 169);
            Assert.Equal(0, capa.TranslatePoint(new Point(0, 0), com).X); // a esquerda da coluna
            Assert.InRange(com.ActualWidth, 131, 133);
            Assert.Equal(118, com.LarguraDaCapa);

            // O livro sem imagem continua com a capa desenhada de 120 e sem o controle da imagem.
            Assert.DoesNotContain(Todos<CapaComImagem>(sem), x => x.Visibility == Visibility.Visible);
            Assert.Equal(120, sem.LarguraDaCapa);
            Assert.InRange(sem.ActualWidth, 131, 133);

            var legenda = Todos<TextBlock>(com).First(t => t.Text == "Livro 1" && t.FontSize == 13);
            Assert.True(legenda.ActualWidth <= 120);
        });
    }

    [Fact]
    public async Task Capa_de_paisagem_fica_inteira_apoiada_embaixo_e_o_progresso_aparece_sobre_o_veu()
    {
        using var c = await ComLivros(1);
        c.Estante.Livros[0].Capa.Definir(Imagem(), 433, 336, animar: false); // fora da faixa: 132, imagem inteira
        Sta(() =>
        {
            var view = Montar(c, 1280, 720);
            var capa = Assert.Single(Todos<CapaComImagem>(view), x => x.Visibility == Visibility.Visible);
            var imagem = Todos<Image>(capa).Single();
            Assert.Equal(Stretch.Uniform, imagem.Stretch);
            Assert.Equal(VerticalAlignment.Bottom, imagem.VerticalAlignment);
            Assert.Equal(HorizontalAlignment.Center, imagem.HorizontalAlignment);
            Assert.InRange(capa.ActualWidth, 131, 133);

            // Camadas: veu a 8% (so sobre a imagem), lombada de 6 px e o trilho de progresso de 4 px depois do veu (acima dele).
            var raiz = Todos<Grid>(capa).First(g => g.Children.OfType<Rectangle>().Any(r => r.Name == "Veu"));
            var filhos = raiz.Children.Cast<UIElement>().ToList();
            var veu = Assert.IsType<Rectangle>(filhos.Single(f => f is FrameworkElement { Name: "Veu" }));
            Assert.Equal(Color.FromArgb(0x14, 0x0E, 0x17, 0x26), ((SolidColorBrush)veu.Fill).Color);
            var lombada = filhos.OfType<Rectangle>().Single(f => f.Name == "Lombada");
            Assert.Equal(6, lombada.Width);
            var progresso = filhos.OfType<Grid>().Single(f => f.Name == "Progresso");
            Assert.True(filhos.IndexOf(progresso) > filhos.IndexOf(veu));
            Assert.Equal(4, progresso.Height);
        });
    }

    [Fact]
    public async Task A_imagem_da_capa_e_decorativa_e_o_nome_do_item_continua_titulo_autor_e_percentual()
    {
        using var c = await ComLivros(1);
        c.Estante.Livros[0].Capa.Definir(Imagem(), 236, 336, animar: false);
        Sta(() =>
        {
            var view = Montar(c, 1280, 720);
            var item = Todos<CapaDaGrade>(view).Single();
            Assert.Equal("Livro 1, Autor 1, 12% lido", System.Windows.Automation.AutomationProperties.GetName(item));

            var capa = Assert.Single(Todos<CapaComImagem>(view), x => x.Visibility == Visibility.Visible);
            var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(capa);
            Assert.False(peer.IsControlElement());
            Assert.False(peer.IsContentElement());
            Assert.True(peer.GetChildren() is null or { Count: 0 });
        });
    }

    [Fact]
    public async Task O_Continuar_tem_a_vaga_fixa_de_113_e_o_texto_comeca_em_x_177_com_ou_sem_imagem()
    {
        using var c = await ComLivros(3, comContinuar: true);
        var posicoes = new List<double>();
        Sta(() =>
        {
            var view = Montar(c, 1280, 720);
            double TextoX()
            {
                var titulo = Todos<TextBlock>(view).First(t => t.Text == "Livro 1" && t.FontSize == 32);
                DependencyObject pai = titulo;
                while (pai is not Button)
                {
                    pai = VisualTreeHelper.GetParent(pai);
                }

                return titulo.TranslatePoint(new Point(0, 0), (Button)pai).X;
            }

            posicoes.Add(TextoX()); // capa desenhada (100 de largura)
            c.Estante.CapaDoContinuar.Definir(Imagem(), 433, 336, animar: false); // 113
            Reorganizar(view, 1280, 720);
            posicoes.Add(TextoX());
            c.Estante.CapaDoContinuar.Definir(Imagem(), 236, 336, animar: false); // 101
            Reorganizar(view, 1280, 720);
            posicoes.Add(TextoX());

            var capa = Assert.Single(Todos<CapaComImagem>(view), i => i.Visibility == Visibility.Visible && i.ActualHeight > 140);
            Assert.InRange(capa.ActualWidth, 100, 102);
            Assert.InRange(capa.ActualHeight, 143, 145);
        });

        Assert.All(posicoes, x => Assert.InRange(x, 176, 178));
    }

    // ---------- Editar informacoes ----------

    private sealed class Cenario2 : IDisposable
    {
        public ConsultarFalsa Consultar { get; } = new();

        public CapaFalsa Capa { get; } = new();

        public EstanteViewModel Estante { get; }

        public LivroResumo Livro { get; } = Dados.Resumo("Meditações", "Marco Aurélio", total: 340);

        public Cenario2(EscolhaDaCapa salva)
        {
            Capa.Atual = new CapaDoLivro(Livro.Id, salva, 340);
            Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(Livro));
            Estante = new EstanteViewModel(
                Consultar, new PrevisaoFalsa(), new RemoverFalso(), new EditarFalso(), new ImportarFalso(), new DespachanteImediato(), new SeletorFalso(), new ExploradorFalso(),
                new RelogioManual(), NullLogger<EstanteViewModel>.Instance, null, Capa, Capa);
        }

        public void Dispose() => Estante.Dispose();
    }

    private static async Task<(Cenario2 Cenario, EdicaoViewModel Dialogo, Task Tarefa)> AbrirEdicao(EscolhaDaCapa salva)
    {
        var c = new Cenario2(salva);
        await c.Estante.CarregarAsync();
        var tarefa = c.Estante.EditarLivroCommand.ExecuteAsync(c.Estante.Livros[0]);
        await Cenario.AguardarAsync(() => c.Estante.Dialogos.Atual is EdicaoViewModel, "o dialogo abriu");
        return (c, (EdicaoViewModel)c.Estante.Dialogos.Atual!, tarefa);
    }

    private static CamadaDeDialogos Camada(EstanteViewModel estante)
    {
        var camada = new CamadaDeDialogos { DataContext = estante, Width = 1280, Height = 720 };
        Reorganizar(camada, 1280, 720);
        return camada;
    }

    [Fact]
    public async Task Editar_informacoes_mostra_a_secao_Capa_com_as_duas_opcoes_do_livro_na_pagina_1()
    {
        var (c, dialogo, tarefa) = await AbrirEdicao(EscolhaDaCapa.Primeira);
        using var _ = c;
        Sta(() =>
        {
            var camada = Camada(c.Estante);
            var radios = Todos<RadioButton>(camada);
            Assert.Equal(["Página 1", "Capa desenhada, título e autor"], radios.Where(r => r.Visibility == Visibility.Visible).Select(r => System.Windows.Automation.AutomationProperties.GetName(r)));
            Assert.True(radios[0].IsChecked);
            var textos = Todos<TextBlock>(camada).Select(t => t.Text).ToList();
            Assert.Contains("Capa", textos);
            Assert.Contains(CapaNaEdicaoViewModel.TextoDeAjuda, textos);
            Assert.DoesNotContain("Página 37", textos);

            // O cartao de 480 e a miniatura de 101 de altura apoiada embaixo.
            var cartao = Todos<ContentControl>(camada).First(x => x.Width == 480);
            Assert.Equal(480, cartao.ActualWidth);
            Assert.InRange(Todos<Grid>(camada).First(g => g.Height == 101).ActualHeight, 100, 102);
        });

        dialogo.Cancelar();
        await tarefa;
    }

    [Fact]
    public async Task Com_outra_pagina_salva_aparece_Pagina_N_marcada_e_a_ordem_do_Tab_e_a_visual()
    {
        var (c, dialogo, tarefa) = await AbrirEdicao(EscolhaDaCapa.DaPagina(37));
        using var _ = c;
        Sta(() =>
        {
            var camada = Camada(c.Estante);
            var radios = Todos<RadioButton>(camada);
            Assert.Equal(3, radios.Count(r => r.Visibility == Visibility.Visible));
            Assert.Equal("Página 37, escolhida no Leitor", System.Windows.Automation.AutomationProperties.GetName(radios[1]));
            Assert.True(radios[1].IsChecked);

            // Ordem visual de cima para baixo = ordem do arbol visual = ordem do Tab; Titulo e Autor vem depois da secao Capa.
            var ys = radios.Select(r => r.TranslatePoint(new Point(0, 0), camada).Y).ToList();
            Assert.Equal(ys.OrderBy(y => y), ys);
            var campo = Todos<TextBox>(camada).First();
            Assert.True(campo.TranslatePoint(new Point(0, 0), camada).Y > ys.Max());
        });

        dialogo.Cancelar();
        await tarefa;
    }

    [Fact]
    public async Task Escolher_Capa_desenhada_e_salvar_grava_a_escolha_e_a_Estante_recarrega()
    {
        var (c, dialogo, tarefa) = await AbrirEdicao(EscolhaDaCapa.Primeira);
        using var _ = c;
        var consultasAntes = c.Consultar.Consultas.Count;

        dialogo.Capa!.EhDesenhada = true;
        await dialogo.SalvarCommand.ExecuteAsync(null);
        await tarefa;

        Assert.Equal(EscolhaDaCapa.Desenhada, c.Capa.Atual!.Escolha);
        Assert.Equal(consultasAntes + 1, c.Consultar.Consultas.Count);
        Assert.Null(c.Estante.Dialogos.Atual);
    }
}
