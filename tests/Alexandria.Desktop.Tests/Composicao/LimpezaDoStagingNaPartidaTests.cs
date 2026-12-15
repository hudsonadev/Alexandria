using Alexandria.Application.Armazenamento;
using Alexandria.Desktop.Composicao;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Tests.Composicao;

/// <summary>
/// G6-A1: a partida apaga <c>temp\import-*.part</c> de uma execucao morta (ARCHITECTURE 5.2). Raiz temporaria, sem janela, sem tocar em
/// %LocalAppData%.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class LimpezaDoStagingNaPartidaTests
{
    private static string NovoPart() => $"import-{Guid.NewGuid():N}.part";

    private static string PastaTemp(RaizTemporaria raiz) => Path.Combine(raiz.Caminho, "temp");

    private static void Criar(RaizTemporaria raiz, string nome)
    {
        Directory.CreateDirectory(PastaTemp(raiz));
        File.WriteAllBytes(Path.Combine(PastaTemp(raiz), nome), new byte[1024]);
    }

    private static Partida Abrir(RaizTemporaria raiz)
    {
        var partida = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("158.0.0.0"));
        Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
        return partida;
    }

    [Fact]
    public void A_partida_remove_o_part_orfao_de_importacao_e_mantem_o_que_nao_e_dela()
    {
        using var raiz = new RaizTemporaria();
        var orfao = NovoPart();
        Criar(raiz, orfao);
        // Nao relacionados ao staging de importacao: nome sem GUID, outra extensao, outro prefixo e a area da restauracao.
        Criar(raiz, "import-nao-e-guid.part");
        Criar(raiz, $"import-{Guid.NewGuid():N}.tmp");
        Criar(raiz, $"backup-{Guid.NewGuid():N}.part");
        var areaDaRestauracao = Path.Combine(PastaTemp(raiz), $"restauracao-{Guid.NewGuid():N}");
        Directory.CreateDirectory(areaDaRestauracao);
        File.WriteAllBytes(Path.Combine(areaDaRestauracao, "dados.part"), new byte[16]);

        using var partida = Abrir(raiz);

        Assert.False(File.Exists(Path.Combine(PastaTemp(raiz), orfao)));
        Assert.True(File.Exists(Path.Combine(PastaTemp(raiz), "import-nao-e-guid.part")));
        Assert.Single(Directory.GetFiles(PastaTemp(raiz), "import-*.tmp"));
        Assert.Single(Directory.GetFiles(PastaTemp(raiz), "backup-*.part"));
        Assert.True(File.Exists(Path.Combine(areaDaRestauracao, "dados.part")));
    }

    [Fact]
    public void Falha_na_limpeza_nao_aborta_a_partida_e_o_aviso_nao_traz_caminho()
    {
        var registro = new RegistroGravado();

        SequenciaDePartida.LimparStagingOrfao(new ArmazenamentoQueFalha(), registro);

        var aviso = Assert.Single(registro.Entradas);
        Assert.Equal(LogLevel.Warning, aviso.Nivel);
        Assert.DoesNotContain("segredo", aviso.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"C:\", aviso.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void A_quantidade_removida_vai_para_o_log_em_informacao()
    {
        var registro = new RegistroGravado();

        SequenciaDePartida.LimparStagingOrfao(new ArmazenamentoQueRemove(3), registro);

        var info = Assert.Single(registro.Entradas);
        Assert.Equal(LogLevel.Information, info.Nivel);
        Assert.Contains("3", info.Texto, StringComparison.Ordinal);
    }

    private sealed record Entrada(LogLevel Nivel, string Texto);

    private sealed class RegistroGravado : ILogger
    {
        public List<Entrada> Entradas { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entradas.Add(new Entrada(logLevel, formatter(state, exception)));
    }

    private class ArmazenamentoBase : IArmazenamentoArquivos
    {
        public virtual Task<int> LimparStagingOrfaoAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<Resultado> ValidarOrigemPdfAsync(string origem, CancellationToken ct) => throw new NotSupportedException();

        public Task<Resultado<ArquivoEmStaging>> CopiarParaStagingAsync(string origem, IProgress<long>? bytes, CancellationToken ct) => throw new NotSupportedException();

        public Task<Resultado<string>> ConfirmarAsync(ArquivoEmStaging staging, LivroId id, string nomeOriginal, CancellationToken ct) => throw new NotSupportedException();

        public Resultado<string> ResolverCaminhoDoStaging(ArquivoEmStaging staging) => throw new NotSupportedException();

        public Task DescartarStagingAsync(ArquivoEmStaging staging) => throw new NotSupportedException();

        public Resultado<string> ResolverCaminho(string caminhoRelativo) => throw new NotSupportedException();

        public bool Existe(string caminhoRelativo) => throw new NotSupportedException();

        public Task<Resultado> EnviarParaLixeiraAsync(string caminhoRelativo, CancellationToken ct) => throw new NotSupportedException();

        public Task<Resultado> ApagarDefinitivamenteAsync(string caminhoRelativo, CancellationToken ct) => throw new NotSupportedException();

        public long EspacoLivreBytes() => throw new NotSupportedException();
    }

    private sealed class ArmazenamentoQueFalha : ArmazenamentoBase
    {
        public override Task<int> LimparStagingOrfaoAsync(CancellationToken ct) =>
            throw new IOException(@"C:\segredo\dados\temp\import-x.part travado");
    }

    private sealed class ArmazenamentoQueRemove(int quantos) : ArmazenamentoBase
    {
        public override Task<int> LimparStagingOrfaoAsync(CancellationToken ct) => Task.FromResult(quantos);
    }
}
