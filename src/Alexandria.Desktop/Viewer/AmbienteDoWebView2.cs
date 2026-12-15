using System.Collections.Concurrent;
using Microsoft.Web.WebView2.Core;

namespace Alexandria.Desktop.Viewer;

/// <summary>
/// Um <see cref="CoreWebView2Environment"/> por pasta de perfil, criado uma vez e reaproveitado (um ambiente = um
/// conjunto de processos do WebView2). Precisa ser pedido pela thread da interface.
/// </summary>
public static class AmbienteDoWebView2
{
    private static readonly ConcurrentDictionary<string, Lazy<Task<CoreWebView2Environment>>> Ambientes =
        new(StringComparer.OrdinalIgnoreCase);

    public static Task<CoreWebView2Environment> ObterAsync(string pastaDoPerfil)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaDoPerfil);
        var chave = Path.GetFullPath(pastaDoPerfil);
        var preguicoso = Ambientes.GetOrAdd(chave, p => new Lazy<Task<CoreWebView2Environment>>(() => Criar(p)));
        var tarefa = preguicoso.Value;
        if (tarefa.IsFaulted || tarefa.IsCanceled)
        {
            // Nao guarda falha: a proxima chamada tenta de novo.
            Ambientes.TryRemove(new KeyValuePair<string, Lazy<Task<CoreWebView2Environment>>>(chave, preguicoso));
        }

        return tarefa;
    }

    /// <summary>
    /// Argumentos do Chromium: sem o calculo de oclusao nativa o Chromium trata o WebView2 como "coberto" quando a janela o tira da area
    /// visivel (a tela do Leitor mantem o WebView2 fora da janela, com o tamanho certo, enquanto mostra o esqueleto de "abrindo") ou quando
    /// outra janela passa por cima, e PAUSA a renderizacao: o livro nao terminava de abrir (E3-2, verificado no app real).
    /// </summary>
    public const string ArgumentosAdicionais = "--disable-features=CalculateNativeWinOcclusion";

    private static Task<CoreWebView2Environment> Criar(string pasta)
    {
        Directory.CreateDirectory(pasta);
        var opcoes = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = ArgumentosAdicionais };
        return CoreWebView2Environment.CreateAsync(browserExecutableFolder: null, userDataFolder: pasta, options: opcoes);
    }
}
