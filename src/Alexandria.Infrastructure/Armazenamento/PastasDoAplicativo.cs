namespace Alexandria.Infrastructure.Armazenamento;

/// <summary>
/// Resolve e cria as pastas do ALEXANDRIA (ARCHITECTURE 5.1). A raiz e injetavel para os testes nunca
/// tocarem o LocalAppData real. Nenhum caminho aqui vem de dado do usuario.
/// </summary>
public sealed class PastasDoAplicativo
{
    public const string NomeDaPastaRaiz = "ALEXANDRIA";

    public PastasDoAplicativo(string raiz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(raiz);
        if (!Path.IsPathFullyQualified(raiz))
        {
            throw new ArgumentException("A raiz deve ser um caminho absoluto.", nameof(raiz));
        }

        if (raiz.Split('\\', '/').Contains(".."))
        {
            throw new ArgumentException("A raiz nao pode conter segmentos de subida.", nameof(raiz));
        }

        Raiz = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raiz));
    }

    /// <summary>%LocalAppData%\ALEXANDRIA\ (nao e roaming nem sincronizada, ARCHITECTURE 5.1).</summary>
    public static PastasDoAplicativo Padrao() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), NomeDaPastaRaiz));

    public string Raiz { get; }

    public string ArquivoDeConfiguracao => Path.Combine(Raiz, "config.json");

    /// <summary>Unidade de backup e restauracao: banco e PDFs.</summary>
    public string Dados => Path.Combine(Raiz, "dados");

    public string ArquivoDoBanco => Path.Combine(Dados, "alexandria.db");

    public string Livros => Path.Combine(Dados, "livros");

    /// <summary>
    /// Copias de seguranca do banco feitas antes de uma migracao (DATA-MODEL 5.3). Dentro de <c>dados\</c>, mas FORA do backup (o pacote leva so o
    /// snapshot do banco e os PDFs de <c>book_file</c>). Criada so quando a primeira copia e feita; fora de <see cref="GarantirCriadas"/>.
    /// </summary>
    public string Migracoes => Path.Combine(Dados, "migracoes");

    public string Logs => Path.Combine(Raiz, "logs");

    public string Temporaria => Path.Combine(Raiz, "temp");

    /// <summary>Avisos que sobrevivem a fechar o aplicativo sem ve-los (E6-5). FORA de <c>dados\</c>: restaurar nunca os apaga. Criada so quando ha o que guardar.</summary>
    public string Avisos => Path.Combine(Raiz, "avisos");

    public string ArquivoDoAvisoDaRestauracao => Path.Combine(Avisos, "restauracao.json");

    /// <summary>Memoria local do arquivo alterado (E7-5): medidas dos PDFs e dispensas do aviso, por livro. Mesmo lugar e padrao do aviso da restauracao.</summary>
    public string ArquivoDosArquivosAlterados => Path.Combine(Avisos, "arquivos-alterados.json");

    /// <summary>Dados regeneraveis do aplicativo. FORA de <c>dados\</c> (nunca entra no backup nem na area de restauracao) e fora de <see cref="GarantirCriadas"/>: cada cache cria a sua pasta quando precisa.</summary>
    public string Cache => Path.Combine(Raiz, "cache");

    /// <summary>
    /// Miniaturas das capas (1.1.0, DEC-055): <c>&lt;sha256&gt;-p&lt;pagina&gt;-h&lt;altura&gt;.jpg</c> dentro de uma subpasta com a versao do gerador. Regeneravel; restaurar um backup nao a toca
    /// (a chave e o hash do PDF, entao continua valida) e, numa maquina nova, comeca vazia e se refaz sozinha.
    /// </summary>
    public string CacheDeCapas => Path.Combine(Cache, "covers");

    /// <summary>Cria o que faltar; nao altera nada que ja exista. Idempotente.</summary>
    public void GarantirCriadas()
    {
        foreach (var pasta in new[] { Raiz, Dados, Livros, Logs, Temporaria })
        {
            if (File.Exists(pasta))
            {
                // Mensagem sem o caminho: ela pode ir para o log e para a tela.
                throw new InvalidOperationException(
                    $"Existe um arquivo no lugar da pasta '{Path.GetFileName(pasta)}' do aplicativo.");
            }

            Directory.CreateDirectory(pasta);
        }
    }
}
