using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using Alexandria.Infrastructure.Backup;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Backup;

public sealed class PacoteZipTests
{
    private readonly ITestOutputHelper _saida;

    public PacoteZipTests(ITestOutputHelper saida) => _saida = saida;

    private static readonly DateTimeOffset Data = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Entradas_gravadas_tem_tamanho_e_hash_do_que_foi_lido_e_leem_de_volta()
    {
        var conteudo = AmbienteDeBackup.BytesDePdf(123_457, 11);
        using var saida = new MemoryStream();
        using (var pacote = new PacoteZip(saida, Data, 8192))
        {
            var gravada = await pacote.AdicionarBytesAsync("livros/x/açúcar 日本.pdf", conteudo, CompressionLevel.Fastest, CancellationToken.None);

            Assert.Equal(conteudo.Length, gravada.Tamanho);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(conteudo)), gravada.Sha256);
        }

        saida.Position = 0;
        using var zip = new ZipArchive(saida, ZipArchiveMode.Read);
        var entrada = Assert.Single(zip.Entries);
        Assert.Equal("livros/x/açúcar 日本.pdf", entrada.FullName);
        using var lido = new MemoryStream();
        await entrada.Open().CopyToAsync(lido);
        Assert.Equal(conteudo, lido.ToArray());
        saida.Position = 0;
        Assert.True(DiretorioCentralDoZip.NomeEstaEmUtf8(DiretorioCentralDoZip.Ler(saida).Entradas[0]));
    }

    [Theory]
    [InlineData("../fuga.pdf")]
    [InlineData("/abs.pdf")]
    [InlineData("a\\b.pdf")]
    [InlineData("C:/x.pdf")]
    [InlineData("livros/CON.pdf")]
    [InlineData("")]
    public async Task Nome_inseguro_e_recusado_antes_de_criar_a_entrada(string nome)
    {
        using var saida = new MemoryStream();
        using var pacote = new PacoteZip(saida, Data, 8192);

        await Assert.ThrowsAsync<ArgumentException>(() => pacote.AdicionarBytesAsync(nome, [1, 2, 3], CompressionLevel.Fastest, CancellationToken.None));
    }

    [Fact]
    public async Task Nome_repetido_mesmo_com_outra_caixa_e_recusado()
    {
        using var saida = new MemoryStream();
        using var pacote = new PacoteZip(saida, Data, 8192);
        await pacote.AdicionarBytesAsync("livros/x/a.pdf", [1], CompressionLevel.Fastest, CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(() => pacote.AdicionarBytesAsync("livros/X/A.PDF", [2], CompressionLevel.Fastest, CancellationToken.None));
    }

    [Fact]
    public async Task Falha_de_leitura_da_origem_sobe_como_falha_de_origem_e_nao_como_falha_de_gravacao()
    {
        using var saida = new MemoryStream();
        using var pacote = new PacoteZip(saida, Data, 8192);

        await Assert.ThrowsAsync<FalhaDeLeituraDaOrigemException>(
            () => pacote.AdicionarAsync("livros/x/a.pdf", new FluxoQueFalhaAoLer(), CompressionLevel.Fastest, null, CancellationToken.None));
    }

    private sealed class FluxoQueFalhaAoLer : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("sharing violation", unchecked((int)0x80070020));
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("sharing violation", unchecked((int)0x80070020));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // ---------------------------------------------------------------- ZIP64

    [Fact]
    public async Task Entrada_acima_de_4_GiB_sai_em_ZIP64_sem_gerar_4_GB_em_disco()
    {
        // Caminho de codigo do ZIP64 SEM disco: a origem e um fluxo de zeros e a saida guarda so os bytes pequenos (cabecalhos e diretorio
        // central), descartando o miolo. O .NET decide o ZIP64 sozinho; o que se prova aqui e que o NOSSO fluxo nao o atrapalha e que
        // o diretorio central sai com os tamanhos reais (> 4 GiB) e os registros ZIP64.
        const long tamanho = (4L << 30) + (1L << 20);
        var sorvedouro = new FluxoEsparso();
        var cronometro = Stopwatch.StartNew();
        EntradaGravada gravada;
        using (var pacote = new PacoteZip(sorvedouro, Data, 1 << 20))
        {
            gravada = await pacote.AdicionarAsync("livros/x/grande.pdf", new FluxoDeZeros(tamanho), CompressionLevel.NoCompression, null, CancellationToken.None);
            await pacote.AdicionarBytesAsync("manifesto.json", "{}"u8.ToArray(), CompressionLevel.Optimal, CancellationToken.None);
        }

        cronometro.Stop();
        _saida.WriteLine($"ZIP64 virtual: {tamanho / 1024.0 / 1024 / 1024:F2} GiB em {cronometro.Elapsed.TotalSeconds:F1} s; bytes realmente guardados: {sorvedouro.BytesGuardados}");

        Assert.Equal(tamanho, gravada.Tamanho);
        Assert.True(sorvedouro.Length > uint.MaxValue);
        Assert.True(sorvedouro.BytesGuardados < 1_000_000, "o sorvedouro deveria ter guardado so os bytes pequenos");
        sorvedouro.Position = 0;
        var diretorio = DiretorioCentralDoZip.Ler(sorvedouro);
        Assert.True(diretorio.UsaZip64);
        var grande = diretorio.Entradas.Single(e => e.Nome == "livros/x/grande.pdf");
        Assert.Equal(tamanho, grande.Original);
        Assert.Equal(DiretorioCentralDoZip.Armazenado, grande.Metodo);
        Assert.Equal(2, diretorio.Entradas.Count);

        // E a API publica do .NET tambem enxerga a entrada de mais de 4 GiB.
        sorvedouro.Position = 0;
        using var zip = new ZipArchive(sorvedouro, ZipArchiveMode.Read, leaveOpen: true);
        Assert.Equal(tamanho, zip.GetEntry("livros/x/grande.pdf")!.Length);
    }

    [Fact]
    public async Task Pacote_pequeno_nao_usa_ZIP64()
    {
        using var saida = new MemoryStream();
        using (var pacote = new PacoteZip(saida, Data, 8192))
        {
            await pacote.AdicionarBytesAsync("alexandria.db", AmbienteDeBackup.BytesDePdf(50_000, 1), CompressionLevel.Optimal, CancellationToken.None);
        }

        saida.Position = 0;
        Assert.False(DiretorioCentralDoZip.Ler(saida).UsaZip64);
    }
}

/// <summary>Zeros em quantidade fixa, sem memoria nem disco.</summary>
internal sealed class FluxoDeZeros : Stream
{
    private readonly long _tamanho;
    private long _posicao;

    public FluxoDeZeros(long tamanho) => _tamanho = tamanho;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => _tamanho;
    public override long Position { get => _posicao; set => throw new NotSupportedException(); }
    public override void Flush() { }

    public override int Read(byte[] buffer, int offset, int count) => Ler(buffer.AsSpan(offset, count));

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => new(Ler(buffer.Span));

    private int Ler(Span<byte> destino)
    {
        var n = (int)Math.Min(destino.Length, _tamanho - _posicao);
        destino[..n].Clear();
        _posicao += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>
/// Saida "esparsa": aceita escrita e posicionamento como um arquivo, mas so GUARDA as escritas pequenas (cabecalhos, diretorio central);
/// o resto (o miolo de uma entrada gigante) e descartado e le de volta como zeros.
/// </summary>
internal sealed class FluxoEsparso : Stream
{
    private const int LimiteDoQueGuarda = 64 * 1024;
    private readonly Dictionary<long, byte> _guardado = [];
    private long _posicao;
    private long _tamanho;

    public long BytesGuardados => _guardado.Count;

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => true;
    public override long Length => _tamanho;
    public override long Position { get => _posicao; set => _posicao = value; }
    public override void Flush() { }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < LimiteDoQueGuarda)
        {
            for (var i = 0; i < buffer.Length; i++)
            {
                _guardado[_posicao + i] = buffer[i];
            }
        }

        _posicao += buffer.Length;
        _tamanho = Math.Max(_tamanho, _posicao);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Write(buffer.Span);
        return ValueTask.CompletedTask;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> destino)
    {
        var n = (int)Math.Max(0, Math.Min(destino.Length, _tamanho - _posicao));
        for (var i = 0; i < n; i++)
        {
            destino[i] = _guardado.GetValueOrDefault(_posicao + i);
        }

        _posicao += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        _posicao = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _posicao + offset,
            _ => _tamanho + offset,
        };
        return _posicao;
    }

    public override void SetLength(long value) => _tamanho = value;
}
