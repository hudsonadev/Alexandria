namespace Alexandria.Desktop.Servicos;

/// <summary>Area de transferencia do Windows (botao "Copiar endereco" da janela do WebView2).</summary>
public interface IAreaDeTransferencia
{
    /// <summary>Poe o texto na area de transferencia. Devolve falso se o Windows recusou (area ocupada por outro programa).</summary>
    bool CopiarTexto(string texto);

    /// <summary>
    /// Poe o texto na area de transferencia de modo que ele CONTINUE la depois de o aplicativo fechar (<c>Clipboard.SetDataObject(texto, true)</c>): a copia do texto de uma
    /// nota que nao foi salva (E7-5, A-06) precisa sobreviver ao "Copiar e fechar". Devolve falso se o Windows recusou. Implementacao padrao: <see cref="CopiarTexto"/>.
    /// </summary>
    bool CopiarTextoQueSobrevive(string texto) => CopiarTexto(texto);
}

public sealed class AreaDeTransferenciaWpf : IAreaDeTransferencia
{
    public bool CopiarTexto(string texto)
    {
        for (var tentativa = 0; tentativa < 5; tentativa++)
        {
            try
            {
                System.Windows.Clipboard.SetText(texto);
                return true;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // A area de transferencia pode estar presa por outro programa por alguns milissegundos.
                Thread.Sleep(40);
            }
        }

        return false;
    }

    public bool CopiarTextoQueSobrevive(string texto)
    {
        for (var tentativa = 0; tentativa < 5; tentativa++)
        {
            try
            {
                System.Windows.Clipboard.SetDataObject(texto, true); // copy: true = o texto fica na area de transferencia depois que o app fecha
                return true;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                Thread.Sleep(40);
            }
        }

        return false;
    }
}
