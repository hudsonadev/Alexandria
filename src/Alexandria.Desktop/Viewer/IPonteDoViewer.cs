using Alexandria.Domain;

namespace Alexandria.Desktop.Viewer;

/// <summary>
/// Canal de mensagens com o viewer (a pagina dentro do WebView2). Separado do controlador para a logica do host
/// ser testavel sem janela. A implementacao real e <see cref="PonteWebView2"/>; os testes usam uma ponte falsa.
/// O JSON que chega aqui ainda e entrada nao confiavel: quem valida e o controlador.
/// </summary>
public interface IPonteDoViewer : IAsyncDisposable
{
    /// <summary>Mensagem bruta do viewer (a ponte ja descartou as de origem diferente da do viewer).</summary>
    event Action<string>? MensagemRecebida;

    /// <summary>O processo do WebView2 caiu ou foi encerrado. O argumento e o nome do tipo da falha, sem dados.</summary>
    event Action<string>? ProcessoFalhou;

    /// <summary>Cria e configura o WebView2 e navega ate a pagina do viewer. O viewer anuncia <c>pronto</c> depois.</summary>
    Task<Resultado> IniciarAsync(CancellationToken ct);

    /// <summary>Entrega um JSON de comando ao viewer (na thread da interface).</summary>
    Task EnviarAsync(string json);
}
