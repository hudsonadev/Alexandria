using Alexandria.Application.Erros;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Backup;

/// <summary>
/// Implementacao de <see cref="ICoordenadorDeBackup"/>: uma trava curta protege o estado; nada de E/S nem de codigo alheio dentro dela
/// (o evento e disparado depois de soltar). Cada operacao tem uma geracao: so a operacao corrente consegue terminar a operacao corrente.
/// </summary>
public sealed class CoordenadorDeBackup : ICoordenadorDeBackup
{
    private readonly object _trava = new();
    private readonly ILogger _log;
    private EstadoDoBackup _estado = EstadoDoBackup.Ocioso;
    private Guid? _agendada;
    private long _geracao;

    public CoordenadorDeBackup(ILogger<CoordenadorDeBackup>? log = null)
    {
        _log = log ?? NullLogger<CoordenadorDeBackup>.Instance;
    }

    public EstadoDoBackup Estado
    {
        get
        {
            lock (_trava)
            {
                return _estado;
            }
        }
    }

    public Guid? RestauracaoAgendada
    {
        get
        {
            lock (_trava)
            {
                return _agendada;
            }
        }
    }

    public event EventHandler<MudancaDeEstadoDoBackup>? EstadoMudou;

    public Resultado<IOperacaoDeBackup> Iniciar(TipoDeOperacaoDeBackup tipo)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new ArgumentOutOfRangeException(nameof(tipo), tipo, null);
        }

        MudancaDeEstadoDoBackup mudanca;
        Operacao operacao;
        lock (_trava)
        {
            if (_estado != EstadoDoBackup.Ocioso)
            {
                return Resultado<IOperacaoDeBackup>.Falha(new Erro(CodigosDeErro.Backup.Ocupado, MensagemDeOcupado(_estado)));
            }

            var anterior = _estado;
            _estado = tipo == TipoDeOperacaoDeBackup.Backup ? EstadoDoBackup.FazendoBackup : EstadoDoBackup.PreparandoRestauracao;
            operacao = new Operacao(this, tipo, ++_geracao);
            mudanca = new MudancaDeEstadoDoBackup(anterior, _estado, MotivoDaMudancaDeEstado.Iniciada, null);
        }

        Notificar(mudanca);
        return Resultado<IOperacaoDeBackup>.Ok(operacao);
    }

    public Erro? RecusarEscrita(TipoDeEscrita tipo)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new ArgumentOutOfRangeException(nameof(tipo), tipo, null);
        }

        EstadoDoBackup estado;
        lock (_trava)
        {
            estado = _estado;
        }

        var recusa = estado switch
        {
            EstadoDoBackup.Ocioso => false,
            EstadoDoBackup.AguardandoReinicio => true,
            _ => tipo == TipoDeEscrita.Estrutural,
        };
        return recusa ? new Erro(CodigosDeErro.Backup.OperacaoBloqueada, MensagemDeBloqueio(estado)) : null;
    }

    public bool DesistirDaRestauracaoAgendada(Guid idDaRestauracao)
    {
        MudancaDeEstadoDoBackup mudanca;
        lock (_trava)
        {
            if (_estado != EstadoDoBackup.AguardandoReinicio || _agendada != idDaRestauracao)
            {
                return false;
            }

            _estado = EstadoDoBackup.Ocioso;
            _agendada = null;
            _geracao++;
            mudanca = new MudancaDeEstadoDoBackup(EstadoDoBackup.AguardandoReinicio, EstadoDoBackup.Ocioso, MotivoDaMudancaDeEstado.RestauracaoDesistida, null);
        }

        Notificar(mudanca);
        return true;
    }

    private void Terminar(long geracao, MotivoDaMudancaDeEstado motivo, Guid? restauracaoAgendada)
    {
        MudancaDeEstadoDoBackup mudanca;
        lock (_trava)
        {
            if (geracao != _geracao || _estado is EstadoDoBackup.Ocioso or EstadoDoBackup.AguardandoReinicio)
            {
                return; // operacao antiga ou ja terminada: nunca solta a operacao nova
            }

            var anterior = _estado;
            _geracao++;
            if (motivo == MotivoDaMudancaDeEstado.RestauracaoAgendada)
            {
                _estado = EstadoDoBackup.AguardandoReinicio;
                _agendada = restauracaoAgendada;
            }
            else
            {
                _estado = EstadoDoBackup.Ocioso;
                _agendada = null;
            }

            mudanca = new MudancaDeEstadoDoBackup(anterior, _estado, motivo, _agendada);
        }

        Notificar(mudanca);
    }

    private void Notificar(MudancaDeEstadoDoBackup mudanca)
    {
        _log.LogInformation("Backup: {Anterior} para {Atual} ({Motivo})", mudanca.Anterior, mudanca.Atual, mudanca.Motivo);
        var tratadores = EstadoMudou;
        if (tratadores is null)
        {
            return;
        }

        foreach (var tratador in tratadores.GetInvocationList().Cast<EventHandler<MudancaDeEstadoDoBackup>>())
        {
            try
            {
                tratador(this, mudanca);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // Defeito num ouvinte nao pode deixar o estado preso nem impedir os outros ouvintes.
                _log.LogError(e, "Backup: um ouvinte do evento de estado falhou.");
            }
        }
    }

    private static string MensagemDeOcupado(EstadoDoBackup estado) => estado switch
    {
        EstadoDoBackup.FazendoBackup =>
            "Ja ha um backup em andamento. Espere ele terminar para iniciar outra operacao; nada foi iniciado.",
        EstadoDoBackup.PreparandoRestauracao =>
            "Uma restauracao esta sendo preparada. Espere ela terminar para iniciar outra operacao; nada foi iniciado.",
        _ =>
            "Ha uma restauracao agendada esperando o ALEXANDRIA reiniciar. Reinicie o aplicativo ou desista da restauracao antes de iniciar outra operacao; nada foi iniciado.",
    };

    private static string MensagemDeBloqueio(EstadoDoBackup estado) => estado switch
    {
        EstadoDoBackup.FazendoBackup =>
            "O ALEXANDRIA esta fazendo um backup da biblioteca. Para o backup ficar completo, esta alteracao foi recusada e nada foi gravado; tente de novo quando o backup terminar.",
        EstadoDoBackup.PreparandoRestauracao =>
            "O ALEXANDRIA esta preparando a restauracao de um backup. Esta alteracao foi recusada e nada foi gravado; tente de novo quando a preparacao terminar.",
        _ =>
            "Uma restauracao de backup esta agendada e vai substituir a biblioteca quando o ALEXANDRIA reiniciar. Esta alteracao foi recusada porque seria perdida e nada foi gravado; reinicie o aplicativo ou desista da restauracao.",
    };

    private sealed class Operacao : IOperacaoDeBackup
    {
        private readonly CoordenadorDeBackup _dono;
        private readonly long _geracao;
        private int _terminada;

        public Operacao(CoordenadorDeBackup dono, TipoDeOperacaoDeBackup tipo, long geracao)
        {
            _dono = dono;
            Tipo = tipo;
            _geracao = geracao;
        }

        public TipoDeOperacaoDeBackup Tipo { get; }

        public void Concluir() => Terminar(MotivoDaMudancaDeEstado.Concluida, null);

        public void Cancelar() => Terminar(MotivoDaMudancaDeEstado.Cancelada, null);

        public void Falhar() => Terminar(MotivoDaMudancaDeEstado.Falhou, null);

        public void ConcluirAguardandoReinicio(Guid idDaRestauracao)
        {
            if (Tipo != TipoDeOperacaoDeBackup.Restauracao)
            {
                throw new InvalidOperationException("So uma restauracao pode ficar aguardando o reinicio.");
            }

            if (idDaRestauracao == Guid.Empty)
            {
                throw new ArgumentException("O id da restauracao agendada e obrigatorio.", nameof(idDaRestauracao));
            }

            Terminar(MotivoDaMudancaDeEstado.RestauracaoAgendada, idDaRestauracao);
        }

        public void Dispose() => Terminar(MotivoDaMudancaDeEstado.Falhou, null);

        private void Terminar(MotivoDaMudancaDeEstado motivo, Guid? restauracao)
        {
            if (Interlocked.Exchange(ref _terminada, 1) == 0)
            {
                _dono.Terminar(_geracao, motivo, restauracao);
            }
        }
    }
}
