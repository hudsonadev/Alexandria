using Alexandria.Application.Catalogo;
using Alexandria.Application.Configuracao;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Backup;

public sealed class ServicoDeBackup : IServicoDeBackup
{
    private readonly ICriarBackup _criar;
    private readonly IInspecionarBackup _inspecionar;
    private readonly IRestaurarBackup _restaurar;
    private readonly ICoordenadorDeBackup _coordenador;
    private readonly IConfiguracaoLocal _configuracao;
    private readonly IAvisosDoApp _avisos;
    private readonly IImportarLivros? _importacao;
    private readonly IVerificadorDePdfs? _pdfs;
    private readonly ILogger _log;
    private readonly object _trava = new();
    private RestauracaoAgendada? _agendada;

    public ServicoDeBackup(
        ICriarBackup criar,
        IInspecionarBackup inspecionar,
        IRestaurarBackup restaurar,
        ICoordenadorDeBackup coordenador,
        IConfiguracaoLocal configuracao,
        IAvisosDoApp avisos,
        ILogger<ServicoDeBackup>? log = null,
        IImportarLivros? importacao = null,
        IVerificadorDePdfs? pdfs = null)
    {
        _criar = criar ?? throw new ArgumentNullException(nameof(criar));
        _inspecionar = inspecionar ?? throw new ArgumentNullException(nameof(inspecionar));
        _restaurar = restaurar ?? throw new ArgumentNullException(nameof(restaurar));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
        _configuracao = configuracao ?? throw new ArgumentNullException(nameof(configuracao));
        _avisos = avisos ?? throw new ArgumentNullException(nameof(avisos));
        _log = log ?? NullLogger<ServicoDeBackup>.Instance;
        _importacao = importacao;
        _pdfs = pdfs;
    }

    public EstadoDoBackup Estado => _coordenador.Estado;

    public bool OperacaoEmAndamento => _coordenador.Estado != EstadoDoBackup.Ocioso;

    public string? MotivoDoBloqueio => _coordenador.RecusarEscrita(TipoDeEscrita.Estrutural)?.Mensagem;

    public bool ImportacaoEmAndamento =>
        _importacao?.Estado is EstadoDoLote.EmAndamento or EstadoDoLote.AguardandoDecisao or EstadoDoLote.Cancelando;

    public string? MotivoDeBackupIndisponivel => _coordenador.Estado switch
    {
        EstadoDoBackup.FazendoBackup => "Backup e restauracao indisponiveis ate o backup terminar.",
        EstadoDoBackup.PreparandoRestauracao => "Backup e restauracao indisponiveis ate a preparacao da restauracao terminar.",
        EstadoDoBackup.AguardandoReinicio => "Backup e restauracao indisponiveis: a restauracao esta agendada e espera o ALEXANDRIA reiniciar.",
        _ => ImportacaoEmAndamento ? "Backup e restauracao indisponiveis ate a importacao terminar." : null,
    };

    public event EventHandler<MudancaDeEstadoDoBackup>? EstadoMudou
    {
        add => _coordenador.EstadoMudou += value;
        remove => _coordenador.EstadoMudou -= value;
    }

    public string? PastaLembrada
    {
        get
        {
            var pasta = LerConfiguracao().PastaDeBackup;
            return pasta is not null && PastaExiste(pasta) ? pasta : null;
        }
    }

    public UltimoBackup? UltimoBackup
    {
        get
        {
            var c = LerConfiguracao();
            return c.UltimoBackupEm is { } em && !string.IsNullOrWhiteSpace(c.UltimoBackupNome)
                ? new UltimoBackup(em.ToUniversalTime(), c.UltimoBackupNome, c.UltimoBackupLivros ?? 0, c.UltimoBackupComAviso)
                : null;
        }
    }

    public RestauracaoAgendada? RestauracaoAgendadaAtual
    {
        get
        {
            lock (_trava)
            {
                return _coordenador.Estado == EstadoDoBackup.AguardandoReinicio ? _agendada : null;
            }
        }
    }

    public async Task<Resultado<InfoBackup>> FazerBackupAsync(string pastaDestino, IProgress<ProgressoDaOperacao>? progresso, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaDestino);
        if (ImportacaoEmAndamento)
        {
            return Resultado<InfoBackup>.Falha(ImportacaoEmAndamentoErro("o backup"));
        }

        var inicio = _coordenador.Iniciar(TipoDeOperacaoDeBackup.Backup);
        if (inicio.Falhou)
        {
            return Resultado<InfoBackup>.Falha(inicio.Erro);
        }

        using var operacao = inicio.Valor; // sem Concluir/Cancelar o Dispose libera: o coordenador nunca fica preso
        try
        {
            var resultado = await _criar.ExecutarAsync(pastaDestino, Adaptar<ProgressoBackup>(progresso, ProgressoDaOperacao.De), ct).ConfigureAwait(false);
            if (resultado.Falhou)
            {
                operacao.Falhar();
                return resultado;
            }

            GuardarUltimoBackup(resultado.Valor);
            operacao.Concluir();
            return resultado;
        }
        catch (OperationCanceledException)
        {
            operacao.Cancelar();
            throw;
        }
    }

    public Task<Resultado<InfoBackup>> InspecionarAsync(string arquivoBackup, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(arquivoBackup);
        return _inspecionar.ExecutarAsync(arquivoBackup, ct);
    }

    public async Task<Resultado<RestauracaoAgendada>> RestaurarAsync(
        string arquivoBackup, IProgress<ProgressoDaOperacao>? progresso, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(arquivoBackup);
        if (ImportacaoEmAndamento)
        {
            return Resultado<RestauracaoAgendada>.Falha(ImportacaoEmAndamentoErro("a restauracao"));
        }

        var inicio = _coordenador.Iniciar(TipoDeOperacaoDeBackup.Restauracao);
        if (inicio.Falhou)
        {
            return Resultado<RestauracaoAgendada>.Falha(inicio.Erro);
        }

        using var operacao = inicio.Valor;
        try
        {
            var resultado = await _restaurar.ExecutarAsync(arquivoBackup, Adaptar<ProgressoDaRestauracao>(progresso, ProgressoDaOperacao.De), ct).ConfigureAwait(false);
            if (resultado.Falhou)
            {
                operacao.Falhar();
                return resultado;
            }

            lock (_trava)
            {
                _agendada = resultado.Valor;
            }

            // Depois do diario gravado a restauracao existe, mesmo que o token tenha chegado no meio tempo: o estado reflete isso.
            operacao.ConcluirAguardandoReinicio(resultado.Valor.Id);
            return resultado;
        }
        catch (OperationCanceledException)
        {
            operacao.Cancelar();
            throw;
        }
    }

    public async Task<Resultado> CancelarRestauracaoAgendadaAsync(Guid id, CancellationToken ct)
    {
        if (_coordenador.Estado is EstadoDoBackup.FazendoBackup or EstadoDoBackup.PreparandoRestauracao)
        {
            return Resultado.Falha(new Erro(
                CodigosDeErro.Backup.Ocupado,
                "Um backup ou o preparo de uma restauracao esta em andamento. Espere ele terminar ou cancele-o antes de desistir da restauracao agendada."));
        }

        var cancelada = await _restaurar.CancelarAgendadaAsync(id, ct).ConfigureAwait(false);
        if (cancelada.Falhou)
        {
            return cancelada;
        }

        if (_coordenador.DesistirDaRestauracaoAgendada(id))
        {
            lock (_trava)
            {
                _agendada = null;
            }
        }

        return cancelada;
    }

    public AvisoDaRestauracao? ObterAvisoDaRestauracao() => _avisos.ObterAvisoDaRestauracao();

    public void DispensarAvisoDaRestauracao() => _avisos.DispensarAvisoDaRestauracao();

    public Task<Resultado<LivrosSemPdf>> ConsultarLivrosSemPdfAsync(CancellationToken ct) =>
        _pdfs is null ? Task.FromResult(Resultado<LivrosSemPdf>.Ok(LivrosSemPdf.Nenhum)) : _pdfs.ListarAusentesAsync(ct);

    private static Erro ImportacaoEmAndamentoErro(string oQue) => new(
        CodigosDeErro.Backup.Ocupado,
        $"Uma importacao de livros esta em andamento. Espere ela terminar para iniciar {oQue}; nada foi iniciado.");

    private ConfiguracaoLocal LerConfiguracao()
    {
        try
        {
            return _configuracao.Ler();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(e, "Backup: nao foi possivel ler o config.json; usando o padrao.");
            return ConfiguracaoLocal.Padrao;
        }
    }

    private void GuardarUltimoBackup(InfoBackup info)
    {
        try
        {
            var pasta = Path.GetDirectoryName(info.CaminhoDoArquivo);
            _configuracao.Atualizar(c => c with
            {
                UltimoBackupEm = info.CriadoEm.ToUniversalTime(),
                UltimoBackupNome = info.NomeDoArquivo,
                UltimoBackupLivros = info.Contagens.Livros,
                UltimoBackupComAviso = info.TemAviso,
                PastaDeBackup = string.IsNullOrWhiteSpace(pasta) ? c.PastaDeBackup : pasta,
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // O backup existe e foi verificado: nao o transforma em falha por causa do config.json.
            _log.LogWarning(e, "Backup concluido, mas o 'ultimo backup' nao pode ser gravado no config.json.");
        }
    }

    private static bool PastaExiste(string pasta)
    {
        try
        {
            return Path.IsPathFullyQualified(pasta) && Directory.Exists(pasta);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static IProgress<TOrigem>? Adaptar<TOrigem>(IProgress<ProgressoDaOperacao>? destino, Func<TOrigem, ProgressoDaOperacao> converter) =>
        destino is null ? null : new Conversor<TOrigem>(destino, converter);

    /// <summary>Repassa na hora, na thread de quem reportou: a ordem dos fatos e a que a Infrastructure produziu.</summary>
    private sealed class Conversor<TOrigem>(IProgress<ProgressoDaOperacao> destino, Func<TOrigem, ProgressoDaOperacao> converter) : IProgress<TOrigem>
    {
        public void Report(TOrigem valor) => destino.Report(converter(valor));
    }
}
