using System.Windows;
using Alexandria.Application.Catalogo;
using Alexandria.Domain;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Views;

namespace Alexandria.Desktop.Tests.Estante;

/// <summary>Testes de interface em thread STA: o XAML carrega, os recursos resolvem e a acessibilidade esta presente.</summary>
[Collection(ColecaoWpf.Nome)]
public sealed class EstanteViewUiTests
{
    private static void Sta(Action acao) => RegistroDeServicosTests.EmThreadSta(acao);

    private static T? Achar<T>(DependencyObject raiz, Func<T, bool> criterio) where T : DependencyObject
    {
        if (raiz is T t && criterio(t))
        {
            return t;
        }

        var n = VisualTreeHelper.GetChildrenCount(raiz);
        for (var i = 0; i < n; i++)
        {
            if (Achar(VisualTreeHelper.GetChild(raiz, i), criterio) is { } achado)
            {
                return achado;
            }
        }

        return null;
    }

    private static EstanteView Montar(Cenario c, double largura = 1280, double altura = 800)
    {
        var view = new EstanteView { DataContext = c.Estante, Width = largura, Height = altura };
        view.Measure(new Size(largura, altura));
        view.Arrange(new Rect(0, 0, largura, altura));
        view.UpdateLayout();
        return view;
    }

    [Fact]
    public void A_view_instancia_com_o_ViewModel_e_resolve_todos_os_recursos()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var view = Montar(c);
            foreach (var chave in new[] { "Noite", "Pedra", "Ouro", "Marmore", "Tinta2", "Tinta3", "Terracota", "FonteDisplay", "FonteTexto", "Capa", "ItemDaGrade", "BotaoPrimario", "FocoOuro" })
            {
                Assert.NotNull(view.TryFindResource(chave));
            }
        });
    }

    [Fact]
    public void Tema_tem_as_cores_do_G3_e_contraste_AA_do_texto_secundario()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var view = Montar(c);
            Assert.Equal(Color.FromRgb(0x0E, 0x17, 0x26), ((SolidColorBrush)view.FindResource("Noite")).Color);
            Assert.Equal(Color.FromRgb(0xD9, 0xA4, 0x41), ((SolidColorBrush)view.FindResource("Ouro")).Color);

            double L(Color k)
            {
                static double f(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
                return 0.2126 * f(k.R) + 0.7152 * f(k.G) + 0.0722 * f(k.B);
            }

            double Contraste(string a, string b)
            {
                var la = L(((SolidColorBrush)view.FindResource(a)).Color);
                var lb = L(((SolidColorBrush)view.FindResource(b)).Color);
                return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
            }

            Assert.True(Contraste("Marmore", "Noite") >= 7);
            Assert.True(Contraste("Tinta2", "Noite") >= 4.5);
            Assert.True(Contraste("Tinta3", "Noite") >= 4.5);
            Assert.True(Contraste("Tinta3", "Pedra") >= 4.5);
            Assert.True(Contraste("Ouro", "Noite") >= 3);
        });
    }

    [Fact]
    public void Controles_principais_tem_nome_acessivel()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var view = Montar(c);

            var importar = Achar<Button>(view, b => AutomationProperties.GetName(b) == "Importar PDF");
            Assert.NotNull(importar);
            var busca = Achar<TextBox>(view, t => t.Name == "CaixaDeBusca");
            Assert.NotNull(busca);
            Assert.Equal("Buscar por título ou autor", AutomationProperties.GetName(busca));
            Assert.Equal("Ctrl+F", AutomationProperties.GetAcceleratorKey(busca));
            Assert.Equal("Estante", AutomationProperties.GetName(view));
        });
    }

    [Fact]
    public void A_barra_fica_compacta_abaixo_de_1200()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            Assert.True(Montar(c, 1100, 760).BarraCompacta);
            Assert.False(Montar(c, 1280, 800).BarraCompacta);
        });
    }

    [Fact]
    public void A_grade_gera_um_item_com_nome_acessivel_por_livro_e_a_faixa_Continuar()
    {
        Sta(() =>
        {
            using var c = new Cenario();
            var lido = Dados.Resumo("Dom Casmurro", "Machado de Assis", pagina: 10);
            c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(
                Dados.EstadoComContinuar(lido, lido, Dados.Resumo("Outro", null), Dados.Resumo("Escaneado", "X", situacao: Alexandria.Domain.SituacaoTexto.SemCamadaDeTexto)));
            c.Estante.CarregarAsync().GetAwaiter().GetResult();
            var view = Montar(c);

            var itens = new List<ListBoxItem>();
            void Coletar(DependencyObject o)
            {
                if (o is ListBoxItem li) { itens.Add(li); }
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { Coletar(VisualTreeHelper.GetChild(o, i)); }
            }

            Coletar(view);
            Assert.Equal(3, itens.Count);
            Assert.All(itens, li => Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(li))));
            Assert.Contains(itens, li => AutomationProperties.GetName(li).Contains("Dom Casmurro"));
        });
    }
}
