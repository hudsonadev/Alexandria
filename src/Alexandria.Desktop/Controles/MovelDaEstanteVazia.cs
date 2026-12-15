using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// A estante vazia como um movel inteiro (ESTANTE-MADEIRA.md secao 3): cornija, postes, uma lira em pe sobre a tabua, base 32 abaixo
/// e hera nos dois cantos, centrado na area de conteudo. O filho (a mensagem, com o alvo tracejado) fica dentro do vao, sobre a noite;
/// nunca sobre a madeira. A geometria e pura (<see cref="GeometriaDaEstanteVazia"/>).
/// </summary>
public sealed class MovelDaEstanteVazia : Decorator
{
    public static readonly DependencyProperty CompactoProperty = DependencyProperty.Register(
        nameof(Compacto), typeof(bool), typeof(MovelDaEstanteVazia),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange
            | FrameworkPropertyMetadataOptions.AffectsRender));

    private GeometriaDaEstanteVazia _geometria = GeometriaDaEstanteVazia.Calcular(1024, 600, compacto: false);

    public MovelDaEstanteVazia()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SnapsToDevicePixels = true;
    }

    /// <summary>Janela abaixo de 1200: sem liras, postes, cornija e hera.</summary>
    public bool Compacto
    {
        get => (bool)GetValue(CompactoProperty);
        set => SetValue(CompactoProperty, value);
    }

    public GeometriaDaEstanteVazia Geometria => _geometria;

    protected override Size MeasureOverride(Size constraint)
    {
        var tamanho = new Size(double.IsInfinity(constraint.Width) ? 1024 : constraint.Width, double.IsInfinity(constraint.Height) ? 600 : constraint.Height);
        _geometria = GeometriaDaEstanteVazia.Calcular(tamanho.Width, tamanho.Height, Compacto);
        Child?.Measure(_geometria.Mensagem.Size);
        return tamanho;
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        _geometria = GeometriaDaEstanteVazia.Calcular(arrangeSize.Width, arrangeSize.Height, Compacto);
        Child?.Arrange(_geometria.Mensagem);
        return arrangeSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var g = _geometria;
        if (g.ComMoldura)
        {
            DesenhoDaMadeira.Tabua(dc, g.Esquerda, g.Direita, g.TopoDaCornija, cornija: true);
            DesenhoDaMadeira.Poste(dc, g.XDoPosteEsquerdo, g.YDoPosteDeCima, g.AlturaDoPosteDeCima, direita: false);
            DesenhoDaMadeira.Poste(dc, g.XDaLiraDireita, g.YDoPosteDeCima, g.AlturaDoPosteDeCima, direita: true);
            DesenhoDaMadeira.Lira(dc, g.XDaLiraEsquerda, g.YDaLira, direita: false);
            DesenhoDaMadeira.Lira(dc, g.XDaLiraDireita, g.YDaLira, direita: true);
            DesenhoDaMadeira.Poste(dc, g.XDoPosteEsquerdo, g.YDoPosteDeBaixo, g.AlturaDoPosteDeBaixo, direita: false);
            DesenhoDaMadeira.Poste(dc, g.XDaLiraDireita, g.YDoPosteDeBaixo, g.AlturaDoPosteDeBaixo, direita: true);
        }

        DesenhoDaMadeira.Tabua(dc, g.Esquerda, g.Direita, g.YDaTabua, cornija: false);
        DesenhoDaMadeira.Base(dc, g.Esquerda, g.Direita, g.YDaBase);
        if (g.ComMoldura)
        {
            DesenhoDaMadeira.HeraDeCima(dc, g.X + 9, g.TopoDaCornija - 32);
            DesenhoDaMadeira.HeraDeBaixo(dc, g.XDaLiraDireita - 80, g.YDaBase - 99);
        }
    }
}
