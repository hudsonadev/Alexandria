using Alexandria.Application.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Application.Backup;

/// <summary>
/// Fachada de backup e restauracao para a interface (E6-5): junta <see cref="ICriarBackup"/>, <see cref="IInspecionarBackup"/>,
/// <see cref="IRestaurarBackup"/>, o <see cref="ICoordenadorDeBackup"/> (uma operacao por vez e bloqueio de gravacoes), o config.json
/// (ultimo backup e pasta lembrada) e o aviso persistente da restauracao. Um unico objeto por aplicativo. Nada aqui abre janela nem
/// reinicia o processo: a interface chama <see cref="IReiniciadorDoApp"/> depois de fechar o leitor.
///
/// Falhas esperadas voltam como <see cref="Resultado.Falhou"/> (codigos <c>backup_*</c>, <c>restauracao_*</c>, <c>backup_ocupado</c>);
/// cancelamento lanca <see cref="OperationCanceledException"/>. O coordenador SEMPRE volta a Ocioso ao fim de backup e de preparo de
/// restauracao, por qualquer caminho (sucesso, falha, cancelamento ou excecao); so uma restauracao agendada o deixa em AguardandoReinicio.
/// </summary>
public interface IServicoDeBackup
{
    EstadoDoBackup Estado { get; }

    /// <summary>Ha backup, preparo de restauracao ou restauracao agendada em andamento (o UNICO estado observavel para a barra e o menu: <c>Estado != Ocioso</c>).</summary>
    bool OperacaoEmAndamento { get; }

    /// <summary>
    /// Texto pt-BR (o que esta acontecendo e o que fica bloqueado) para mostrar ao lado dos botoes desabilitados de importar, remover, editar e restaurar;
    /// nulo quando nao ha operacao. Durante o backup LER, anotar, marcar e destacar continuam livres; so apos agendar a restauracao tudo que grava e bloqueado.
    /// </summary>
    string? MotivoDoBloqueio { get; }

    /// <summary>
    /// Ha uma importacao de livros em andamento (lote rodando, esperando decisao de duplicata ou cancelando). Ela impede iniciar backup e restauracao
    /// (<c>backup_ocupado</c>). Nao dispara <see cref="EstadoMudou"/>: a tela que ja observa a importacao (<c>EstanteViewModel.ImportacaoEmAndamento</c>) usa esta
    /// propriedade so para o gesto de iniciar.
    /// </summary>
    bool ImportacaoEmAndamento { get; }

    /// <summary>
    /// Texto para o menu "Backup e restauracao indisponiveis ate ... terminar" quando fazer backup ou restaurar nao pode comecar agora (backup, preparo,
    /// restauracao agendada ou importacao em andamento); nulo quando pode. Para a barra e o menu durante o backup use tambem <see cref="MotivoDoBloqueio"/>.
    /// </summary>
    string? MotivoDeBackupIndisponivel { get; }

    /// <summary>Aviso de mudanca de estado (o mesmo do coordenador). Dispara em thread de fundo: volte ao Dispatcher.</summary>
    event EventHandler<MudancaDeEstadoDoBackup>? EstadoMudou;

    /// <summary>Pasta onde o ultimo backup foi gravado, SO se ela ainda existe agora (sumiu, ou nunca houve: null; nao e erro, a tela pede outra).</summary>
    string? PastaLembrada { get; }

    /// <summary>O ultimo backup que terminou com sucesso (data UTC, nome, livros, aviso) ou null.</summary>
    UltimoBackup? UltimoBackup { get; }

    /// <summary>A restauracao agendada deste processo (para a tela de reinicio), ou null. Vale so enquanto o estado e AguardandoReinicio.</summary>
    RestauracaoAgendada? RestauracaoAgendadaAtual { get; }

    /// <summary>
    /// Faz o backup na pasta (nome automatico). Em sucesso grava o ultimo backup e a pasta lembrada; cancelamento, falha e excecao nao gravam
    /// nada. Se o config.json nao puder ser gravado, o backup continua sendo sucesso (so o "ultimo backup" fica desatualizado; vai para o log).
    /// </summary>
    Task<Resultado<InfoBackup>> FazerBackupAsync(string pastaDestino, IProgress<ProgressoDaOperacao>? progresso, CancellationToken ct);

    /// <summary>Inspecao rapida de um arquivo de backup (contagens do backup x atuais, avisos). Leitura pura: vale em qualquer estado.</summary>
    Task<Resultado<InfoBackup>> InspecionarAsync(string arquivoBackup, CancellationToken ct);

    /// <summary>
    /// Prepara e AGENDA a restauracao (nada em dados\ muda). Em sucesso o estado vai a AguardandoReinicio e a interface deve guardar o que
    /// precisa, fechar o leitor e chamar <see cref="IReiniciadorDoApp"/>. Recomendacao: fechar o leitor ANTES de pedir (a gravacao da posicao
    /// ainda e aceita enquanto o estado e PreparandoRestauracao; depois do agendamento ela e recusada).
    /// </summary>
    Task<Resultado<RestauracaoAgendada>> RestaurarAsync(string arquivoBackup, IProgress<ProgressoDaOperacao>? progresso, CancellationToken ct);

    /// <summary>
    /// Desiste da restauracao agendada (apaga a area e o diario; dados\ nao e tocado) e volta a Ocioso. Falha de verdade (nao conseguiu
    /// apagar) deixa o estado como esta. Recusado com <c>backup_ocupado</c> enquanto um backup ou o preparo de outra restauracao roda.
    /// </summary>
    Task<Resultado> CancelarRestauracaoAgendadaAsync(Guid id, CancellationToken ct);

    /// <summary>O que a recuperacao fez na partida e a pessoa ainda nao dispensou (ver <see cref="IAvisosDoApp"/>).</summary>
    AvisoDaRestauracao? ObterAvisoDaRestauracao();

    void DispensarAvisoDaRestauracao();

    /// <summary>
    /// Livros do banco atual cujo PDF nao esta em <c>dados\livros</c> (contagem e lista curta de titulos), so leitura. Serve ao aviso da volta
    /// ("Elementos e Odisseia voltaram sem o PDF" + "Ver quais") e nao tem relacao com o backup em andamento.
    /// </summary>
    Task<Resultado<LivrosSemPdf>> ConsultarLivrosSemPdfAsync(CancellationToken ct);
}
