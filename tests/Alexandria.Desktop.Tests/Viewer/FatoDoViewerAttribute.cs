using Microsoft.Web.WebView2.Core;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// [Fact] de integracao com o WebView2 real (categoria Viewer). Pula, com motivo visivel, se ALEXANDRIA_PULAR_VIEWER=1
/// ou se o runtime do WebView2 nao esta instalado; fora isso roda sempre.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FatoDoViewerAttribute : FactAttribute
{
    public FatoDoViewerAttribute()
    {
        Skip = MotivoParaPular();
        // Trait por atributo nao e possivel aqui: a categoria vai em [Trait("Categoria","Viewer")] na classe.
    }

    private static string? MotivoParaPular()
    {
        if (Environment.GetEnvironmentVariable("ALEXANDRIA_PULAR_VIEWER") == "1")
        {
            return "ALEXANDRIA_PULAR_VIEWER=1: testes de integracao do viewer pulados por escolha.";
        }

        try
        {
            _ = CoreWebView2Environment.GetAvailableBrowserVersionString();
            return null;
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException)
        {
            return "WebView2 Runtime ausente: testes de integracao do viewer pulados.";
        }
    }
}
