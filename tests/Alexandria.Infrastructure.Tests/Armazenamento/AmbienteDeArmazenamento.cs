using Alexandria.Application.Armazenamento;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

/// <summary>Lixeira de teste: move para uma pasta dentro da raiz temporaria. Nunca toca a Lixeira real.</summary>
internal sealed class LixeiraFalsa : ILixeira
{
    private readonly string _pasta;

    public LixeiraFalsa(string pasta) => _pasta = pasta;

    public List<string> Chamadas { get; } = [];

    public Func<string, Resultado>? Comportamento { get; set; }

    public IReadOnlyList<string> Itens => Directory.Exists(_pasta) ? Directory.GetFiles(_pasta) : [];

    public Resultado EnviarParaLixeira(string caminhoAbsoluto)
    {
        Chamadas.Add(caminhoAbsoluto);
        if (Comportamento is not null)
        {
            return Comportamento(caminhoAbsoluto);
        }

        Directory.CreateDirectory(_pasta);
        File.Move(caminhoAbsoluto, Path.Combine(_pasta, Guid.NewGuid().ToString("N")));
        return Resultado.Ok();
    }
}

/// <summary>Progresso sincrono (Progress&lt;T&gt; posta em outro contexto e atrapalha testes de cancelamento).</summary>
internal sealed class ProgressoSincrono : IProgress<long>
{
    private readonly Action<long> _aoReportar;

    public ProgressoSincrono(Action<long> aoReportar) => _aoReportar = aoReportar;

    public void Report(long value) => _aoReportar(value);
}

/// <summary>Raiz temporaria com pastas do app, pasta de origens e lixeira falsa. Tudo dentro da raiz de testes.</summary>
internal sealed class AmbienteDeArmazenamento : IDisposable
{
    private readonly RaizTemporaria _raiz = new();
    private long _espacoLivre = long.MaxValue;

    public AmbienteDeArmazenamento()
    {
        Pastas = new PastasDoAplicativo(Path.Combine(_raiz.Caminho, "app"));
        Pastas.GarantirCriadas();
        Origens = Path.Combine(_raiz.Caminho, "origem");
        Directory.CreateDirectory(Origens);
        Lixeira = new LixeiraFalsa(Path.Combine(_raiz.Caminho, "lixeira"));
        Armazenamento = new ArmazenamentoDeArquivos(Pastas, Lixeira, () => _espacoLivre);
    }

    public string Raiz => _raiz.Caminho;

    public PastasDoAplicativo Pastas { get; }

    public string Origens { get; }

    public LixeiraFalsa Lixeira { get; }

    public ArmazenamentoDeArquivos Armazenamento { get; }

    public long EspacoLivre
    {
        set => _espacoLivre = value;
    }

    public string CriarOrigem(string nome, byte[] conteudo)
    {
        var caminho = Path.Combine(Origens, nome);
        File.WriteAllBytes(caminho, conteudo);
        return caminho;
    }

    public string[] ArquivosDeStaging() => Directory.GetFiles(Pastas.Temporaria);

    /// <summary>Todo arquivo da raiz de testes que nao e origem nem lixeira falsa (onde o armazenamento gravou).</summary>
    public IEnumerable<string> ArquivosGravados() =>
        Directory.EnumerateFiles(Pastas.Raiz, "*", SearchOption.AllDirectories);

    public Task<Resultado<ArquivoEmStaging>> CopiarAsync(string nome, byte[] conteudo) =>
        Armazenamento.CopiarParaStagingAsync(CriarOrigem(nome, conteudo), null, CancellationToken.None);

    public static void AssertSemCaminho(Erro erro, params string[] proibidos)
    {
        foreach (var texto in proibidos.Append("alexandria-tests").Append(Path.GetTempPath()).Append(@":\"))
        {
            Assert.DoesNotContain(texto, erro.Mensagem, StringComparison.OrdinalIgnoreCase);
        }
    }

    public void Dispose() => _raiz.Dispose();
}
