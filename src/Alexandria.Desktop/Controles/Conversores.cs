using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Alexandria.Desktop.Controles;

/// <summary>Texto vazio ou nulo some (Collapsed); com texto, aparece.</summary>
public sealed class TextoParaVisibilidadeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Inverte um booleano (para IsEnabled e semelhantes).</summary>
public sealed class InverterBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>Percentual de 0 a 100 vira fracao de 0 a 1 (largura do filete de progresso por escala).</summary>
public sealed class PercentualParaFracaoConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int percentual ? Math.Clamp(percentual, 0, 100) / 100.0 : 0.0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Percentual maior que zero aparece; zero some (filete de progresso na base da capa).</summary>
public sealed class PercentualParaVisibilidadeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int percentual && percentual > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Verdadeiro quando os dois valores sao iguais (marca da ordenacao escolhida no menu).</summary>
public sealed class SaoIguaisConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Length == 2 && Equals(values[0], values[1]);

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Um numero vira margem so a esquerda (o cabecalho da estante alinha com a primeira capa, que mora em 32 ou 100).</summary>
public sealed class DoubleParaMargemEsquerdaConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        new Thickness(value is double x ? x : 0, 0, 0, 0);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Soma o numero do parametro ao valor (o contorno de hover e de foco e a capa mais 6 ou 8 px: segue a largura da capa).</summary>
public sealed class SomarConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var soma = parameter is string texto && double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0;
        return (value is double d ? d : 0) + soma;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Verdadeiro some (Collapsed); falso aparece (a capa desenhada some quando ha imagem).</summary>
public sealed class InverterBoolParaVisibilidadeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
