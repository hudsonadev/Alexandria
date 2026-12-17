namespace Alexandria.Infrastructure.Extracao;

/// <summary>
/// Configuracao do cliente do extrator. Padroes da ARCHITECTURE 4.3 (propostas): 30 s sem resposta = travado;
/// 1 GB de memoria por processo no Job Object. Em <c>inspecionar</c>, <c>TempoLimite</c> e o prazo da chamada; em <c>extrair</c>, o prazo sem mensagem nova.
/// </summary>
public sealed record OpcoesDoExtrator(
    string CaminhoDoExecutavel,
    TimeSpan TempoLimite,
    long LimiteDeMemoriaBytes)
{
    public static readonly TimeSpan TempoLimitePadrao = TimeSpan.FromSeconds(30);
    public const long LimiteDeMemoriaPadraoBytes = 1024L * 1024 * 1024;

    /// <summary>Teto da chamada inteira de <c>extrair</c> (proposta: 60 minutos). O prazo "sem resposta" (<c>TempoLimite</c>) vale a cada pagina; este vale para o conjunto.</summary>
    public static readonly TimeSpan TempoTotalDaExtracaoPadrao = TimeSpan.FromMinutes(60);

    public OpcoesDoExtrator(string caminhoDoExecutavel)
        : this(caminhoDoExecutavel, TempoLimitePadrao, LimiteDeMemoriaPadraoBytes)
    {
    }

    /// <summary>Teto da chamada inteira de <c>extrair</c>. <c>TempoLimite</c> e, nela, o maximo SEM chegar uma mensagem nova.</summary>
    public TimeSpan TempoTotalDaExtracao { get; init; } = TempoTotalDaExtracaoPadrao;

    /// <summary>
    /// Pasta onde o extrator grava o bitmap do comando <c>capa</c> (arquivo temporario por chamada, apagado ao fim). Nulo = a pasta temporaria do usuario. A partida real informa
    /// <c>PastasDoAplicativo.Temporaria</c>.
    /// </summary>
    public string? PastaDasCapas { get; init; }

    /// <summary>Argumentos fixos passados ao executavel (o executavel de teste usa para escolher o comportamento).</summary>
    public IReadOnlyList<string> Argumentos { get; init; } = [];
}
