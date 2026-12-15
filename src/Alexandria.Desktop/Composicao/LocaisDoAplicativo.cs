using Alexandria.Desktop.Servicos;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Desktop.Composicao;

/// <summary>Os caminhos do aplicativo que as telas de backup mostram e abrem, sem expor a Infrastructure fora da raiz de composicao.</summary>
public sealed class LocaisDoAplicativo : ILocaisDoAplicativo
{
    private readonly PastasDoAplicativo _pastas;

    public LocaisDoAplicativo(PastasDoAplicativo pastas) => _pastas = pastas ?? throw new ArgumentNullException(nameof(pastas));

    public string PastaDosLivros => _pastas.Livros;

    public string PastaDeLogs => _pastas.Logs;

    public string PastaDadosAnterior => Path.Combine(_pastas.Raiz, "dados.anterior");

    public string DiscoDosDados
    {
        get
        {
            var raiz = Path.GetPathRoot(Path.GetFullPath(_pastas.Raiz));
            return string.IsNullOrEmpty(raiz) || raiz.StartsWith(@"\\", StringComparison.Ordinal) ? string.Empty : raiz.TrimEnd('\\');
        }
    }
}
