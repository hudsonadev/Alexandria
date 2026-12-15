namespace Alexandria.Infrastructure.Backup;

/// <summary>Os passos da rotina em que a execucao pode ser interrompida. Cada um tem um "antes" e um "depois" no gancho de teste.</summary>
internal enum PassoDaRecuperacao
{
    EscreverTrocando,
    DiarioGravadoNoTemporario,
    MoverDadosParaAnterior,
    MoverAreaParaDados,
    EscreverTrocado,
    ConferirBancoNovo,
    EscreverConcluido,
    ApagarAnterior,
    ApagarDiario,
    ApagarArea,
    EscreverRevertendo,
    DescartarDadosNovos,
    RestaurarAnterior,
    EscreverFalhou,
    ApagarDescartados,
}

/// <summary>
/// Pontos de variacao da rotina de recuperacao. Producao usa os padroes; os testes trocam so o que precisam (morte do processo em cada
/// passo, arquivo em uso, disco cheio, volumes diferentes, relogio de espera).
/// </summary>
internal sealed class OpcoesDaRecuperacao
{
    /// <summary>
    /// Tentativas de uma renomeacao ou exclusao quando o Windows diz "arquivo em uso" (antivirus, indexador, OneDrive). Espera crescente
    /// (dobra a cada vez): 100, 200, 400, 800 e 1600 ms, no total ~3,1 s no pior caso, por operacao.
    /// </summary>
    public int Tentativas { get; init; } = 6;

    public TimeSpan EsperaInicial { get; init; } = TimeSpan.FromMilliseconds(100);

    public Action<TimeSpan> Esperar { get; init; } = Thread.Sleep;

    /// <summary>
    /// Ate quantos bytes de PDFs a revalidacao confere por SHA-256 na partida; acima disso confere so existencia e tamanho (o banco e sempre
    /// conferido por SHA-256). 2 GiB custam ~8 s a 250 MB/s; o preparo ja conferiu cada hash ao extrair.
    /// </summary>
    public long LimiteDeHashDosPdfsEmBytes { get; init; } = 2L * 1024 * 1024 * 1024;

    public int TamanhoDoBuffer { get; init; } = 256 * 1024;

    /// <summary>Renomeia uma pasta para um nome que nao existe (atomico, mesmo volume, write-through).</summary>
    public Action<string, string> MoverPasta { get; init; } = MovedorAtomico.MoverPasta;

    /// <summary>Apaga uma pasta e tudo o que ha nela (uma tentativa; quem chama repete se for "em uso").</summary>
    public Action<string> ApagarPasta { get; init; } = pasta => Directory.Delete(pasta, recursive: true);

    /// <summary>Cria o arquivo temporario do diario (disco cheio e falha de E/S sao injetados aqui).</summary>
    public Func<string, Stream> CriarTemporarioDoDiario { get; init; } = ArquivoDoDiario.CriarTemporarioPadrao;

    /// <summary>Identificador do volume de um caminho; a troca so acontece se a area e <c>dados\</c> estiverem no mesmo.</summary>
    public Func<string, string?> IdentificarVolume { get; init; } = VolumeDoWindows.Identificar;

    /// <summary>Idade minima da area orfa (sem diario) para a varredura apaga-la (mesma regra do preparo).</summary>
    public TimeSpan IdadeMinimaDaAreaOrfa { get; init; } = TimeSpan.FromHours(1);

    /// <summary>So os testes: chamado antes (<c>depois</c> falso) e depois (<c>depois</c> verdadeiro) de cada passo; para "matar o processo", lance <see cref="MorteSimuladaException"/>.</summary>
    public Action<PassoDaRecuperacao, bool>? Gancho { get; init; }
}

/// <summary>
/// "O processo morreu aqui" (so os testes lancam). A rotina de recuperacao NUNCA a captura nem age sobre ela: uma morte de verdade nao roda
/// bloco catch, finally nem limpeza alguma, e a excecao simula isso desfazendo a pilha sem que nada reaja.
/// </summary>
internal sealed class MorteSimuladaException : Exception
{
    public MorteSimuladaException(string onde)
        : base("Morte simulada: " + onde)
    {
    }
}
