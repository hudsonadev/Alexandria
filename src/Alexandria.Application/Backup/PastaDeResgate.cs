namespace Alexandria.Application.Backup;

/// <summary>
/// Onde estao os livros quando a restauracao foi interrompida e <c>dados\</c> nao existe (E6-5, T-8). A janela de falha de partida usa isto para
/// dizer o passo certo, sem caminho absoluto: renomear <c>dados.anterior</c>, mover a pasta <c>dados</c> da area, ou so explicar.
/// </summary>
public enum PastaDeResgate
{
    /// <summary>Nem <c>dados.anterior</c> nem a area da restauracao foram encontradas (nao deveria acontecer).</summary>
    Nenhuma,

    /// <summary>Existe <c>dados.anterior</c>, dentro da pasta do ALEXANDRIA: a biblioteca de antes da restauracao.</summary>
    DadosAnterior,

    /// <summary>Nao ha <c>dados.anterior</c>, mas ha a pasta <c>dados</c> dentro de uma area <c>restauracao-*</c>, na pasta temp do ALEXANDRIA.</summary>
    AreaDaRestauracao,
}
