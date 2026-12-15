using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Extracao;

/// <summary>Tempos da fila de reindexacao. <see cref="PausaEntreLivros"/> da a vez ao resto do app entre um livro e o outro.</summary>
public sealed record OpcoesDaReindexacao
{
    public static OpcoesDaReindexacao Padrao { get; } = new();

    /// <summary>Respiro entre dois livros (a extracao ja roda em outro processo; isto so evita monopolizar o disco). Zero = sem pausa.</summary>
    public TimeSpan PausaEntreLivros { get; init; } = TimeSpan.FromMilliseconds(300);

    /// <summary>Espera antes de tentar de novo quando a guarda recusou a escrita mesmo com o coordenador ocioso (so uma corrida rara).</summary>
    public TimeSpan PausaSeRecusado { get; init; } = TimeSpan.FromSeconds(1);
}

/// <summary>
/// Implementacao de <see cref="IReindexarBiblioteca"/> (E5-5). A fila e montada UMA vez, no inicio, a partir da linha do indice de cada livro; cada livro e
/// tentado uma unica vez por chamada, qualquer que seja o resultado (e assim a nova tentativa de um livro que falhou nunca vira laco). A regra de quem entra
/// esta em <see cref="Avaliar"/> (publica e pura, para ser testada sem banco).
/// <para>
/// Quem refaz o indice e <see cref="IExtrairEIndexarLivro"/>, e dele vem a seguranca: o indice bom so e trocado por outro que foi lido ate o fim; extrator
/// que falha mantem o anterior (ARCHITECTURE 4.7); a troca e uma transacao so. Regra ja existente, nao nova: se a nova leitura termina bem mas
/// nao acha texto algum (<c>SemCamadaDeTexto</c>), o resultado e a verdade atual do PDF e SUBSTITUI o indice antigo (que fica vazio); so uma falha do
/// extrator preserva o indice anterior.
/// </para>
/// </summary>
public sealed class ReindexarBiblioteca : IReindexarBiblioteca
{
    private readonly IConsultasDoIndice _consultas;
    private readonly IExtrairEIndexarLivro _indexar;
    private readonly IExtratorDePaginas _extrator;
    private readonly INormalizadorDeTexto _normalizador;
    private readonly ICoordenadorDeBackup _coordenador;
    private readonly TimeProvider _relogio;
    private readonly ILogger<ReindexarBiblioteca> _log;
    private readonly OpcoesDaReindexacao _opcoes;

    public ReindexarBiblioteca(
        IConsultasDoIndice consultas,
        IExtrairEIndexarLivro indexar,
        IExtratorDePaginas extrator,
        INormalizadorDeTexto normalizador,
        ICoordenadorDeBackup coordenador,
        TimeProvider relogio,
        ILogger<ReindexarBiblioteca> log,
        OpcoesDaReindexacao? opcoes = null)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _indexar = indexar ?? throw new ArgumentNullException(nameof(indexar));
        _extrator = extrator ?? throw new ArgumentNullException(nameof(extrator));
        _normalizador = normalizador ?? throw new ArgumentNullException(nameof(normalizador));
        _coordenador = coordenador ?? throw new ArgumentNullException(nameof(coordenador));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _opcoes = opcoes ?? OpcoesDaReindexacao.Padrao;
    }

    /// <summary>
    /// Decide se o livro entra na fila. Nulo = o indice esta em dia. Uma versao IGUAL ou MAIS NOVA que a do app nunca reindexa (um app mais antigo nao
    /// rebaixa o indice feito por um mais novo); versao que nao da para comparar e diferente conta como desatualizada.
    /// </summary>
    public static MotivoDaReindexacao? Avaliar(SituacaoDoIndiceDoLivro livro, string extratorAtual, string versaoDoExtratorAtual, int versaoDoNormalizadorAtual)
    {
        ArgumentNullException.ThrowIfNull(livro);
        switch (livro.Situacao)
        {
            case SituacaoTexto.ExtracaoFalhou:
                return MotivoDaReindexacao.NovaTentativaAposFalha;
            case SituacaoTexto.NaoIndexado:
                return MotivoDaReindexacao.SemIndice;
        }

        if (livro.VersaoDoNormalizador is not { } normalizador || normalizador < versaoDoNormalizadorAtual)
        {
            return MotivoDaReindexacao.NormalizadorDesatualizado;
        }

        if (livro.Extrator is null || livro.VersaoDoExtrator is null
            || !string.Equals(livro.Extrator, extratorAtual, StringComparison.OrdinalIgnoreCase)
            || ExtratorMaisAntigo(livro.VersaoDoExtrator, versaoDoExtratorAtual))
        {
            return MotivoDaReindexacao.ExtratorDesatualizado;
        }

        return null;
    }

    public async Task<ResumoDaReindexacao> ExecutarAsync(IProgress<ProgressoDaReindexacao>? progresso, CancellationToken ct)
    {
        var contagem = new Contagem();
        try
        {
            Relatar(progresso, FaseDaReindexacao.Procurando, 0, 0, null);
            var fila = await MontarFilaAsync(ct).ConfigureAwait(false);
            if (fila is null)
            {
                return ResumoDaReindexacao.Vazio with { ComErro = 1 };
            }

            contagem.TotalNaFila = fila.Count;
            _log.LogInformation("Reindexacao: {Livros} livro(s) na fila.", fila.Count);
            for (var i = 0; i < fila.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (i > 0 && _opcoes.PausaEntreLivros > TimeSpan.Zero)
                {
                    await Task.Delay(_opcoes.PausaEntreLivros, _relogio, ct).ConfigureAwait(false);
                }

                await ReindexarUmAsync(fila[i].Id, fila[i].Motivo, contagem, i, progresso, ct).ConfigureAwait(false);
            }

            _log.LogInformation(
                "Reindexacao concluida: {Reindexados} reindexado(s), {Falhas} falha(s) de extracao ({Mantidos} com indice anterior mantido), {Pulados} pulado(s), {ComErro} com erro.",
                contagem.Reindexados, contagem.Falhas, contagem.IndicesMantidos, contagem.Pulados, contagem.ComErro);
            Relatar(progresso, FaseDaReindexacao.Concluida, contagem.TotalNaFila, contagem.TotalNaFila, null);
            return contagem.Resumo(cancelada: false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _log.LogInformation("Reindexacao cancelada depois de {Feitos} de {Total} livro(s).", contagem.Feitos, contagem.TotalNaFila);
            Relatar(progresso, FaseDaReindexacao.Cancelada, contagem.TotalNaFila, contagem.Feitos, null);
            return contagem.Resumo(cancelada: true);
        }
    }

    private async Task<List<(LivroId Id, MotivoDaReindexacao Motivo)>?> MontarFilaAsync(CancellationToken ct)
    {
        IReadOnlyList<SituacaoDoIndiceDoLivro> situacoes;
        try
        {
            situacoes = await _consultas.ListarSituacoesAsync(ct).ConfigureAwait(false);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Reindexacao: o banco recusou a leitura da fila; nada foi reindexado nesta abertura.");
            return null;
        }

        var (extrator, versaoDoExtrator) = ExtrairTextoDoPdf.DividirIdentificador(_extrator.Identificador);
        var normalizador = _normalizador.VersaoDoNormalizador;
        var fila = new List<(LivroId, MotivoDaReindexacao)>();
        foreach (var livro in situacoes)
        {
            if (Avaliar(livro, extrator, versaoDoExtrator, normalizador) is { } motivo)
            {
                fila.Add((livro.Id, motivo));
            }
        }

        return fila;
    }

    private async Task ReindexarUmAsync(
        LivroId id, MotivoDaReindexacao motivo, Contagem contagem, int posicao, IProgress<ProgressoDaReindexacao>? progresso, CancellationToken ct)
    {
        try
        {
            while (true)
            {
                await EsperarAteOciosoAsync(contagem, posicao, progresso, ct).ConfigureAwait(false);
                Relatar(progresso, FaseDaReindexacao.Reindexando, contagem.TotalNaFila, posicao, id);
                var andamento = new AndamentoDoLivro(progresso, contagem.TotalNaFila, posicao, id);
                var resultado = await _indexar.ExecutarAsync(id, andamento, ct).ConfigureAwait(false);
                if (resultado.Falhou && resultado.Erro.Codigo == CodigosDeErro.Backup.OperacaoBloqueada)
                {
                    // Um backup comecou entre a espera e a guarda: nada foi tentado; volta a esperar (nao e falha e nao gasta a tentativa do livro).
                    await Task.Delay(_opcoes.PausaSeRecusado, _relogio, ct).ConfigureAwait(false);
                    continue;
                }

                Contabilizar(id, motivo, resultado, contagem);
                break;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException)
        {
            // Um livro ruim nunca derruba a fila nem o app: o indice anterior fica como esta e o proximo livro segue.
            _log.LogWarning(e, "Reindexacao: erro inesperado no livro {LivroId}; o indice anterior foi mantido.", id);
            contagem.ComErro++;
        }

        contagem.Feitos++;
    }

    private void Contabilizar(LivroId id, MotivoDaReindexacao motivo, Resultado<ResultadoDaIndexacao> resultado, Contagem contagem)
    {
        if (resultado.Sucesso)
        {
            var feito = resultado.Valor;
            if (feito.Situacao == SituacaoTexto.ExtracaoFalhou)
            {
                contagem.Falhas++;
                if (feito.IndiceAnteriorMantido)
                {
                    contagem.IndicesMantidos++;
                }

                _log.LogWarning(
                    "Reindexacao: a extracao do livro {LivroId} falhou de novo ({Motivo}); {Destino}.", id, motivo,
                    feito.IndiceAnteriorMantido ? "o indice anterior foi mantido" : "a causa ficou registrada no livro");
                return;
            }

            contagem.Reindexados++;
            _log.LogInformation("Reindexacao: livro {LivroId} refeito ({Motivo}, situacao {Situacao}).", id, motivo, feito.Situacao);
            return;
        }

        var codigo = resultado.Erro.Codigo;
        if (codigo == CodigosDeErro.Armazenamento.ArquivoAusente
            || codigo == CodigosDeErro.Armazenamento.CaminhoInvalido
            || codigo == CodigosDeErro.Catalogo.LivroNaoEncontrado)
        {
            // PDF ausente ou sem acesso (ou livro removido no meio) nao e falha de extracao: pula e registra, sem mexer no indice nem no estado.
            contagem.Pulados++;
            _log.LogWarning("Reindexacao: livro {LivroId} pulado ({Codigo}); o indice e o estado ficaram como estavam.", id, codigo.Valor);
            return;
        }

        contagem.ComErro++;
        _log.LogWarning("Reindexacao: o livro {LivroId} nao foi reindexado ({Codigo}); o indice anterior foi mantido.", id, codigo.Valor);
    }

    /// <summary>Espera, sem polling, o coordenador voltar a ocioso (backup, preparo ou restauracao agendada). Uma restauracao agendada so acaba com a reinicializacao.</summary>
    private async Task EsperarAteOciosoAsync(Contagem contagem, int posicao, IProgress<ProgressoDaReindexacao>? progresso, CancellationToken ct)
    {
        if (_coordenador.Estado == EstadoDoBackup.Ocioso)
        {
            return;
        }

        var ocioso = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void AoMudar(object? origem, MudancaDeEstadoDoBackup mudanca)
        {
            if (mudanca.Atual == EstadoDoBackup.Ocioso)
            {
                ocioso.TrySetResult();
            }
        }

        _coordenador.EstadoMudou += AoMudar;
        try
        {
            if (_coordenador.Estado == EstadoDoBackup.Ocioso)
            {
                return; // voltou entre a primeira leitura e a assinatura
            }

            Relatar(progresso, FaseDaReindexacao.EsperandoOBackup, contagem.TotalNaFila, posicao, null);
            _log.LogInformation("Reindexacao: adiada, ha backup ou restauracao em andamento.");
            await ocioso.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _coordenador.EstadoMudou -= AoMudar;
        }
    }

    private static bool ExtratorMaisAntigo(string versaoDoIndice, string versaoAtual)
    {
        if (Version.TryParse(versaoDoIndice, out var feita) && Version.TryParse(versaoAtual, out var atual))
        {
            return feita < atual;
        }

        return !string.Equals(versaoDoIndice, versaoAtual, StringComparison.Ordinal);
    }

    private static void Relatar(IProgress<ProgressoDaReindexacao>? progresso, FaseDaReindexacao fase, int total, int feitos, LivroId? livro) =>
        progresso?.Report(new ProgressoDaReindexacao(fase, total, feitos, livro, 0, 0));

    /// <summary>Repassa o andamento por pagina do livro em curso para quem observa a fila.</summary>
    private sealed class AndamentoDoLivro(IProgress<ProgressoDaReindexacao>? destino, int total, int feitos, LivroId livro)
        : IProgress<ProgressoExtracao>
    {
        public void Report(ProgressoExtracao valor) =>
            destino?.Report(new ProgressoDaReindexacao(FaseDaReindexacao.Reindexando, total, feitos, livro, valor.PaginasProcessadas, valor.TotalDePaginas));
    }

    private sealed class Contagem
    {
        public int TotalNaFila { get; set; }
        public int Feitos { get; set; }
        public int Reindexados { get; set; }
        public int Falhas { get; set; }
        public int IndicesMantidos { get; set; }
        public int Pulados { get; set; }
        public int ComErro { get; set; }

        public ResumoDaReindexacao Resumo(bool cancelada) => new(TotalNaFila, Reindexados, Falhas, IndicesMantidos, Pulados, ComErro, cancelada);
    }
}
