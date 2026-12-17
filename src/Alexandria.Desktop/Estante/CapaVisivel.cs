using System.Windows.Media;
using Alexandria.Application.Capas;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Alexandria.Desktop.Estante;

/// <summary>
/// O que a tela precisa saber da capa de UM lugar (grade, faixa Continuar ou miniatura de Editar informacoes): se ha imagem da pagina, a largura da caixa e se a pagina
/// cabe na faixa do lugar (CAPA-DO-LIVRO 2.1). Sem imagem, a caixa tem a largura da capa desenhada (120, 100 ou 72) e a tela mostra a capa desenhada.
/// Alterado so na thread da interface.
/// </summary>
public sealed partial class CapaVisivel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemImagem))]
    private ImageSource? _imagem;

    [ObservableProperty]
    private double _largura;

    /// <summary>A pagina e mais larga ou mais estreita que a faixa do lugar: a imagem aparece inteira (Uniform), apoiada embaixo e centrada, sobre o fundo.</summary>
    [ObservableProperty]
    private bool _foraDaFaixa;

    /// <summary>
    /// Verdadeiro so quando a imagem acabou de ser gerada (200 ms de opacidade). Do cache a troca e sem animacao; com movimento reduzido tambem.
    /// Definido DEPOIS de <see cref="Imagem"/>, na mesma passada da thread da interface.
    /// </summary>
    [ObservableProperty]
    private bool _animarEntrada;

    public CapaVisivel(LugarDaCapa lugar)
    {
        Lugar = lugar;
        Medidas = MedidasDaCapa.Do(lugar);
        _largura = Medidas.LarguraDaDesenhada;
    }

    public LugarDaCapa Lugar { get; }

    public MedidasDoLugar Medidas { get; }

    public double Altura => Medidas.Altura;

    public bool TemImagem => Imagem is not null;

    /// <summary>Poe a imagem da pagina (largura e altura em pixels do JPEG, para a largura da caixa). <paramref name="animar"/>: fade de 200 ms.</summary>
    public void Definir(ImageSource imagem, int larguraDoJpeg, int alturaDoJpeg, bool animar)
    {
        ArgumentNullException.ThrowIfNull(imagem);
        AnimarEntrada = false;
        Largura = MedidasDaCapa.Largura(Lugar, larguraDoJpeg, alturaDoJpeg);
        ForaDaFaixa = MedidasDaCapa.ForaDaFaixa(Lugar, larguraDoJpeg, alturaDoJpeg);
        Imagem = imagem;
        AnimarEntrada = animar;
    }

    /// <summary>Volta a capa desenhada (carregando, falha, escolha "capa desenhada" ou sem PDF e sem cache).</summary>
    public void Limpar()
    {
        AnimarEntrada = false;
        Imagem = null;
        ForaDaFaixa = false;
        Largura = Medidas.LarguraDaDesenhada;
    }
}
