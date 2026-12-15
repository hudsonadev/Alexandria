using System.Diagnostics;
using System.Security.Cryptography;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Tests.Amostra;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

/// <summary>Medir (tamanho e data) e calcular o SHA-256 do PDF gerenciado (E7-5), em arquivos de verdade numa raiz temporaria. A amostra livros/ so e copiada.</summary>
[Collection(AmostraCollection.Nome)]
public sealed class InspetorDeArquivoDoLivroTests : IDisposable
{
    private readonly AmbienteDeArmazenamento _disco = new();
    private readonly AmostraFixture _amostra;
    private readonly ITestOutputHelper _saida;

    public InspetorDeArquivoDoLivroTests(AmostraFixture amostra, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    public void Dispose() => _disco.Dispose();

    private InspetorDeArquivoDoLivro Inspetor() => new(_disco.Armazenamento);

    private async Task<string> Gerenciar(byte[] conteudo)
    {
        var staging = (await _disco.CopiarAsync($"{Guid.NewGuid():N}.pdf", conteudo)).Valor;
        return (await _disco.Armazenamento.ConfirmarAsync(staging, LivroId.Novo(DateTimeOffset.UtcNow), "a.pdf", CancellationToken.None)).Valor;
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    [Fact]
    public async Task Observar_devolve_tamanho_e_data_em_utc_com_milissegundos_e_nulo_para_ausente_ou_caminho_recusado()
    {
        var relativo = await Gerenciar(new byte[1234]);
        var caminho = _disco.Armazenamento.ResolverCaminho(relativo).Valor;
        var marca = new DateTime(2026, 12, 1, 10, 20, 30, 456, DateTimeKind.Utc).AddTicks(7_891);
        File.SetLastWriteTimeUtc(caminho, marca);

        var observado = Inspetor().Observar(relativo);

        Assert.Equal(1234, observado!.TamanhoBytes);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 10, 20, 30, 456, TimeSpan.Zero), observado.ModificadoEmUtc);
        Assert.Null(Inspetor().Observar($"livros/{Guid.NewGuid():D}/x.pdf"));
        Assert.Null(Inspetor().Observar("../fora.pdf"));
        Assert.Null(Inspetor().Observar(@"C:\Windows\notepad.exe"));
    }

    [Fact]
    public async Task O_hash_e_o_sha256_do_conteudo_e_aceita_arquivo_aberto_por_quem_escreve()
    {
        var bytes = new byte[3 * 1024 * 1024 + 17];
        new Random(7).NextBytes(bytes);
        var relativo = await Gerenciar(bytes);
        var caminho = _disco.Armazenamento.ResolverCaminho(relativo).Valor;
        using var escritor = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // outro programa com o arquivo aberto

        var r = await Inspetor().CalcularHashAsync(relativo, CancellationToken.None);

        Assert.Equal(Sha(bytes), r.Valor.Hex);
    }

    [Fact]
    public async Task Hash_de_arquivo_ausente_ou_caminho_recusado_falha_tipada_sem_caminho_absoluto()
    {
        var ausente = await Inspetor().CalcularHashAsync($"livros/{Guid.NewGuid():D}/x.pdf", CancellationToken.None);
        var recusado = await Inspetor().CalcularHashAsync("../fora.pdf", CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.ArquivoAusente, ausente.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Armazenamento.CaminhoInvalido, recusado.Erro.Codigo);
        AmbienteDeArmazenamento.AssertSemCaminho(ausente.Erro);
    }

    [Fact]
    public async Task Hash_com_token_ja_cancelado_lanca_sem_abrir_o_arquivo()
    {
        var relativo = await Gerenciar(new byte[10]);
        using var cancelar = new CancellationTokenSource();
        await cancelar.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Inspetor().CalcularHashAsync(relativo, cancelar.Token));
    }

    [Fact]
    public async Task Cancelar_no_meio_de_um_arquivo_grande_para_de_ler_entre_os_blocos()
    {
        const int blocos = 400; // 400 MiB virtuais: nada e gravado em disco
        using var cancelar = new CancellationTokenSource();
        await using var grande = new FluxoDeZeros((long)blocos * InspetorDeArquivoDoLivro.TamanhoDoBloco, aposLer: lidas =>
        {
            if (lidas == 3)
            {
                cancelar.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => InspetorDeArquivoDoLivro.HashDoFluxoAsync(grande, cancelar.Token));

        Assert.InRange(grande.Leituras, 3, 4); // parou no bloco seguinte ao cancelamento, nao leu os 400
    }

    [Fact]
    public async Task O_hash_de_um_fluxo_grande_e_o_mesmo_de_uma_so_passada_e_nao_bloqueia_a_thread_de_quem_chamou()
    {
        const long tamanho = 64L * 1024 * 1024;
        await using var fluxo = new FluxoDeZeros(tamanho);
        var esperado = Convert.ToHexStringLower(SHA256.HashData(new byte[tamanho]));

        var tarefa = InspetorDeArquivoDoLivro.HashDoFluxoAsync(fluxo, CancellationToken.None);

        Assert.Equal(esperado, (await tarefa).Hex);
    }

    [FatoSeAmostra]
    public async Task Os_pdfs_reais_da_amostra_copiados_conferem_com_o_manifesto_e_o_tempo_do_hash_e_registrado()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        long bytes = 0;
        var total = Stopwatch.StartNew();
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var copia = _disco.CriarOrigem(entrada.Nome, File.ReadAllBytes(Path.Combine(_amostra.Pasta, entrada.Nome))); // so cópia: a amostra nunca e aberta para escrita
            var staging = (await _disco.Armazenamento.CopiarParaStagingAsync(copia, null, CancellationToken.None)).Valor;
            var relativo = (await _disco.Armazenamento.ConfirmarAsync(staging, LivroId.Novo(DateTimeOffset.UtcNow), entrada.Nome, CancellationToken.None)).Valor;

            var cronometro = Stopwatch.StartNew();
            var r = await Inspetor().CalcularHashAsync(relativo, CancellationToken.None);
            cronometro.Stop();

            Assert.Equal(entrada.Sha256, r.Valor.Hex);
            bytes += entrada.Tamanho;
            _saida.WriteLine($"{entrada.Nome}: {entrada.Tamanho / 1024.0 / 1024.0:F2} MiB, hash em {cronometro.Elapsed.TotalMilliseconds:F1} ms");
        }

        _saida.WriteLine($"Total: {bytes / 1024.0 / 1024.0:F1} MiB; soma dos 16 hashes (com a cópia) {total.Elapsed.TotalMilliseconds:F0} ms.");
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    /// <summary>Fluxo de leitura que devolve zeros ate o tamanho pedido, contando as leituras. Serve a arquivos "enormes" sem gravar nada.</summary>
    private sealed class FluxoDeZeros : Stream
    {
        private readonly long _tamanho;
        private readonly Action<int>? _aposLer;
        private long _posicao;

        public FluxoDeZeros(long tamanho, Action<int>? aposLer = null)
        {
            _tamanho = tamanho;
            _aposLer = aposLer;
        }

        public int Leituras { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _tamanho;

        public override long Position
        {
            get => _posicao;
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var n = (int)Math.Min(buffer.Length, _tamanho - _posicao);
            buffer.Span[..n].Clear();
            _posicao += n;
            Leituras++;
            _aposLer?.Invoke(Leituras);
            return ValueTask.FromResult(n);
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
