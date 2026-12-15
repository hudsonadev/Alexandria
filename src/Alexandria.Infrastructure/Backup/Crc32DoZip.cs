namespace Alexandria.Infrastructure.Backup;

/// <summary>CRC-32 (o do ZIP, polinomio 0xEDB88320). So para o manifesto, que nenhum SHA-256 cobre: o ZIP guarda o CRC de cada entrada e o .NET nao o confere na leitura.</summary>
internal static class Crc32DoZip
{
    private static readonly uint[] Tabela = Criar();

    public static uint Atualizar(uint atual, ReadOnlySpan<byte> bytes)
    {
        var crc = ~atual;
        foreach (var b in bytes)
        {
            crc = Tabela[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    private static uint[] Criar()
    {
        var tabela = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            tabela[n] = c;
        }

        return tabela;
    }
}
