namespace Alexandria.Desktop.Composicao;

public interface IVerificadorDeWebView2
{
    /// <summary>Versao do WebView2 Runtime instalado, ou null se nao houver. Nunca baixa nada.</summary>
    string? VersaoInstalada();
}
