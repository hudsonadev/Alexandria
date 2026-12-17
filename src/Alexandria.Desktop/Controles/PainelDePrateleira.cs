using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// Painel da grade da Estante de madeira (ESTANTE-MADEIRA.md secao 3). Cada andar tem altura fixa de 284; a madeira (cornija, tabuas,
/// liras, postes, base, hera e a sombra de contato das capas) e pintada aqui, no OnRender, antes dos filhos: nenhum UIElement
/// extra e nenhum efeito por capa. Janela abaixo de 1200 (<see cref="Compacto"/>): so tabuas e base. A geometria e pura e testada
/// em <see cref="GeometriaDaEstante"/>.
/// </summary>
public sealed class PainelDePrateleira : Panel
{
    public static readonly DependencyProperty CompactoProperty = DependencyProperty.Register(
        nameof(Compacto), typeof(bool), typeof(PainelDePrateleira),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange
            | FrameworkPropertyMetadataOptions.AffectsRender));

    private GeometriaDaEstante _geometria = GeometriaDaEstante.Calcular(1024, 0, compacto: false);
    private GeometriaDaEstante? _desenhada;

    public PainelDePrateleira()
    {
        // A lira e reduzida 2,2x: em Linear ela serrilha.
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SnapsToDevicePixels = true;
    }

    /// <summary>Janela abaixo de 1200: sem liras, postes, cornija e hera; so tabuas e base.</summary>
    public bool Compacto
    {
        get => (bool)GetValue(CompactoProperty);
        set => SetValue(CompactoProperty, value);
    }

    /// <summary>Colunas da ultima medicao (para a navegacao por setas).</summary>
    public int Colunas => _geometria.Colunas;

    public GeometriaDaEstante Geometria => _geometria;

    /// <summary>A geometria usada no ultimo OnRender (para o teste conferir que a madeira acompanha as capas).</summary>
    internal GeometriaDaEstante? GeometriaDesenhada => _desenhada;

    /// <summary>
    /// Entrou ou saiu uma capa: a madeira depende da quantidade de itens (colunas usadas, fileiras), mas adicionar filho invalida
    /// so medida e organizacao, nao o desenho. Sem isto a moldura ficava com a geometria antiga ate a janela ser redimensionada.
    /// </summary>
    protected override void OnVisualChildrenChanged(DependencyObject visualAdded, DependencyObject visualRemoved)
    {
        base.OnVisualChildrenChanged(visualAdded, visualRemoved);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _geometria = GeometriaDaEstante.Calcular(availableSize.Width, InternalChildren.Count, Compacto);
        var item = new Size(GeometriaDaEstante.LarguraDaCapa, GeometriaDaEstante.AlturaDoItem);
        foreach (UIElement filho in InternalChildren)
        {
            filho.Measure(item);
        }

        var largura = double.IsInfinity(availableSize.Width) ? _geometria.Direita : availableSize.Width;
        return new Size(largura, _geometria.Altura);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var anterior = _geometria;
        _geometria = GeometriaDaEstante.Calcular(finalSize.Width, InternalChildren.Count, Compacto);
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Arrange(_geometria.Item(i));
        }

        if (!MesmaMadeira(anterior, _geometria))
        {
            InvalidateVisual();
        }

        Publicar();
        return finalSize;
    }

    /// <summary>Avisa a lista dona deste painel onde esta a primeira capa (o cabecalho alinha com ela).</summary>
    private void Publicar()
    {
        if (ItemsControl.GetItemsOwner(this) is GradeDeLivros grade)
        {
            grade.XDaPrimeiraCapa = _geometria.X0;
        }
    }

    /// <summary>A largura da capa do item: a do <see cref="CapaDaGrade"/> (100 a 132 com imagem, 120 desenhada); sem ela, a coluna inteira.</summary>
    private static double LarguraDaCapaDe(UIElement filho) =>
        filho is CapaDaGrade { LarguraDaCapa: > 0 } capa ? Math.Min(capa.LarguraDaCapa, GeometriaDaEstante.LarguraDaCapa) : GeometriaDaEstante.LarguraDaCapa;

    private static bool MesmaMadeira(GeometriaDaEstante a, GeometriaDaEstante b) =>
        a.ComMoldura == b.ComMoldura && a.Colunas == b.Colunas && a.ColunasUsadas == b.ColunasUsadas && a.Fileiras == b.Fileiras
        && a.Esquerda == b.Esquerda && a.Direita == b.Direita;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var g = _geometria;
        _desenhada = g;
        if (g.Fileiras == 0)
        {
            return;
        }

        // Camada 0 (de tras para a frente): cornija, postes e tabuas de cada andar, base.
        if (g.ComMoldura)
        {
            DesenhoDaMadeira.Tabua(dc, g.Esquerda, g.Direita, g.YDaCornija, cornija: true);
        }

        for (var f = 0; f < g.Fileiras; f++)
        {
            var yTabua = g.YDaTabua(f);
            if (g.ComMoldura)
            {
                var ultima = f == g.Fileiras - 1;
                var altura = (ultima ? 12 + GeometriaDaEstante.AlturaDaLegenda + 32 : GeometriaDaEstante.PassoDaFileira - 16 - 168 + 4 - 20) + 4;
                var y = yTabua + GeometriaDaEstante.AlturaDaTabua - 2;
                DesenhoDaMadeira.Poste(dc, g.XDoPosteEsquerdo, y, altura, direita: false);
                DesenhoDaMadeira.Poste(dc, g.XDaLiraDireita, y, altura, direita: true);
            }

            DesenhoDaMadeira.Tabua(dc, g.Esquerda, g.Direita, yTabua, cornija: false);
        }

        DesenhoDaMadeira.Base(dc, g.Esquerda, g.Direita, g.YDaBase);

        // Camada 1: as liras, em pe sobre cada tabua.
        if (g.ComMoldura)
        {
            for (var f = 0; f < g.Fileiras; f++)
            {
                var y = g.TopoDaFileira(f) - 4;
                DesenhoDaMadeira.Lira(dc, g.XDaLiraEsquerda, y, direita: false);
                DesenhoDaMadeira.Lira(dc, g.XDaLiraDireita, y, direita: true);
            }
        }

        // Camada 2: sombra de contato de cada capa (na largura dela) e, por cima, a hera.
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            DesenhoDaMadeira.SombraDeContato(dc, g.Capa(i, LarguraDaCapaDe(InternalChildren[i])));
        }

        if (g.ComMoldura)
        {
            DesenhoDaMadeira.HeraDeCima(dc, 9, g.YDaCornija - 32);
            DesenhoDaMadeira.HeraDeBaixo(dc, g.XDaLiraDireita - 80, g.YDaBase - 99);
        }
    }
}
