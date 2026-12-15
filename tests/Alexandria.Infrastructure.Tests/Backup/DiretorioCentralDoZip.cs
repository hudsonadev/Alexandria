using System.Buffers.Binary;
using System.Text;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>Leitor cru do diretorio central de um ZIP (metodo de compressao, ZIP64): o que a API publica do .NET nao mostra.</summary>
internal static class DiretorioCentralDoZip
{
    internal sealed record Entrada(string Nome, int Metodo, int Flags, long Compactado, long Original);

    internal sealed record Lido(bool UsaZip64, IReadOnlyList<Entrada> Entradas);

    public const int Armazenado = 0;
    public const int Deflate = 8;
    private const int Utf8 = 0x800;

    public static bool NomeEstaEmUtf8(Entrada entrada) => (entrada.Flags & Utf8) != 0;

    public static Lido Ler(Stream zip)
    {
        var cauda = (int)Math.Min(zip.Length, 70_000);
        var bloco = new byte[cauda];
        zip.Seek(-cauda, SeekOrigin.End);
        zip.ReadExactly(bloco);

        var eocd = bloco.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x05, 0x06 });
        Assert.True(eocd >= 0, "fim do diretorio central nao encontrado");
        long total = BinaryPrimitives.ReadUInt16LittleEndian(bloco.AsSpan(eocd + 10));
        long deslocamento = BinaryPrimitives.ReadUInt32LittleEndian(bloco.AsSpan(eocd + 16));
        var zip64 = false;
        if (eocd >= 20 && bloco.AsSpan(eocd - 20, 4).SequenceEqual(new byte[] { 0x50, 0x4B, 0x06, 0x07 }))
        {
            zip64 = true;
            var posicao = BinaryPrimitives.ReadInt64LittleEndian(bloco.AsSpan(eocd - 20 + 8));
            var z = new byte[56];
            zip.Seek(posicao, SeekOrigin.Begin);
            zip.ReadExactly(z);
            Assert.Equal(0x06064B50u, BinaryPrimitives.ReadUInt32LittleEndian(z));
            total = BinaryPrimitives.ReadInt64LittleEndian(z.AsSpan(32));
            deslocamento = BinaryPrimitives.ReadInt64LittleEndian(z.AsSpan(48));
        }

        var entradas = new List<Entrada>();
        zip.Seek(deslocamento, SeekOrigin.Begin);
        for (var i = 0; i < total; i++)
        {
            var c = new byte[46];
            zip.ReadExactly(c);
            Assert.Equal(0x02014B50u, BinaryPrimitives.ReadUInt32LittleEndian(c));
            var flags = BinaryPrimitives.ReadUInt16LittleEndian(c.AsSpan(8));
            var metodo = BinaryPrimitives.ReadUInt16LittleEndian(c.AsSpan(10));
            long compactado = BinaryPrimitives.ReadUInt32LittleEndian(c.AsSpan(20));
            long original = BinaryPrimitives.ReadUInt32LittleEndian(c.AsSpan(24));
            int nome = BinaryPrimitives.ReadUInt16LittleEndian(c.AsSpan(28));
            int extra = BinaryPrimitives.ReadUInt16LittleEndian(c.AsSpan(30));
            int comentario = BinaryPrimitives.ReadUInt16LittleEndian(c.AsSpan(32));
            long deslocamentoLocal = BinaryPrimitives.ReadUInt32LittleEndian(c.AsSpan(42));
            var nomeBytes = new byte[nome];
            zip.ReadExactly(nomeBytes);
            var extras = new byte[extra];
            zip.ReadExactly(extras);
            zip.Seek(comentario, SeekOrigin.Current);

            for (var p = 0; p + 4 <= extras.Length;)
            {
                var id = BinaryPrimitives.ReadUInt16LittleEndian(extras.AsSpan(p));
                var tamanho = BinaryPrimitives.ReadUInt16LittleEndian(extras.AsSpan(p + 2));
                if (id == 0x0001)
                {
                    zip64 = true;
                    var q = p + 4;
                    if (original == 0xFFFFFFFF)
                    {
                        original = BinaryPrimitives.ReadInt64LittleEndian(extras.AsSpan(q));
                        q += 8;
                    }

                    if (compactado == 0xFFFFFFFF)
                    {
                        compactado = BinaryPrimitives.ReadInt64LittleEndian(extras.AsSpan(q));
                    }
                }

                p += 4 + tamanho;
            }

            _ = deslocamentoLocal;
            entradas.Add(new Entrada(Encoding.UTF8.GetString(nomeBytes), metodo, flags, compactado, original));
        }

        return new Lido(zip64, entradas);
    }
}

/// <summary>Fluxo que le e grava no arquivo de verdade e registra o MAIOR pedido de cada tipo (prova de leitura e escrita em blocos).</summary>
internal sealed class FluxoSonda : Stream
{
    private readonly Stream _interno;

    public FluxoSonda(Stream interno) => _interno = interno;

    public int MaiorLeitura { get; private set; }

    public int MaiorEscrita { get; private set; }

    public long BytesLidos { get; private set; }

    public long BytesGravados { get; private set; }

    public override bool CanRead => _interno.CanRead;

    public override bool CanSeek => _interno.CanSeek;

    public override bool CanWrite => _interno.CanWrite;

    public override long Length => _interno.Length;

    public override long Position
    {
        get => _interno.Position;
        set => _interno.Position = value;
    }

    public override void Flush() => _interno.Flush();

    public override int Read(byte[] buffer, int offset, int count) => Ler(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer) => Ler(buffer);

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        MaiorLeitura = Math.Max(MaiorLeitura, buffer.Length);
        var n = await _interno.ReadAsync(buffer, cancellationToken);
        BytesLidos += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => _interno.Seek(offset, origin);

    public override void SetLength(long value) => _interno.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count) => Gravar(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer) => Gravar(buffer);

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        MaiorEscrita = Math.Max(MaiorEscrita, buffer.Length);
        BytesGravados += buffer.Length;
        return _interno.WriteAsync(buffer, cancellationToken);
    }

    private int Ler(Span<byte> buffer)
    {
        MaiorLeitura = Math.Max(MaiorLeitura, buffer.Length);
        var n = _interno.Read(buffer);
        BytesLidos += n;
        return n;
    }

    private void Gravar(ReadOnlySpan<byte> buffer)
    {
        MaiorEscrita = Math.Max(MaiorEscrita, buffer.Length);
        BytesGravados += buffer.Length;
        _interno.Write(buffer);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _interno.Dispose();
        }

        base.Dispose(disposing);
    }
}
