using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Alexandria.Application.Busca;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// O trecho de uma ocorrencia na lista "Resultados" (E5-4): Segoe 13 tinta2, ate 2 linhas (reticencias do WPF no corte), "…" no comeco se o texto continua antes
/// e no fim se continua depois; a marca principal em 600 marmore e as outras marcas do trecho em 600 tinta2 (<c>BUSCA-NO-LEITOR.md</c> 5.2). Atribua <see cref="Trecho"/>.
/// </summary>
public sealed class TrechoDeBusca : TextBlock
{
    private static readonly Brush Marmore = Congelar("#EDE6D6");
    private static readonly Brush Tinta2 = Congelar("#B7AE9C");

    public static readonly DependencyProperty TrechoProperty = DependencyProperty.Register(
        nameof(Trecho), typeof(TrechoMarcado), typeof(TrechoDeBusca), new PropertyMetadata(null, (d, _) => ((TrechoDeBusca)d).Montar()));

    public TrechoDeBusca()
    {
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        LineHeight = 18;
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        MaxHeight = 36; // ate 2 linhas
        TextWrapping = TextWrapping.Wrap;
        TextTrimming = TextTrimming.CharacterEllipsis;
        Foreground = Tinta2;
    }

    public TrechoMarcado? Trecho
    {
        get => (TrechoMarcado?)GetValue(TrechoProperty);
        set => SetValue(TrechoProperty, value);
    }

    private void Montar()
    {
        Inlines.Clear();
        if (Trecho is not { } trecho)
        {
            return;
        }

        if (trecho.ComecaNoMeio)
        {
            Inlines.Add(new Run("…"));
        }

        var texto = trecho.Texto;
        var cursor = 0;
        for (var i = 0; i < trecho.Marcas.Count; i++)
        {
            var marca = trecho.Marcas[i];
            if (marca.Inicio < cursor || marca.Inicio + marca.Tamanho > texto.Length)
            {
                continue; // marca fora do texto ou sobreposta: nunca derruba a tela
            }

            if (marca.Inicio > cursor)
            {
                Inlines.Add(new Run(texto[cursor..marca.Inicio]));
            }

            Inlines.Add(new Run(texto.Substring(marca.Inicio, marca.Tamanho))
            {
                FontWeight = FontWeights.SemiBold,
                Foreground = i == trecho.IndiceDaMarcaPrincipal ? Marmore : Tinta2,
            });
            cursor = marca.Inicio + marca.Tamanho;
        }

        if (cursor < texto.Length)
        {
            Inlines.Add(new Run(texto[cursor..]));
        }

        if (trecho.TerminaNoMeio)
        {
            Inlines.Add(new Run("…"));
        }
    }

    private static Brush Congelar(string cor)
    {
        var pincel = new SolidColorBrush((Color)ColorConverter.ConvertFromString(cor));
        pincel.Freeze();
        return pincel;
    }
}
