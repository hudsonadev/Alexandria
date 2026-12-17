using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// A capa com a imagem da pagina (1.1.0, CAPA-DO-LIVRO 2.4): imagem, veu de noite a 8%, lombada, luz e progresso. O tamanho vem de quem a usa (altura do lugar e largura pela
/// razao da pagina). Sem estado proprio: os quatro valores vem por ligacao do <see cref="Estante.CapaVisivel"/> e do progresso do livro.
/// </summary>
public partial class CapaComImagem : UserControl
{
    public static readonly DependencyProperty ImagemProperty = DependencyProperty.Register(
        nameof(Imagem), typeof(ImageSource), typeof(CapaComImagem), new PropertyMetadata(null));

    public static readonly DependencyProperty ForaDaFaixaProperty = DependencyProperty.Register(
        nameof(ForaDaFaixa), typeof(bool), typeof(CapaComImagem), new PropertyMetadata(false));

    public static readonly DependencyProperty AnimarEntradaProperty = DependencyProperty.Register(
        nameof(AnimarEntrada), typeof(bool), typeof(CapaComImagem), new PropertyMetadata(false));

    public static readonly DependencyProperty PercentualLidoProperty = DependencyProperty.Register(
        nameof(PercentualLido), typeof(int), typeof(CapaComImagem), new PropertyMetadata(0));

    public CapaComImagem() => InitializeComponent();

    /// <summary>A imagem e decorativa (CAPA-DO-LIVRO 6): fica fora das visoes de controle e de conteudo da automacao e sem filhos. O nome do livro vem dos dados do item.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new Decorativo(this);

    private sealed class Decorativo(CapaComImagem dono) : FrameworkElementAutomationPeer(dono)
    {
        protected override string GetClassNameCore() => nameof(CapaComImagem);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;

        protected override List<AutomationPeer>? GetChildrenCore() => null;
    }

    public ImageSource? Imagem
    {
        get => (ImageSource?)GetValue(ImagemProperty);
        set => SetValue(ImagemProperty, value);
    }

    /// <summary>A pagina e mais larga ou mais estreita que a faixa do lugar: a imagem aparece inteira, apoiada embaixo e centrada.</summary>
    public bool ForaDaFaixa
    {
        get => (bool)GetValue(ForaDaFaixaProperty);
        set => SetValue(ForaDaFaixaProperty, value);
    }

    /// <summary>Fade de 200 ms da imagem gerada agora (ligado so quando o movimento nao esta reduzido).</summary>
    public bool AnimarEntrada
    {
        get => (bool)GetValue(AnimarEntradaProperty);
        set => SetValue(AnimarEntradaProperty, value);
    }

    /// <summary>De 0 a 100; zero esconde o trilho.</summary>
    public int PercentualLido
    {
        get => (int)GetValue(PercentualLidoProperty);
        set => SetValue(PercentualLidoProperty, value);
    }
}
