using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>Ferramentas de teste para adulterar e forjar pacotes: so System.IO.Compression e bytes crus, nenhum codigo de producao.</summary>
internal static class ZipDeTeste
{
    internal sealed record EntradaLida(string Nome, byte[] Conteudo, CompressionLevel Nivel);

    public static List<EntradaLida> Ler(string caminho)
    {
        using var zip = ZipFile.OpenRead(caminho);
        var r = new List<EntradaLida>();
        foreach (var e in zip.Entries)
        {
            using var f = e.Open();
            using var m = new MemoryStream();
            f.CopyTo(m);
            r.Add(new EntradaLida(e.FullName, m.ToArray(), e.FullName.EndsWith(".pdf", StringComparison.Ordinal) ? CompressionLevel.NoCompression : CompressionLevel.Optimal));
        }

        return r;
    }

    /// <summary>Grava um ZIP novo (duplicatas e nomes hostis sao permitidos pelo modo Create).</summary>
    public static void Escrever(string caminho, IEnumerable<EntradaLida> entradas)
    {
        using var f = new FileStream(caminho, FileMode.CreateNew);
        using var zip = new ZipArchive(f, ZipArchiveMode.Create);
        foreach (var e in entradas)
        {
            var entrada = zip.CreateEntry(e.Nome, e.Nivel);
            using var s = entrada.Open();
            s.Write(e.Conteudo);
        }
    }

    public static void AlterarByte(string caminho, long posicao)
    {
        using var f = new FileStream(caminho, FileMode.Open, FileAccess.ReadWrite);
        f.Position = posicao;
        var b = f.ReadByte();
        f.Position = posicao;
        f.WriteByte((byte)(b ^ 0x01));
    }

    /// <summary>Posicao dos dados (apos o cabecalho local) e tamanho compactado de uma entrada, lidos do diretorio central.</summary>
    public static (long Inicio, long Compactado) LocalizarDados(string caminho, string nome)
    {
        var bytes = File.ReadAllBytes(caminho);
        var eocd = bytes.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x05, 0x06 });
        int total = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(eocd + 10));
        long cd = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(eocd + 16));
        for (var i = 0; i < total; i++)
        {
            var c = bytes.AsSpan((int)cd);
            long compactado = BinaryPrimitives.ReadUInt32LittleEndian(c[20..]);
            int n = BinaryPrimitives.ReadUInt16LittleEndian(c[28..]);
            int x = BinaryPrimitives.ReadUInt16LittleEndian(c[30..]);
            int k = BinaryPrimitives.ReadUInt16LittleEndian(c[32..]);
            long local = BinaryPrimitives.ReadUInt32LittleEndian(c[42..]);
            if (Encoding.UTF8.GetString(c.Slice(46, n)) == nome)
            {
                int ln = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)local + 26));
                int lx = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)local + 28));
                return (local + 30 + ln + lx, compactado);
            }

            cd += 46 + n + x + k;
        }

        throw new InvalidOperationException(nome);
    }

    /// <summary>Altera um campo de 32 bits da entrada no diretorio central (deslocamento 20 = compactado, 24 = original).</summary>
    public static void AlterarCampoDoDiretorioCentral(string caminho, string nome, int deslocamento, uint valor)
    {
        var bytes = File.ReadAllBytes(caminho);
        var eocd = bytes.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x05, 0x06 });
        int total = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(eocd + 10));
        long cd = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(eocd + 16));
        for (var i = 0; i < total; i++)
        {
            int n = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)cd + 28));
            int x = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)cd + 30));
            int k = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)cd + 32));
            if (Encoding.UTF8.GetString(bytes, (int)cd + 46, n) == nome)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)cd + deslocamento), valor);
                File.WriteAllBytes(caminho, bytes);
                return;
            }

            cd += 46 + n + x + k;
        }

        throw new InvalidOperationException(nome);
    }

    /// <summary>ZIP montado byte a byte, com tamanhos DECLARADOS livres (mentirosos).</summary>
    public static byte[] Forjar(params (string Nome, byte[] Dados, ushort Metodo, uint Compactado, uint Original)[] entradas)
    {
        using var m = new MemoryStream();
        var w = new BinaryWriter(m);
        var locais = new List<long>();
        foreach (var e in entradas)
        {
            locais.Add(m.Position);
            var nome = Encoding.UTF8.GetBytes(e.Nome);
            w.Write(0x04034B50u); w.Write((ushort)20); w.Write((ushort)0x800); w.Write(e.Metodo); w.Write(0u);
            w.Write(0u); w.Write(e.Compactado); w.Write(e.Original); w.Write((ushort)nome.Length); w.Write((ushort)0);
            w.Write(nome); w.Write(e.Dados);
        }

        var inicioCd = m.Position;
        for (var i = 0; i < entradas.Length; i++)
        {
            var e = entradas[i];
            var nome = Encoding.UTF8.GetBytes(e.Nome);
            w.Write(0x02014B50u); w.Write((ushort)20); w.Write((ushort)20); w.Write((ushort)0x800); w.Write(e.Metodo); w.Write(0u);
            w.Write(0u); w.Write(e.Compactado); w.Write(e.Original); w.Write((ushort)nome.Length); w.Write((ushort)0); w.Write((ushort)0);
            w.Write((ushort)0); w.Write((ushort)0); w.Write(0u); w.Write((uint)locais[i]); w.Write(nome);
        }

        var tamanhoCd = m.Position - inicioCd;
        w.Write(0x06054B50u); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)entradas.Length); w.Write((ushort)entradas.Length);
        w.Write((uint)tamanhoCd); w.Write((uint)inicioCd); w.Write((ushort)0);
        return m.ToArray();
    }

    public static byte[] Deflate(byte[] dados)
    {
        using var m = new MemoryStream();
        using (var d = new DeflateStream(m, CompressionLevel.Optimal, leaveOpen: true))
        {
            d.Write(dados);
        }

        return m.ToArray();
    }
}
