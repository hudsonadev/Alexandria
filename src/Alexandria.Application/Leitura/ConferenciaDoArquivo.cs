using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>Se o PDF do livro e diferente do que entrou na biblioteca (E7-5).</summary>
public enum ArquivoAlterado
{
    /// <summary>O PDF e o importado (mesmo SHA-256, ou tamanho e data que nao deixam duvida sem ler o arquivo).</summary>
    Nao = 0,

    /// <summary>O SHA-256 do PDF de agora difere do registrado na importacao.</summary>
    Sim = 1,

    /// <summary>Nao deu para saber (arquivo ausente ou ilegivel, mudou durante a leitura). A tela nao mostra nada; o erro de arquivo ausente continua sendo o A-01.</summary>
    NaoConferido = 2,
}

/// <summary>
/// Resultado de <see cref="IConferirArquivoDoLivro"/>.
/// </summary>
/// <param name="Alterado">Sim, Nao ou NaoConferido.</param>
/// <param name="HashAtual">O SHA-256 do arquivo de agora; so e conhecido quando o hash foi calculado (ou lembrado de uma conferencia anterior do mesmo tamanho e data). Nulo em <see cref="ArquivoAlterado.NaoConferido"/> e quando tamanho e data bateram sem hash.</param>
/// <param name="Dispensado">A pessoa ja dispensou o aviso para ESTA versao do arquivo (so pode ser true com <see cref="ArquivoAlterado.Sim"/>).</param>
public sealed record ResultadoDaConferencia(ArquivoAlterado Alterado, HashSha256? HashAtual, bool Dispensado)
{
    public static ResultadoDaConferencia Igual { get; } = new(ArquivoAlterado.Nao, null, false);

    public static ResultadoDaConferencia NaoSeSabe { get; } = new(ArquivoAlterado.NaoConferido, null, false);

    /// <summary>A faixa de aviso deve aparecer: o arquivo mudou e a pessoa ainda nao a dispensou para esta versao.</summary>
    public bool MostrarFaixa => Alterado == ArquivoAlterado.Sim && !Dispensado;
}

/// <summary>
/// Confere, em segundo plano, se o PDF do livro continua o que foi importado (E7-5, DATA-MODEL 2.4 e 3.4). NAO altera o registro do livro,
/// nao aceita o arquivo novo e nao toca <c>highlight.anchor_status</c>: so informa. Quando chamar: DEPOIS de o viewer abrir o documento (a
/// leitura nunca espera por isto); cancele o token ao fechar o livro ou abrir outro.
/// Regra: (1) tamanho e data iguais aos do registro: <see cref="ArquivoAlterado.Nao"/>, sem ler o arquivo; (2) senao, se uma conferencia
/// anterior guardada vale para o mesmo tamanho e data, reaproveita o hash dela; (3) senao calcula o SHA-256 (cancelavel, fora da thread
/// de quem chamou) e o guarda. Hash igual ao registrado: <see cref="ArquivoAlterado.Nao"/> (arquivo trocado por outro de mesmo conteudo nao e alteracao).
/// Falhas esperadas: <c>livro_nao_encontrado</c> e <c>falha_ao_ler</c> (banco). Arquivo ausente ou ilegivel NAO e falha: devolve NaoConferido.
/// Cancelar lanca <see cref="OperationCanceledException"/>.
/// </summary>
public interface IConferirArquivoDoLivro
{
    Task<Resultado<ResultadoDaConferencia>> ExecutarAsync(LivroId livro, CancellationToken ct);
}

/// <summary>
/// Dispensa o aviso de arquivo alterado para UMA versao do arquivo (o SHA-256 que a conferencia devolveu em
/// <see cref="ResultadoDaConferencia.HashAtual"/>): se o arquivo mudar de novo, o hash e outro e a faixa volta. Guarda em
/// <c>avisos\arquivos-alterados.json</c> (sem tocar o banco). Idempotente. Falhas esperadas: <c>livro_nao_encontrado</c>, <c>falha_ao_ler</c>
/// e <c>arquivo_alterado_falha_ao_dispensar</c> (nao foi possivel gravar; nada mudou). Nao passa pela guarda do backup: grava fora de
/// <c>dados\</c>, entao nem o backup nem a troca da restauracao a perdem ou a atrapalham (mesmo padrao do aviso da restauracao).
/// </summary>
public interface IDispensarAvisoDeArquivoAlterado
{
    Task<Resultado> ExecutarAsync(LivroId livro, HashSha256 versaoDoArquivo, CancellationToken ct);
}
