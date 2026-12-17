using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Alexandria.Application.Capas;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Extracao.Protocolo;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Extracao;

/// <summary>
/// Cliente do <c>Alexandria.Extractor</c> (ARCHITECTURE 2.4 e 4.3): um processo por chamada, dentro de um Job Object
/// (morre com o app, limite de memoria), protocolo NDJSON, prazo e cancelamento por <c>Kill</c> do job.
/// Nada que o extrator faca derruba o app: queda, travamento, saida fora do protocolo e falha ao iniciar viram
/// <see cref="Resultado"/> de falha com codigo de <see cref="CodigosDeErro.Extracao"/>. As mensagens nunca levam caminho.
/// <para>
/// Duas conversas: <c>inspecionar</c> (<see cref="IExtratorTexto"/>; <see cref="OpcoesDoExtrator.TempoLimite"/> e o prazo da chamada inteira) e
/// <c>extrair</c> (<see cref="IExtratorDePaginas"/>; <see cref="OpcoesDoExtrator.TempoLimite"/> e o prazo SEM mensagem nova, renovado a cada pagina que
/// chega, e <see cref="OpcoesDoExtrator.TempoTotalDaExtracao"/> limita a chamada inteira). Em ambas, quem decide se a conversa foi legitima e este cliente:
/// ordem das mensagens, numeros de pagina, contagem final e codigo de saida sao conferidos, nunca presumidos.
/// </para>
/// </summary>
public sealed partial class ExtratorEmProcessoSeparado : IExtratorTexto, IExtratorDePaginas, IRenderizadorDePagina
{
    private static readonly TimeSpan EsperaPelaSaida = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan GracaDaLeituraAposSaida = TimeSpan.FromMilliseconds(500);

    private readonly OpcoesDoExtrator _opcoes;

    public ExtratorEmProcessoSeparado(OpcoesDoExtrator opcoes) => _opcoes = opcoes;

    public string Identificador => MotoresDeExtracao.Pdfium;

    public Task<Resultado<InspecaoPdf>> InspecionarAsync(string caminhoPdf, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoPdf);
        ct.ThrowIfCancellationRequested();

        var comando = new ComandoDoExtrator(ProtocoloDoExtrator.Versao, ProtocoloDoExtrator.Comandos.Inspecionar, caminhoPdf);
        return ConversarAsync(
            comando,
            new ConversaDeInspecao(),
            ProtocoloDoExtrator.LimiteDeLinhaEmBytes,
            renovarPrazoACadaMensagem: false,
            tempoTotal: null,
            ct);
    }

    public Task<Resultado<ResumoDaExtracao>> ExtrairAsync(
        string caminhoPdf,
        OpcoesDeExtracao opcoes,
        Func<PaginaExtraida, CancellationToken, ValueTask> aoReceberPagina,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoPdf);
        ArgumentNullException.ThrowIfNull(opcoes);
        ArgumentNullException.ThrowIfNull(aoReceberPagina);
        ArgumentOutOfRangeException.ThrowIfLessThan(opcoes.PrimeiraPagina, 1);
        ct.ThrowIfCancellationRequested();

        var ignorar = opcoes.PaginasAIgnorar ?? new HashSet<int>();
        if (ignorar.Count > ProtocoloDoExtrator.LimiteDePaginasAIgnorar || ignorar.Any(p => p < 1))
        {
            throw new ArgumentException("As paginas a ignorar devem ser positivas e no maximo " + ProtocoloDoExtrator.LimiteDePaginasAIgnorar + ".", nameof(opcoes));
        }

        var comando = new ComandoDoExtrator(
            ProtocoloDoExtrator.Versao,
            ProtocoloDoExtrator.Comandos.Extrair,
            caminhoPdf,
            opcoes.PrimeiraPagina == 1 ? null : opcoes.PrimeiraPagina,
            ignorar.Count == 0 ? null : [.. ignorar.Order()]);
        return ConversarAsync(
            comando,
            new ConversaDeExtracao(opcoes.PrimeiraPagina, ignorar, aoReceberPagina),
            ProtocoloDoExtrator.LimiteDeLinhaDaPaginaEmBytes,
            renovarPrazoACadaMensagem: true,
            tempoTotal: _opcoes.TempoTotalDaExtracao,
            ct);
    }

    private async Task<Resultado<T>> ConversarAsync<T>(
        ComandoDoExtrator comando,
        IConversa<T> conversa,
        int limiteDeLinhaEmBytes,
        bool renovarPrazoACadaMensagem,
        TimeSpan? tempoTotal,
        CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(_opcoes.CaminhoDoExecutavel))
        {
            return Falha<T>(CodigosDeErro.Extracao.ExtratorIndisponivel, "O extrator de PDF nao foi encontrado.");
        }

        JobObjectDoWindows job;
        try
        {
            job = JobObjectDoWindows.Criar(_opcoes.LimiteDeMemoriaBytes);
        }
        catch (Win32Exception)
        {
            return Falha<T>(CodigosDeErro.Extracao.ExtratorIndisponivel, "O Windows nao criou o isolamento do extrator.");
        }

        using (job)
        {
            Process processo;
            try
            {
                processo = Iniciar();
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                return Falha<T>(CodigosDeErro.Extracao.ExtratorIndisponivel, "O extrator de PDF nao iniciou.");
            }

            using (processo)
            {
                try
                {
                    // O extrator espera o comando em stdin, que so e enviado depois da atribuicao: nao ha janela em que
                    // ele rode fora do job.
                    job.Atribuir(processo);
                }
                catch (Win32Exception)
                {
                    Matar(processo);
                    return Falha<T>(CodigosDeErro.Extracao.ExtratorIndisponivel, "O Windows nao isolou o extrator.");
                }

                return await ConversarComOProcessoAsync(processo, job, comando, conversa, limiteDeLinhaEmBytes, renovarPrazoACadaMensagem, tempoTotal, ct).ConfigureAwait(false);
            }
        }
    }

    private Process Iniciar()
    {
        var info = new ProcessStartInfo(_opcoes.CaminhoDoExecutavel)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(_opcoes.CaminhoDoExecutavel) ?? Environment.CurrentDirectory,
        };
        foreach (var argumento in _opcoes.Argumentos)
        {
            info.ArgumentList.Add(argumento);
        }

        var processo = new Process { StartInfo = info, EnableRaisingEvents = true };
        try
        {
            processo.Start();
            return processo;
        }
        catch
        {
            processo.Dispose();
            throw;
        }
    }

    private async Task<Resultado<T>> ConversarComOProcessoAsync<T>(
        Process processo,
        JobObjectDoWindows job,
        ComandoDoExtrator comando,
        IConversa<T> conversa,
        int limiteDeLinhaEmBytes,
        bool renovarPrazoACadaMensagem,
        TimeSpan? tempoTotal,
        CancellationToken ct)
    {
        using var prazo = new CancellationTokenSource(_opcoes.TempoLimite);
        using var prazoTotal = new CancellationTokenSource();
        if (tempoTotal is { } total)
        {
            prazoTotal.CancelAfter(total);
        }

        using var vinculo = CancellationTokenSource.CreateLinkedTokenSource(ct, prazo.Token, prazoTotal.Token);

        // Cancelar e estourar o prazo matam o job: a leitura abaixo termina com fim de fluxo.
        using var registro = vinculo.Token.Register(job.Terminar);

        // stderr so carrega codigos fixos (e o do extrator real); e drenado e descartado para nunca bloquear o filho.
        var drenagem = processo.StandardError.BaseStream.CopyToAsync(Stream.Null, CancellationToken.None);

        Resultado<T>? falha;
        Exception? defeitoDoChamador = null;
        try
        {
            falha = await TrocarMensagensAsync(
                processo,
                comando,
                conversa,
                limiteDeLinhaEmBytes,
                renovarPrazoACadaMensagem ? () => prazo.CancelAfter(_opcoes.TempoLimite) : null,
                vinculo.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Defeito de quem chamou (o retorno de chamada das paginas lancou): o extrator morre e a excecao segue para o chamador.
            defeitoDoChamador = e;
            falha = null;
        }

        if (falha is not null || defeitoDoChamador is not null)
        {
            job.Terminar();
        }

        var saiu = await AguardarSaidaAsync(processo, job).ConfigureAwait(false);

        // O processo acabou: o que sobrar no job (um neto que herdou os pipes) morre agora, o que tambem fecha o stderr.
        job.Terminar();
        await IgnorarFalhaDaDrenagemAsync(drenagem).ConfigureAwait(false);

        if (defeitoDoChamador is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(defeitoDoChamador).Throw();
        }

        ct.ThrowIfCancellationRequested();
        if (prazo.IsCancellationRequested || prazoTotal.IsCancellationRequested)
        {
            return Falha<T>(
                CodigosDeErro.Extracao.ExtratorTempoEsgotado,
                "O extrator nao respondeu no prazo e foi encerrado.",
                conversa.DetalheDaInterrupcao);
        }

        return falha ?? conversa.Concluir(saiu.CodigoDeSaida);
    }

    private static async Task<Resultado<T>?> TrocarMensagensAsync<T>(
        Process processo,
        ComandoDoExtrator comando,
        IConversa<T> conversa,
        int limiteDeLinhaEmBytes,
        Action? renovarPrazoDeSilencio,
        CancellationToken ct)
    {
        // Um neto do extrator pode herdar o pipe de saida e impedir o fim de fluxo; por isso, quando o processo sai, a leitura
        // ganha so uma folga curta para esvaziar o que ja esta no pipe e e cancelada.
        using var leitura = CancellationTokenSource.CreateLinkedTokenSource(ct);
        processo.Exited += (_, _) =>
        {
            try
            {
                leitura.CancelAfter(GracaDaLeituraAposSaida);
            }
            catch (ObjectDisposedException)
            {
                // A conversa ja terminou.
            }
        };

        try
        {
            var linha = Encoding.UTF8.GetBytes(SerializadorDoProtocolo.Serializar(comando) + '\n');
            try
            {
                await processo.StandardInput.BaseStream.WriteAsync(linha, leitura.Token).ConfigureAwait(false);
                await processo.StandardInput.BaseStream.FlushAsync(leitura.Token).ConfigureAwait(false);
            }
            catch (IOException)
            {
                // O processo ja morreu; a leitura abaixo encontra o fim do fluxo e o codigo de saida explica.
            }

            return await LerMensagensAsync(processo.StandardOutput.BaseStream, conversa, limiteDeLinhaEmBytes, renovarPrazoDeSilencio, leitura.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Cancelamento do chamador, prazo ou folga depois da saida: quem chamou decide o que isso significa.
            return null;
        }
    }

    private static async Task<Resultado<T>?> LerMensagensAsync<T>(
        Stream saida,
        IConversa<T> conversa,
        int limiteDeLinhaEmBytes,
        Action? renovarPrazoDeSilencio,
        CancellationToken ct)
    {
        var leitor = new LeitorDeLinhasDeFluxo(saida, limiteDeLinhaEmBytes);
        while (!conversa.Terminou)
        {
            var lida = await leitor.LerAsync(ct).ConfigureAwait(false);
            if (lida.Situacao == SituacaoDaLeitura.FimDoFluxo)
            {
                return null;
            }

            if (lida.Situacao == SituacaoDaLeitura.LinhaGrandeDemais)
            {
                return Invalida<T>("O extrator enviou uma linha maior que o limite do protocolo.");
            }

            MensagemDoExtrator mensagem;
            try
            {
                mensagem = SerializadorDoProtocolo.LerMensagem(lida.Bytes);
            }
            catch (JsonException)
            {
                return Invalida<T>("O extrator enviou uma linha que nao e JSON valido.");
            }

            if (mensagem.Versao != ProtocoloDoExtrator.Versao)
            {
                return Invalida<T>("O extrator fala outra versao do protocolo.");
            }

            // Chegou mensagem valida: o extrator esta vivo. So as respostas de extrair renovam o prazo de silencio.
            renovarPrazoDeSilencio?.Invoke();
            if (await conversa.AceitarAsync(mensagem, ct).ConfigureAwait(false) is { } falha)
            {
                return falha;
            }
        }

        return null;
    }

    private static async Task<SaidaDoProcesso> AguardarSaidaAsync(Process processo, JobObjectDoWindows job)
    {
        using var limite = new CancellationTokenSource(EsperaPelaSaida);
        try
        {
            await processo.WaitForExitAsync(limite.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Respondeu mas nao sai: nao deixa processo pendurado.
            job.Terminar();
            await processo.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        return new SaidaDoProcesso(processo.ExitCode);
    }

    private static async Task IgnorarFalhaDaDrenagemAsync(Task drenagem)
    {
        try
        {
            await drenagem.ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // O fluxo fecha junto com o processo.
        }
    }

    private static void Matar(Process processo)
    {
        try
        {
            processo.Kill(entireProcessTree: true);
            processo.WaitForExit();
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // Ja saiu.
        }
    }

    private static string FormatarSaida(int codigoDeSaida) => "0x" + unchecked((uint)codigoDeSaida).ToString("X8", System.Globalization.CultureInfo.InvariantCulture);

    private static Resultado<T> Invalida<T>(string mensagem) => Falha<T>(CodigosDeErro.Extracao.ExtratorRespostaInvalida, mensagem);

    private static Resultado<T> Falha<T>(CodigoErro codigo, string mensagem, object? detalhe = null) => Resultado<T>.Falha(new Erro(codigo, mensagem, detalhe));

    /// <summary>Erro do extrator (mensagem <c>erro</c>) para o codigo tipado do app.</summary>
    private static (CodigoErro Codigo, string Mensagem) MapearErroDoExtrator(string? codigo) => codigo switch
    {
        ProtocoloDoExtrator.CodigosDeErro.CaminhoInvalido or ProtocoloDoExtrator.CodigosDeErro.ArquivoIlegivel =>
            (CodigosDeErro.Extracao.PdfInacessivel, "O extrator nao conseguiu ler o arquivo PDF."),
        ProtocoloDoExtrator.CodigosDeErro.ErroInterno =>
            (CodigosDeErro.Extracao.ExtratorErroInterno, "O extrator encontrou um erro interno."),
        ProtocoloDoExtrator.CodigosDeErro.Cancelado =>
            (CodigosDeErro.Extracao.ExtratorCaiu, "O extrator encerrou a pedido, sem resultado."),
        ProtocoloDoExtrator.CodigosDeErro.LimiteExcedido =>
            (CodigosDeErro.Extracao.LimiteDePaginasExcedido, "O PDF tem mais paginas que o limite da extracao."),
        _ => (CodigosDeErro.Extracao.ExtratorRecusouEntrada, "O extrator recusou o comando enviado."),
    };

    private readonly record struct SaidaDoProcesso(int CodigoDeSaida);

    /// <summary>
    /// O que o cliente espera de uma resposta. <see cref="AceitarAsync"/> recebe cada mensagem na ordem e devolve uma falha se ela violar o protocolo;
    /// <see cref="Concluir"/> e chamado depois que o processo saiu e decide o resultado final.
    /// </summary>
    private interface IConversa<T>
    {
        bool Terminou { get; }

        /// <summary>Detalhe para o erro de prazo (quantas paginas ja chegaram). Nulo se nao ha o que dizer.</summary>
        object? DetalheDaInterrupcao { get; }

        ValueTask<Resultado<T>?> AceitarAsync(MensagemDoExtrator mensagem, CancellationToken ct);

        Resultado<T> Concluir(int codigoDeSaida);
    }

    /// <summary>Resposta de <c>inspecionar</c>: <c>inspecao</c> e <c>fim</c>, ou so <c>erro</c>.</summary>
    private sealed class ConversaDeInspecao : IConversa<InspecaoPdf>
    {
        private const int MaximoDeMensagens = 8;
        private readonly List<MensagemDoExtrator> _mensagens = [];

        public bool Terminou => _mensagens.Count > 0 && _mensagens[^1].Tipo is ProtocoloDoExtrator.Mensagens.Fim or ProtocoloDoExtrator.Mensagens.Erro;

        public object? DetalheDaInterrupcao => null;

        public ValueTask<Resultado<InspecaoPdf>?> AceitarAsync(MensagemDoExtrator mensagem, CancellationToken ct)
        {
            if (_mensagens.Count >= MaximoDeMensagens)
            {
                return ValueTask.FromResult<Resultado<InspecaoPdf>?>(Invalida<InspecaoPdf>("O extrator enviou mensagens demais."));
            }

            _mensagens.Add(mensagem);
            return ValueTask.FromResult<Resultado<InspecaoPdf>?>(null);
        }

        public Resultado<InspecaoPdf> Concluir(int codigoDeSaida)
        {
            var ultima = _mensagens.Count > 0 ? _mensagens[^1] : null;
            if (ultima?.Tipo == ProtocoloDoExtrator.Mensagens.Erro)
            {
                var (codigo, texto) = MapearErroDoExtrator(ultima.Codigo);
                return Falha<InspecaoPdf>(codigo, texto);
            }

            if (_mensagens.Count == 2
                && ultima?.Tipo == ProtocoloDoExtrator.Mensagens.Fim
                && _mensagens[0].TentarObterInspecao(out var inspecao))
            {
                return codigoDeSaida == ProtocoloDoExtrator.CodigosDeSaida.Sucesso
                    ? Resultado<InspecaoPdf>.Ok(inspecao)
                    : Falha<InspecaoPdf>(CodigosDeErro.Extracao.ExtratorCaiu, $"O extrator terminou com erro depois de responder (codigo de saida {FormatarSaida(codigoDeSaida)}).");
            }

            return _mensagens.Count == 0 || ultima?.Tipo == ProtocoloDoExtrator.Mensagens.Inspecao
                ? Falha<InspecaoPdf>(CodigosDeErro.Extracao.ExtratorCaiu, $"O extrator terminou sem entregar o resultado (codigo de saida {FormatarSaida(codigoDeSaida)}).")
                : Invalida<InspecaoPdf>("O extrator respondeu fora da ordem do protocolo.");
        }
    }

    /// <summary>
    /// Resposta de <c>extrair</c>: <c>inspecao</c>, depois (so se a classe for Ok) uma <c>pagina</c> por pagina pedida, em ordem crescente, e <c>fim</c> com a
    /// contagem; ou <c>erro</c>. Cada pagina e conferida ANTES de chegar ao chamador: numero esperado, valores validos, dentro do documento.
    /// </summary>
    private sealed class ConversaDeExtracao(int primeiraPagina, IReadOnlySet<int> paginasAIgnorar, Func<PaginaExtraida, CancellationToken, ValueTask> aoReceberPagina)
        : IConversa<ResumoDaExtracao>
    {
        private InspecaoPdf? _inspecao;
        private string? _motor;
        private int _entregues;
        private int _ultima;
        private bool _viuFim;
        private string? _codigoDeErro;

        public bool Terminou => _viuFim || _codigoDeErro is not null;

        public object? DetalheDaInterrupcao => _inspecao is { Classe: ClasseDoPdf.Ok } i ? new InterrupcaoDaExtracao(i.TotalPaginas, _entregues, _ultima) : null;

        public async ValueTask<Resultado<ResumoDaExtracao>?> AceitarAsync(MensagemDoExtrator mensagem, CancellationToken ct)
        {
            switch (mensagem.Tipo)
            {
                case ProtocoloDoExtrator.Mensagens.Erro:
                    _codigoDeErro = mensagem.Codigo ?? string.Empty;
                    return null;

                case ProtocoloDoExtrator.Mensagens.Inspecao when _inspecao is null:
                    return AceitarInspecao(mensagem);

                case ProtocoloDoExtrator.Mensagens.Pagina when _inspecao is { Classe: ClasseDoPdf.Ok }:
                    return await AceitarPaginaAsync(mensagem, ct).ConfigureAwait(false);

                case ProtocoloDoExtrator.Mensagens.Fim when _inspecao is not null:
                    return AceitarFim(mensagem);

                default:
                    return Invalida<ResumoDaExtracao>("O extrator respondeu fora da ordem do protocolo.");
            }
        }

        public Resultado<ResumoDaExtracao> Concluir(int codigoDeSaida)
        {
            if (_codigoDeErro is not null)
            {
                var (codigo, texto) = MapearErroDoExtrator(_codigoDeErro);
                return Falha<ResumoDaExtracao>(codigo, texto, DetalheDaInterrupcao);
            }

            if (!_viuFim)
            {
                return Falha<ResumoDaExtracao>(
                    CodigosDeErro.Extracao.ExtratorCaiu,
                    $"O extrator terminou sem entregar o resultado (codigo de saida {FormatarSaida(codigoDeSaida)}).",
                    DetalheDaInterrupcao);
            }

            return codigoDeSaida == ProtocoloDoExtrator.CodigosDeSaida.Sucesso
                ? Resultado<ResumoDaExtracao>.Ok(new ResumoDaExtracao(_inspecao!, _entregues, _motor!))
                : Falha<ResumoDaExtracao>(
                    CodigosDeErro.Extracao.ExtratorCaiu,
                    $"O extrator terminou com erro depois de responder (codigo de saida {FormatarSaida(codigoDeSaida)}).",
                    DetalheDaInterrupcao);
        }

        private Resultado<ResumoDaExtracao>? AceitarInspecao(MensagemDoExtrator mensagem)
        {
            if (!mensagem.TentarObterInspecao(out var inspecao))
            {
                return Invalida<ResumoDaExtracao>("O extrator enviou uma inspecao incompleta.");
            }

            if (mensagem.Motor != MotoresDeExtracao.Pdfium)
            {
                return Invalida<ResumoDaExtracao>("O extrator e de outro motor ou de outra versao que a esperada.");
            }

            if (inspecao.Classe == ClasseDoPdf.Ok && (inspecao.TotalPaginas < 1 || inspecao.TotalPaginas > ProtocoloDoExtrator.LimiteDePaginas))
            {
                return Invalida<ResumoDaExtracao>("O extrator informou um total de paginas fora do limite.");
            }

            _inspecao = inspecao;
            _motor = mensagem.Motor;
            return null;
        }

        private async ValueTask<Resultado<ResumoDaExtracao>?> AceitarPaginaAsync(MensagemDoExtrator mensagem, CancellationToken ct)
        {
            if (!mensagem.TentarObterPagina(out var pagina))
            {
                return Invalida<ResumoDaExtracao>("O extrator enviou uma pagina incompleta ou fora dos limites.");
            }

            var minimo = Math.Max(primeiraPagina, _ultima + 1);
            if (pagina.Numero < minimo || pagina.Numero > _inspecao!.TotalPaginas || paginasAIgnorar.Contains(pagina.Numero))
            {
                return Invalida<ResumoDaExtracao>("O extrator enviou uma pagina fora de ordem, repetida, ignorada ou alem do documento.");
            }

            _ultima = pagina.Numero;
            _entregues++;

            // O retorno de chamada do chamador roda aqui, em sequencia: ele e a contrapressao (o pipe enche e o extrator espera).
            await aoReceberPagina(pagina, ct).ConfigureAwait(false);
            return null;
        }

        private Resultado<ResumoDaExtracao>? AceitarFim(MensagemDoExtrator mensagem)
        {
            var esperadas = _inspecao!.Classe == ClasseDoPdf.Ok
                ? Enumerable.Range(primeiraPagina, Math.Max(0, _inspecao.TotalPaginas - primeiraPagina + 1)).Count(p => !paginasAIgnorar.Contains(p))
                : 0;
            if (mensagem.Paginas != _entregues || _entregues != esperadas)
            {
                return Invalida<ResumoDaExtracao>("O extrator terminou sem entregar todas as paginas pedidas.");
            }

            _viuFim = true;
            return null;
        }
    }
}
