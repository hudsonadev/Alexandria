using Alexandria.Domain;

namespace Alexandria.Application.Backup;

/// <summary>
/// Uma operacao longa em andamento, devolvida por <see cref="ICoordenadorDeBackup.Iniciar"/>. Quem a recebe e DONO de terminar: chame
/// <see cref="Concluir"/>, <see cref="Cancelar"/>, <see cref="Falhar"/> ou <see cref="ConcluirAguardandoReinicio"/>; se nada for chamado, o
/// <see cref="IDisposable.Dispose"/> conta como <see cref="Falhar"/>, entao o coordenador nunca fica preso. Terminar duas vezes (ou Dispose
/// depois de terminar) e inofensivo. Uma operacao antiga nunca solta uma operacao nova.
/// </summary>
public interface IOperacaoDeBackup : IDisposable
{
    TipoDeOperacaoDeBackup Tipo { get; }

    /// <summary>Terminou bem: o coordenador volta a <see cref="EstadoDoBackup.Ocioso"/>.</summary>
    void Concluir();

    /// <summary>A pessoa cancelou: volta a <see cref="EstadoDoBackup.Ocioso"/>.</summary>
    void Cancelar();

    /// <summary>Terminou com erro: volta a <see cref="EstadoDoBackup.Ocioso"/>.</summary>
    void Falhar();

    /// <summary>So para restauracao: a restauracao ficou agendada (<see cref="EstadoDoBackup.AguardandoReinicio"/>).</summary>
    void ConcluirAguardandoReinicio(Guid idDaRestauracao);
}

/// <summary>
/// Coordena a operacao longa da biblioteca (backup ou restauracao): exclusao mutua e BLOQUEIO de gravacoes (E6-5). Um unico objeto por
/// aplicativo (singleton). Seguro para varias threads. O evento dispara na thread de quem mudou o estado, fora da trava: a interface
/// WPF deve voltar para o Dispatcher.
/// </summary>
public interface ICoordenadorDeBackup
{
    EstadoDoBackup Estado { get; }

    /// <summary>Guid da restauracao agendada enquanto o estado e <see cref="EstadoDoBackup.AguardandoReinicio"/>; senao null.</summary>
    Guid? RestauracaoAgendada { get; }

    event EventHandler<MudancaDeEstadoDoBackup>? EstadoMudou;

    /// <summary>
    /// Comeca uma operacao: so se estiver <see cref="EstadoDoBackup.Ocioso"/>. Senao devolve falha <c>backup_ocupado</c> (mensagem diz o que
    /// esta em andamento) e NADA muda.
    /// </summary>
    Resultado<IOperacaoDeBackup> Iniciar(TipoDeOperacaoDeBackup tipo);

    /// <summary>
    /// Pergunta se uma gravacao pode acontecer agora. Null = pode. Senao, o erro tipado <c>operacao_bloqueada_pelo_backup</c> com a mensagem
    /// do estado atual (o que esta em andamento e o que fazer). <see cref="TipoDeEscrita.Estrutural"/> e recusada em qualquer estado que nao
    /// seja Ocioso; <see cref="TipoDeEscrita.Conteudo"/> so em <see cref="EstadoDoBackup.AguardandoReinicio"/>.
    /// </summary>
    Erro? RecusarEscrita(TipoDeEscrita tipo);

    /// <summary>
    /// A restauracao agendada foi desfeita (diario apagado): <see cref="EstadoDoBackup.AguardandoReinicio"/> volta a Ocioso. So age se o estado
    /// e esse E o guid confere; senao nao muda nada e devolve false.
    /// </summary>
    bool DesistirDaRestauracaoAgendada(Guid idDaRestauracao);
}
