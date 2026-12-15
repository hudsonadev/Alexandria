using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Valores validos de <c>highlight.anchor_status</c> (DATA-MODEL 2.6). A deteccao de arquivo alterado NAO os muda (reancoragem e pos-MVP).
/// </summary>
public static class EstadosDaAncora
{
    public const string Ok = "ok";
    public const string Reancorado = "reanchored";
    public const string PrecisaDeRevisao = "needs_review";
    public const string Perdido = "lost";

    internal static bool EhValido(string? estado) => estado is Ok or Reancorado or PrecisaDeRevisao or Perdido;
}

/// <summary>
/// A linha INTEIRA de um destaque, lida do banco na mesma transacao da exclusao e ANTES dela (E7-5, A-05): e o que
/// <see cref="IDesfazerExclusaoDeDestaque"/> regrava para o destaque voltar identico (mesmo id, retangulos, citacao, prefixo e sufixo, cor,
/// hash de ancora, estado da ancora e datas). Nao reabre o PDF. A interface guarda este objeto em memoria durante a janela de desfazer e o devolve
/// a <see cref="IDesfazerExclusaoDeDestaque"/>; nao e persistido nem exposto fora do processo.
/// </summary>
public sealed record InstantaneoDeDestaque
{
    public InstantaneoDeDestaque(
        Destaque destaque, HashSha256 hashDoArquivo, string cor, string prefixo, string sufixo, string estadoDaAncora,
        double? larguraDaPaginaPt, double? alturaDaPaginaPt, int? rotacaoDaPagina, DateTimeOffset atualizadoEm, bool tinhaNota)
    {
        ArgumentNullException.ThrowIfNull(destaque);
        ArgumentNullException.ThrowIfNull(cor);
        ArgumentNullException.ThrowIfNull(prefixo);
        ArgumentNullException.ThrowIfNull(sufixo);
        if (cor.Length is < 1 or > 32)
        {
            throw new ArgumentException("A cor (chave de paleta) deve ter de 1 a 32 caracteres.", nameof(cor));
        }

        if (!EstadosDaAncora.EhValido(estadoDaAncora))
        {
            throw new ArgumentException("Estado de ancora desconhecido.", nameof(estadoDaAncora));
        }

        if (larguraDaPaginaPt is <= 0 || alturaDaPaginaPt is <= 0 || rotacaoDaPagina is not (null or 0 or 90 or 180 or 270))
        {
            throw new ArgumentException("Dimensoes ou rotacao da pagina invalidas.");
        }

        Destaque = destaque;
        HashDoArquivo = hashDoArquivo;
        Cor = cor;
        Prefixo = prefixo;
        Sufixo = sufixo;
        EstadoDaAncora = estadoDaAncora;
        LarguraDaPaginaPt = larguraDaPaginaPt;
        AlturaDaPaginaPt = alturaDaPaginaPt;
        RotacaoDaPagina = rotacaoDaPagina;
        AtualizadoEm = atualizadoEm;
        TinhaNota = tinhaNota;
    }

    /// <summary>Id, livro, pagina, retangulos, citacao, versao da geometria e instante de criacao originais.</summary>
    public Destaque Destaque { get; }

    /// <summary>SHA-256 do PDF contra o qual o destaque foi criado (<c>anchor_file_hash</c>), NAO o do arquivo de agora.</summary>
    public HashSha256 HashDoArquivo { get; }

    public string Cor { get; }

    public string Prefixo { get; }

    public string Sufixo { get; }

    /// <summary>Um de <see cref="EstadosDaAncora"/>.</summary>
    public string EstadoDaAncora { get; }

    public double? LarguraDaPaginaPt { get; }

    public double? AlturaDaPaginaPt { get; }

    public int? RotacaoDaPagina { get; }

    public DateTimeOffset AtualizadoEm { get; }

    /// <summary>
    /// O destaque tinha uma nota ligada quando foi lido. Com nota, a exclusao a transforma em nota de pagina e o desfazer NAO existe (a
    /// confirmacao na linha substitui o desfazer, DEC-048): <see cref="IDesfazerExclusaoDeDestaque"/> recusa.
    /// </summary>
    public bool TinhaNota { get; }

    public LivroId Livro => Destaque.LivroId;

    public Guid Id => Destaque.Id;

    /// <summary>Mesmo destaque: mesmo id, livro, pagina, retangulos, citacao, criacao e hash de ancora (datas de atualizacao e estado da ancora nao contam).</summary>
    public bool EhOMesmoQue(InstantaneoDeDestaque outro) =>
        Id == outro.Id
        && Livro == outro.Livro
        && Destaque.Pagina == outro.Destaque.Pagina
        && Destaque.Citacao == outro.Destaque.Citacao
        && Destaque.CriadoEm.ToUnixTimeMilliseconds() == outro.Destaque.CriadoEm.ToUnixTimeMilliseconds() // o banco guarda milissegundos
        && HashDoArquivo == outro.HashDoArquivo
        && Destaque.Retangulos.SequenceEqual(outro.Destaque.Retangulos);
}

/// <summary>O que aconteceu ao regravar um destaque excluido.</summary>
public enum ResultadoDaReinsercao
{
    /// <summary>A linha foi gravada.</summary>
    Inserido,

    /// <summary>Ja existia, identica (idempotencia: o desfazer repetido nao muda nada).</summary>
    JaExistiaIgual,

    /// <summary>Ja existe um destaque com o mesmo id mas DIFERENTE (ou de outro livro): nada foi gravado.</summary>
    Conflito,
}

/// <summary>
/// Resultado de <see cref="IExcluirDestaqueComDesfazer"/>.
/// </summary>
/// <param name="Restantes">Os destaques que sobraram no livro.</param>
/// <param name="Instantaneo">A linha excluida, lida antes de excluir; nulo se o destaque ja nao existia (ou se a linha esta fora do que o dominio aceita: nada a desfazer).</param>
public sealed record ExclusaoDeDestaque(DestaquesDoLivro Restantes, InstantaneoDeDestaque? Instantaneo)
{
    /// <summary>A interface pode oferecer "Desfazer": ha instantaneo e o destaque NAO tinha nota.</summary>
    public bool PodeDesfazer => Instantaneo is { TinhaNota: false };
}
