using Alexandria.Application.Armazenamento;
using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// O que ficou guardado, FORA do banco, sobre o arquivo de um livro (E7-5): a ultima medida do PDF (tamanho, data e SHA-256 observados) e a
/// versao do arquivo para a qual a pessoa dispensou o aviso. Os dois fatos andam juntos porque a medida evita recalcular o hash a cada
/// abertura e a Estante a usa para o selo "PDF alterado" sem ler arquivo nenhum.
/// </summary>
/// <param name="Livro">O livro a que a entrada se refere.</param>
/// <param name="Arquivo">Tamanho e data observados quando o hash foi calculado.</param>
/// <param name="HashObservado">SHA-256 do arquivo naquela medida.</param>
/// <param name="DispensadoParaOHash">A versao (SHA-256) para a qual o aviso foi dispensado, ou nulo.</param>
public sealed record ConferenciaGuardada(LivroId Livro, ObservacaoDoArquivo Arquivo, HashSha256 HashObservado, HashSha256? DispensadoParaOHash)
{
    /// <summary>A medida vale para o arquivo de agora (mesmo tamanho e mesma data).</summary>
    public bool ValeParaOArquivo(ObservacaoDoArquivo agora) => Arquivo == agora;

    public bool DispensadoParaEsteHash => DispensadoParaOHash is { } dispensado && dispensado == HashObservado;
}

/// <summary>
/// Memoria local do arquivo alterado (<c>avisos\arquivos-alterados.json</c>), no padrao de <c>avisos\restauracao.json</c>: fora de
/// <c>dados\</c> (restaurar e backup nunca a tocam), JSON versionado e estrito, gravacao atomica, limites de tamanho. Perder o arquivo e
/// inofensivo: o aviso volta e o hash e recalculado. Nenhum metodo lanca por E/S.
/// </summary>
public interface IRegistroDeArquivosConferidos
{
    /// <summary>A entrada do livro ou nulo.</summary>
    ConferenciaGuardada? Obter(LivroId livro);

    /// <summary>
    /// Guarda a medida do arquivo (mantendo a dispensa que ja existisse). Melhor esforco: falha de gravacao so vai para o log e a medida continua
    /// valendo na memoria ate o fim do processo. Devolve se foi gravada em disco.
    /// </summary>
    bool GuardarConferencia(LivroId livro, ObservacaoDoArquivo arquivo, HashSha256 hash);

    /// <summary>
    /// Guarda que a pessoa dispensou o aviso para esta versao do arquivo. So vale se foi gravado em disco: devolve false (e nada muda, nem na
    /// memoria) se a gravacao falhou.
    /// </summary>
    bool GuardarDispensa(LivroId livro, HashSha256 versaoDoArquivo);

    /// <summary>Apaga as entradas de livros que nao estao mais na biblioteca. Devolve quantas sairam. Sem nada a apagar, nao grava.</summary>
    int RemoverOrfaos(IReadOnlyCollection<LivroId> livrosExistentes);
}
