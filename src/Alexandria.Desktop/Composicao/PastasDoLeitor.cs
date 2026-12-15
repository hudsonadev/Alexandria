using Alexandria.Application.Armazenamento;
using Alexandria.Desktop.Leitor;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Desktop.Composicao;

/// <summary>Resolve as pastas do Leitor com o armazenamento e as pastas do aplicativo (so aqui a Desktop conhece Infrastructure).</summary>
public sealed class PastasDoLeitor : IPastasDoLeitor
{
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly PastasDoAplicativo _pastas;

    public PastasDoLeitor(IArmazenamentoArquivos armazenamento, PastasDoAplicativo pastas)
    {
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
        _pastas = pastas ?? throw new ArgumentNullException(nameof(pastas));
    }

    public string PastaDeLogs => _pastas.Logs;

    public string? PastaParaAbrirDoLivro(string caminhoRelativo)
    {
        var resolvido = _armazenamento.ResolverCaminho(caminhoRelativo);
        if (resolvido.Falhou)
        {
            return null;
        }

        var pasta = Path.GetDirectoryName(resolvido.Valor);
        return pasta is { Length: > 0 } && Directory.Exists(pasta) ? pasta : _pastas.Livros;
    }
}
