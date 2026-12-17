namespace Alexandria.Infrastructure.Capas;

/// <summary>
/// Leitura minima de um JPEG: so confere que o arquivo esta inteiro (comeca com SOI e termina com EOI) e le a largura e a altura do quadro (marcador SOFn). Serve para o cache
/// de capas tratar arquivo truncado, zerado ou que nao e JPEG como ausente, sem decodificar a imagem.
/// </summary>
internal static class LeitorDeJpeg
{
    public static bool TentarLerDimensoes(ReadOnlySpan<byte> jpeg, out int largura, out int altura)
    {
        largura = altura = 0;
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8 || jpeg[^2] != 0xFF || jpeg[^1] != 0xD9)
        {
            return false;
        }

        var i = 2;
        while (i + 3 < jpeg.Length)
        {
            if (jpeg[i] != 0xFF)
            {
                return false;
            }

            var marcador = jpeg[i + 1];
            if (marcador == 0xFF)
            {
                i++; // bytes de preenchimento antes do marcador
                continue;
            }

            if (marcador is 0x01 or (>= 0xD0 and <= 0xD8))
            {
                i += 2; // marcadores sem corpo
                continue;
            }

            if (marcador == 0xD9)
            {
                return false; // fim da imagem sem ter visto o quadro
            }

            var tamanho = (jpeg[i + 2] << 8) | jpeg[i + 3];
            if (tamanho < 2 || i + 2 + tamanho > jpeg.Length)
            {
                return false;
            }

            // SOF0..SOF15, menos DHT (C4), JPG (C8) e DAC (CC), que nao sao quadros.
            if (marcador is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                if (tamanho < 8)
                {
                    return false;
                }

                altura = (jpeg[i + 5] << 8) | jpeg[i + 6];
                largura = (jpeg[i + 7] << 8) | jpeg[i + 8];
                return largura > 0 && altura > 0;
            }

            i += 2 + tamanho;
        }

        return false;
    }
}
