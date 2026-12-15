using Alexandria.Domain;

namespace Alexandria.Application.Backup;

public enum EtapaDaRestauracao
{
    /// <summary>Abre o pacote e confere estrutura e manifesto (como a inspecao), tamanhos declarados e espaco livre. Atual/Total: 0 de 1 e 1 de 1.</summary>
    Inspecionando,

    /// <summary>
    /// Extrai o banco (conferindo o SHA-256), roda as checagens do banco extraido (integridade, chaves, FTS, identidade, inventario x manifesto)
    /// e, se o esquema for mais antigo, migra a COPIA. Atual/Total: 0 de 1 e 1 de 1; os bytes sao os do banco. Vem antes dos PDFs para um banco
    /// ruim falhar antes de copiar a biblioteca inteira.
    /// </summary>
    VerificandoBanco,

    /// <summary>Extrai os PDFs em fluxo conferindo o SHA-256 de cada um: <see cref="ProgressoDaRestauracao.Atual"/> de <see cref="ProgressoDaRestauracao.Total"/> PDFs.</summary>
    Extraindo,

    /// <summary>Confere que cada livro do banco tem o seu PDF na area (ou consta como ausente) e que a area so tem o esperado. 0 de 1 e 1 de 1.</summary>
    Conferindo,
}

/// <summary>Andamento do preparo. Monotonico: a etapa nunca volta; dentro de uma etapa Atual e os bytes nunca diminuem; cada etapa conta os seus bytes a partir de zero.</summary>
public sealed record ProgressoDaRestauracao(EtapaDaRestauracao Etapa, int Atual, int Total, long BytesProcessados, long BytesTotais);

/// <summary>Arquivo da area preparada, relativo a <c>dados\</c> (sempre com '/'), com o tamanho e o SHA-256 do que esta EM DISCO na area (depois de qualquer migracao).</summary>
public sealed record ArquivoPreparado(string CaminhoRelativo, long TamanhoEmBytes, string Sha256);

/// <summary>
/// Area de restauracao pronta e verificada, ainda sem diario e sem troca (E6-4). <see cref="PastaDeDados"/> e o que o E6-4 renomeara para
/// <c>dados\</c>; ela tem so <c>alexandria.db</c> (sem -wal/-shm/-journal) e <c>livros\&lt;id&gt;\&lt;nome&gt;.pdf</c>. Os caminhos absolutos daqui sao para
/// o proprio aplicativo (diario); nunca vao para mensagem de erro ou log de usuario.
/// </summary>
/// <param name="Id">O guid do nome da pasta <c>restauracao-&lt;guid&gt;</c>.</param>
/// <param name="PastaDaArea">Pasta <c>restauracao-&lt;guid&gt;</c> (onde o E6-4 grava o diario).</param>
/// <param name="PastaDeDados">A pasta <c>dados</c> dentro da area, no MESMO volume de <c>dados\</c> atual (renomeacao atomica).</param>
/// <param name="AreaNaRaizDoApp">A area ficou ao lado de <c>dados\</c> na raiz do aplicativo porque <c>temp\</c> esta em outro volume.</param>
/// <param name="Backup">O que a inspecao viu (contagens do backup e atuais, avisos).</param>
/// <param name="VersaoDoEsquemaDoBackup">user_version do banco do pacote.</param>
/// <param name="VersaoDoEsquemaPreparada">user_version do banco na area (a do aplicativo se foi migrado).</param>
/// <param name="Migrado">O banco da area foi migrado de um esquema mais antigo (so na copia).</param>
/// <param name="Contagens">Contagens do banco na area (iguais as do manifesto: a migracao nao perde dado).</param>
/// <param name="Arquivos">O banco e os PDFs da area, com tamanho e SHA-256 em disco; o E6-4 pode conferi-los antes de trocar.</param>
/// <param name="Ausentes">PDFs que o banco conhece e que o backup nao trazia (D3): a Estante mostrara "PDF nao esta na pasta".</param>
/// <param name="BytesExtraidos">Bytes gravados na area (banco e PDFs, antes de qualquer migracao).</param>
/// <param name="PreparadoEm">Instante (UTC) em que o preparo terminou.</param>
public sealed record RestauracaoPreparada(
    Guid Id,
    string PastaDaArea,
    string PastaDeDados,
    bool AreaNaRaizDoApp,
    InfoBackup Backup,
    int VersaoDoEsquemaDoBackup,
    int VersaoDoEsquemaPreparada,
    bool Migrado,
    ContagensDoBackup Contagens,
    IReadOnlyList<ArquivoPreparado> Arquivos,
    IReadOnlyList<string> Ausentes,
    long BytesExtraidos,
    DateTimeOffset PreparadoEm);

/// <summary>
/// Parte 1 da restauracao (ARCHITECTURE 5.5, passo 2): prepara e verifica, numa area separada, tudo o que a restauracao vai instalar, SEM
/// tocar em <c>dados\</c>, em <c>config.json</c> nem no banco aberto. A troca, o diario e a recuperacao sao do E6-4 (<c>IRestaurarBackup</c>).
///
/// Fluxo: revalida o pacote (mesma inspecao), confere o espaco livre no volume de <c>dados\</c>, cria
/// <c>temp\restauracao-&lt;guid&gt;\dados\</c> (ou, se <c>temp\</c> estiver em outro volume, <c>&lt;raiz&gt;\restauracao-&lt;guid&gt;\dados\</c>; nunca em outro
/// volume), extrai em fluxo conferindo o SHA-256 de cada arquivo contra o manifesto, abre o banco extraido (integridade, chaves, FTS,
/// identidade, inventario x manifesto), migra a COPIA se o esquema for mais antigo (e confere que nada se perdeu) e confere que cada livro
/// do banco tem o seu PDF (ou consta como ausente). Recusa pacote em que ha PDF que o banco nao conhece.
///
/// Falhas esperadas: <see cref="Resultado.Falhou"/> com codigo de <c>CodigosDeErro.Restauracao</c> (as de inspecao, mais pacote corrompido,
/// sem espaco, area indisponivel e migracao falhou). Falha ou cancelamento (<see cref="OperationCanceledException"/>) APAGAM a area inteira;
/// so em sucesso ela fica. Areas orfas de execucoes mortas (padrao de nome, sem diario, mais velhas que o limite, sem uso) sao limpas ao iniciar.
/// </summary>
public interface IPrepararRestauracao
{
    Task<Resultado<RestauracaoPreparada>> ExecutarAsync(string arquivoBackup, IProgress<ProgressoDaRestauracao>? progresso, CancellationToken ct);
}
