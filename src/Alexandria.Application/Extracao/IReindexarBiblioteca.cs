using Alexandria.Domain;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Reindexacao automatica da biblioteca (E5-5; ARCHITECTURE 4.5 e 4.7, A-07): refaz o indice de texto dos livros que precisam, em fila, UM por vez, sem UI.
/// Entram na fila (so uma vez por chamada, nunca em laco): livros que ainda nao foram indexados (inclusive os que a recuperacao da partida devolveu a
/// "nao indexado"), livros em <c>ExtracaoFalhou</c> ("tenta de novo na proxima vez que abrir": UMA nova tentativa por abertura do app) e livros cujo indice foi
/// feito com extrator ou normalizador MAIS ANTIGOS que os atuais. Cada livro e refeito por <see cref="IExtrairEIndexarLivro"/>, que troca o indice numa
/// transacao so e nunca perde o indice bom se a nova tentativa falhar.
/// <para>
/// Cede a operacoes longas da biblioteca: enquanto ha backup ou restauracao em andamento (ou restauracao agendada), espera (nao conta como falha) e so
/// continua quando o coordenador volta a ocioso. PDF ausente ou sem acesso nao e falha de extracao: o livro e pulado e fica registrado. Nunca lanca por livro
/// ruim; so o cancelamento encerra a fila (o livro em andamento termina desfeito: o indice antigo fica intacto).
/// </para>
/// </summary>
public interface IReindexarBiblioteca
{
    /// <param name="progresso">Recebe um relato a cada mudanca (fase, livro em andamento, contagens). Nunca e chamado depois de o metodo terminar.</param>
    Task<ResumoDaReindexacao> ExecutarAsync(IProgress<ProgressoDaReindexacao>? progresso, CancellationToken ct);
}

/// <summary>Por que um livro entrou na fila.</summary>
public enum MotivoDaReindexacao
{
    /// <summary>O livro nunca foi indexado (ou voltou a "nao indexado" depois de uma indexacao interrompida).</summary>
    SemIndice,

    /// <summary>A extracao do livro falhou antes: uma nova tentativa por abertura do app (ARCHITECTURE 4.5).</summary>
    NovaTentativaAposFalha,

    /// <summary>O indice foi feito com uma versao do extrator anterior a atual (ou outro extrator).</summary>
    ExtratorDesatualizado,

    /// <summary>O indice foi feito com uma versao do normalizador anterior a atual (ou sem versao gravada).</summary>
    NormalizadorDesatualizado,
}

public enum FaseDaReindexacao
{
    /// <summary>Lendo o banco para montar a fila.</summary>
    Procurando,

    /// <summary>Refazendo o indice do livro <see cref="ProgressoDaReindexacao.LivroAtual"/>.</summary>
    Reindexando,

    /// <summary>Parada porque ha backup ou restauracao em andamento; continua sozinha quando terminar.</summary>
    EsperandoOBackup,

    /// <summary>A fila acabou (veja <see cref="ResumoDaReindexacao"/>).</summary>
    Concluida,

    /// <summary>Foi cancelada (o app fechou, por exemplo).</summary>
    Cancelada,
}

/// <summary>
/// Andamento observavel (para uma UI futura; nao ha tela no E5-5). <see cref="Feitos"/> conta os livros ja resolvidos da fila de <see cref="TotalNaFila"/>;
/// <see cref="PaginasProcessadas"/> e <see cref="TotalDePaginas"/> sao do livro em andamento (0 fora da fase <see cref="FaseDaReindexacao.Reindexando"/>).
/// </summary>
public sealed record ProgressoDaReindexacao(
    FaseDaReindexacao Fase, int TotalNaFila, int Feitos, LivroId? LivroAtual, int PaginasProcessadas, int TotalDePaginas);

/// <summary>
/// O que a fila fez. <see cref="Reindexados"/>: o texto foi lido e o indice trocado (inclusive o livro que agora e escaneado). <see cref="Falhas"/>: o extrator falhou
/// de novo (o estado e a causa ficam gravados no livro; se havia indice bom, ele foi mantido, e <see cref="IndicesMantidos"/> conta esses). <see cref="Pulados"/>:
/// PDF ausente ou sem acesso, ou livro que sumiu: nao e falha de extracao. <see cref="ComErro"/>: o banco recusou ou houve erro inesperado (o indice anterior continua).
/// </summary>
public sealed record ResumoDaReindexacao(
    int TotalNaFila, int Reindexados, int Falhas, int IndicesMantidos, int Pulados, int ComErro, bool Cancelada)
{
    public static ResumoDaReindexacao Vazio { get; } = new(0, 0, 0, 0, 0, 0, false);
}
