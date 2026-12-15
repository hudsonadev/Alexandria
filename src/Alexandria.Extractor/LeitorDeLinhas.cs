namespace Alexandria.Extractor;

internal enum SituacaoDaLinha
{
    Linha,
    FimDoFluxo,
    GrandeDemais,
}

/// <summary>
/// Le linhas de um fluxo (LF, com CR final ignorado) com limite de tamanho. Linha maior que o limite nao e truncada:
/// devolve <see cref="SituacaoDaLinha.GrandeDemais"/> sem acumular o excesso na memoria. Uma ultima linha sem LF vale como linha.
/// </summary>
internal sealed class LeitorDeLinhas
{
    private readonly Stream _fluxo;
    private readonly int _limite;
    private readonly byte[] _buffer = new byte[4096];
    private int _inicio;
    private int _fim;

    public LeitorDeLinhas(Stream fluxo, int limiteEmBytes)
    {
        _fluxo = fluxo;
        _limite = limiteEmBytes;
    }

    public SituacaoDaLinha Ler(out byte[] linha)
    {
        using var acumulado = new MemoryStream();
        while (true)
        {
            if (_inicio == _fim)
            {
                _inicio = 0;
                _fim = _fluxo.Read(_buffer, 0, _buffer.Length);
                if (_fim == 0)
                {
                    return Terminar(acumulado, out linha, fimDoFluxo: true);
                }
            }

            var disponivel = new ReadOnlySpan<byte>(_buffer, _inicio, _fim - _inicio);
            var posicaoDoLf = disponivel.IndexOf((byte)'\n');
            var consumir = posicaoDoLf < 0 ? disponivel.Length : posicaoDoLf;
            if (acumulado.Length + consumir > _limite + 1)
            {
                linha = [];
                return SituacaoDaLinha.GrandeDemais;
            }

            acumulado.Write(disponivel[..consumir]);
            _inicio += consumir + (posicaoDoLf < 0 ? 0 : 1);
            if (posicaoDoLf >= 0)
            {
                return Terminar(acumulado, out linha, fimDoFluxo: false);
            }
        }
    }

    private SituacaoDaLinha Terminar(MemoryStream acumulado, out byte[] linha, bool fimDoFluxo)
    {
        var bytes = acumulado.ToArray();
        if (bytes.Length > 0 && bytes[^1] == (byte)'\r')
        {
            bytes = bytes[..^1];
        }

        if (bytes.Length > _limite)
        {
            linha = [];
            return SituacaoDaLinha.GrandeDemais;
        }

        linha = bytes;
        return fimDoFluxo && bytes.Length == 0 ? SituacaoDaLinha.FimDoFluxo : SituacaoDaLinha.Linha;
    }
}
