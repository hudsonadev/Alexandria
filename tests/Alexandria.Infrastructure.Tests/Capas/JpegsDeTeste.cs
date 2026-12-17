namespace Alexandria.Infrastructure.Tests.Capas;

internal static class JpegsDeTeste
{
    /// <summary>JPEG minimo que o leitor do cache aceita (SOI, quadro SOF0 com as dimensoes, <paramref name="enchimento"/> bytes de lixo dentro de um APP0, EOI). Nao e decodificavel: so serve de arquivo de cache.</summary>
    public static byte[] Minimo(int largura = 237, int altura = 336, int enchimento = 0)
    {
        var bytes = new List<byte> { 0xFF, 0xD8 };
        if (enchimento > 0)
        {
            var tamanho = enchimento + 2;
            bytes.AddRange([0xFF, 0xE0, (byte)(tamanho >> 8), (byte)tamanho]);
            bytes.AddRange(new byte[enchimento]);
        }

        bytes.AddRange([0xFF, 0xC0, 0x00, 0x0B, 0x08, (byte)(altura >> 8), (byte)altura, (byte)(largura >> 8), (byte)largura, 0x01, 0x01, 0x11, 0x00]);
        bytes.AddRange([0xFF, 0xD9]);
        return [.. bytes];
    }
}
