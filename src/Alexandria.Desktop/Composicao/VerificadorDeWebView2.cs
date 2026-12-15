using Microsoft.Web.WebView2.Core;

namespace Alexandria.Desktop.Composicao;

/// <summary>Consulta o Runtime Evergreen ja instalado (ARCHITECTURE 7e). Somente leitura; nao instala nem baixa.</summary>
public sealed class VerificadorDeWebView2 : IVerificadorDeWebView2
{
    private readonly Func<string?> _consultarVersao;

    public VerificadorDeWebView2() : this(() => CoreWebView2Environment.GetAvailableBrowserVersionString())
    {
    }

    /// <summary>Costura de teste (E7-4): permite simular a resposta do runtime sem desinstalar nada da maquina.</summary>
    internal VerificadorDeWebView2(Func<string?> consultarVersao)
    {
        ArgumentNullException.ThrowIfNull(consultarVersao);
        _consultarVersao = consultarVersao;
    }

    public string? VersaoInstalada()
    {
        try
        {
            var versao = _consultarVersao();
            return string.IsNullOrWhiteSpace(versao) ? null : versao;
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException)
        {
            // Runtime ausente ou quebrado: para o usuario e o mesmo caso (nao ha leitor utilizavel).
            return null;
        }
    }
}
