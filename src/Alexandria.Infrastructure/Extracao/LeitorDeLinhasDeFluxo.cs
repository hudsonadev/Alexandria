namespace Alexandria.Infrastructure.Extracao;

internal enum SituacaoDaLeitura
{
    Linha,
    FimDoFluxo,
    LinhaGrandeDemais,
}

internal readonly record struct LinhaLida(SituacaoDaLeitura Situacao, byte[] Bytes);

/// <summary>
/// Le linhas (terminadas em LF, com CR final ignorado) de um fluxo de bytes com limite de tamanho. Uma linha maior que o
/// limite nao e truncada: a leitura para e informa <see cref="SituacaoDaLeitura.LinhaGrandeDemais"/>, sem acumular memoria.
/// </summary>
internal sealed class LeitorDeLinhasDeFluxo
{
    private readonly Stream _fluxo;
    private readonly int _limite;
    private readonly byte[] _buffer = new byte[4096];
    private int _inicio;
    private int _fim;

    public LeitorDeLinhasDeFluxo(Stream fluxo, int limiteDeLinhaEmBytes)
    {
        _fluxo = fluxo;
        _limite = limiteDeLinhaEmBytes;
    }

    public async ValueTask<LinhaLida> LerAsync(CancellationToken ct)
    {
        var linha = new MemoryStream();
        while (true)
        {
            if (_inicio == _fim)
            {
                _inicio = 0;
                _fim = await _fluxo.ReadAsync(_buffer, ct).ConfigureAwait(false);
                if (_fim == 0)
                {
                    return new LinhaLida(SituacaoDaLeitura.FimDoFluxo, []);
                }
            }

            var disponivel = new ReadOnlySpan<byte>(_buffer, _inicio, _fim - _inicio);
            var posicaoDoLf = disponivel.IndexOf((byte)'\n');
            var consumir = posicaoDoLf < 0 ? disponivel.Length : posicaoDoLf;
            if (linha.Length + consumir > _limite + 1)
            {
                return new LinhaLida(SituacaoDaLeitura.LinhaGrandeDemais, []);
            }

            linha.Write(disponivel[..consumir]);
            _inicio += consumir + (posicaoDoLf < 0 ? 0 : 1);
            if (posicaoDoLf >= 0)
            {
                var bytes = linha.ToArray();
                if (bytes.Length > 0 && bytes[^1] == (byte)'\r')
                {
                    bytes = bytes[..^1];
                }

                return bytes.Length > _limite
                    ? new LinhaLida(SituacaoDaLeitura.LinhaGrandeDemais, [])
                    : new LinhaLida(SituacaoDaLeitura.Linha, bytes);
            }
        }
    }
}
