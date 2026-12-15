using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Application.Backup;

public enum DesfechoDoAviso
{
    /// <summary>A restauracao foi concluida na partida: a biblioteca agora e a do backup.</summary>
    Restaurado,

    /// <summary>A restauracao NAO aconteceu (ou foi desfeita) e a biblioteca anterior esta intacta; o erro diz por que.</summary>
    NaoRestaurado,

    /// <summary>
    /// A restauracao foi interrompida e o aplicativo nao sabe qual biblioteca esta em <c>dados\</c> (<c>restauracao_estado_ambiguo</c>): ela foi aberta, nada
    /// foi apagado, e a tela NAO pode prometer "seus livros foram mantidos". Distinto de <see cref="NaoRestaurado"/> (E6-5, volta-ambiguo).
    /// </summary>
    Ambiguo,
}

/// <summary>
/// O que a recuperacao da restauracao fez na partida, guardado ate a pessoa ver (E6-5). Sem caminho absoluto: so o nome do backup, as
/// contagens e o CODIGO do erro (o texto vem do catalogo).
/// </summary>
/// <param name="Id">Guid da restauracao a que o aviso se refere.</param>
/// <param name="NomeDoBackup">Nome do arquivo de backup de origem (so para exibir).</param>
/// <param name="Contagens">Contagens da biblioteca restaurada (so em <see cref="DesfechoDoAviso.Restaurado"/>).</param>
/// <param name="Erro">Por que nao restaurou (em <see cref="DesfechoDoAviso.NaoRestaurado"/> e <see cref="DesfechoDoAviso.Ambiguo"/>).</param>
/// <param name="RegistradoEm">Quando a partida gravou o aviso (UTC).</param>
public sealed record AvisoDaRestauracao(
    DesfechoDoAviso Desfecho, Guid? Id, string? NomeDoBackup, ContagensDoBackup? Contagens, Erro? Erro, DateTimeOffset RegistradoEm)
{
    public bool EhAmbiguo => Desfecho == DesfechoDoAviso.Ambiguo;

    public int LivrosRestaurados => Desfecho == DesfechoDoAviso.Restaurado ? Contagens?.Livros ?? 0 : 0;

    /// <summary>Havia uma copia anterior (<c>dados.anterior</c>) de uma tentativa que nao terminou e a restauracao foi recusada para nao a perder.</summary>
    public bool AnteriorPendente =>
        Erro is { } erro && erro.Codigo == CodigosDeErro.Restauracao.AnteriorPendente;
}

/// <summary>
/// Avisos que sobrevivem a fechar o aplicativo sem ve-los (E6-5, recomendacao 1 do E6-4). A PARTIDA grava o aviso da restauracao logo apos a
/// recuperacao (arquivo <c>avisos\restauracao.json</c>, fora de <c>dados\</c>); a interface o mostra e so o remove quando a pessoa o dispensa.
/// </summary>
public interface IAvisosDoApp
{
    /// <summary>O aviso guardado ou null (nao ha, ou o arquivo esta corrompido: nesse caso ele e ignorado e a falha vai para o log).</summary>
    AvisoDaRestauracao? ObterAvisoDaRestauracao();

    /// <summary>A pessoa viu e dispensou: remove o arquivo. Idempotente. Falha ao remover e registrada no log (o aviso reaparece na proxima vez).</summary>
    void DispensarAvisoDaRestauracao();
}
