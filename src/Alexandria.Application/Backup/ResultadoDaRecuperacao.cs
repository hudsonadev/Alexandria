using Alexandria.Domain;

namespace Alexandria.Application.Backup;

public enum DesfechoDaRecuperacao
{
    /// <summary>Nao havia restauracao pendente (nenhum diario): a partida segue normalmente.</summary>
    NadaAFazer,

    /// <summary>A troca foi concluida e conferida: <c>dados\</c> agora e a biblioteca restaurada e a copia anterior foi apagada.</summary>
    Restaurado,

    /// <summary>
    /// A restauracao NAO aconteceu (ou foi desfeita) e <c>dados\</c> esta integro: ou e a biblioteca anterior ou, num caso ambiguo, o que havia
    /// (veja <see cref="ResultadoDaRecuperacao.Erro"/>). O aplicativo pode abrir; a interface deve avisar.
    /// </summary>
    NaoRestaurado,

    /// <summary>Havia uma restauracao pendente, mas outra instancia do aplicativo esta viva: nada foi feito (so a primeira instancia recupera).</summary>
    OutraInstanciaViva,

    /// <summary>
    /// <c>dados\</c> nao existe e a recuperacao nao conseguiu restaura-lo (estado ambiguo ou falha ao devolver a copia anterior). Nada foi apagado.
    /// O aplicativo NAO deve abrir nem criar um banco vazio por cima: mostrar a falha de partida.
    /// </summary>
    DadosIrrecuperaveis,
}

/// <summary>Uma linha do registro da recuperacao, sem caminho do usuario (so ids, estados e passos). A partida a grava no log quando o log existe.</summary>
public sealed record EventoDaRecuperacao(bool Grave, string Texto);

/// <summary>
/// O que a rotina de recuperacao fez na partida (E6-4). E o que a tela do E6-5 mostra: "Restaurado: N livros" ou o erro.
/// </summary>
/// <param name="Id">Guid da restauracao a que o resultado se refere (null se nao havia).</param>
/// <param name="NomeDoBackup">Arquivo de backup de origem, so para exibir.</param>
/// <param name="Contagens">Contagens da biblioteca restaurada (livros, marcadores, destaques, notas) quando a restauracao se concluiu.</param>
/// <param name="Erro">Por que nao restaurou; codigo <c>restauracao_*</c> e mensagem sem caminho.</param>
/// <param name="Eventos">Registro do que a rotina fez, para o log.</param>
public sealed record ResultadoDaRecuperacao(
    DesfechoDaRecuperacao Desfecho,
    Guid? Id = null,
    string? NomeDoBackup = null,
    ContagensDoBackup? Contagens = null,
    Erro? Erro = null,
    IReadOnlyList<EventoDaRecuperacao>? Eventos = null)
{
    public static ResultadoDaRecuperacao NadaAFazer { get; } = new(DesfechoDaRecuperacao.NadaAFazer);

    /// <summary>Livros da biblioteca restaurada; 0 se nao houve restauracao.</summary>
    public int LivrosRestaurados => Desfecho == DesfechoDaRecuperacao.Restaurado ? Contagens?.Livros ?? 0 : 0;

    /// <summary>O aplicativo pode abrir (<c>dados\</c> existe e foi conferido ou nao foi tocado).</summary>
    public bool PodeAbrir => Desfecho != DesfechoDaRecuperacao.DadosIrrecuperaveis;

    public IReadOnlyList<EventoDaRecuperacao> EventosOuVazio => Eventos ?? [];
}
