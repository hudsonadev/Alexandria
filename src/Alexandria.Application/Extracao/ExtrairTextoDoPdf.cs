using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Implementacao de <see cref="IExtrairTextoDoPdf"/>. Politica de queda (ARCHITECTURE 4.3): se o extrator morre, trava (30 s sem pagina) ou sai do protocolo
/// depois de entregar a pagina <c>n</c>, a pagina <c>n+1</c> e a suspeita; o app reinicia o extrator em <c>n+2</c> ignorando <c>n+1</c> (que conta como
/// pagina que falhou), no maximo <see cref="OpcoesDeIndexacao.MaximoDeReinicios"/> vezes. Estourado o limite, ou se a falha nao e do tipo que um reinicio
/// resolve (extrator ausente, erro interno, arquivo ilegivel, PDF acima do limite de paginas), o resultado e <c>ExtracaoFalhou</c> SEM paginas: nada
/// de indice parcial. Uma queda antes de o PDF ser inspecionado nao tem suspeita; o reinicio repete o pedido. Uma queda depois da ultima pagina e antes
/// da mensagem final nao perde nada (todas as paginas chegaram): o livro e concluido sem novo reinicio.
/// <para>
/// O texto das paginas com texto utilizavel (ja normalizado) fica em memoria ate o fim: a gravacao e UMA transacao por livro (ARCHITECTURE 4.1, passo 7).
/// </para>
/// </summary>
public sealed class ExtrairTextoDoPdf : IExtrairTextoDoPdf
{
    private readonly IExtratorDePaginas _extrator;
    private readonly IClassificadorDeTexto _classificador;
    private readonly INormalizadorDeTexto _normalizador;
    private readonly TimeProvider _relogio;
    private readonly OpcoesDeIndexacao _opcoes;
    private readonly ILogger<ExtrairTextoDoPdf> _log;

    public ExtrairTextoDoPdf(
        IExtratorDePaginas extrator,
        IClassificadorDeTexto classificador,
        INormalizadorDeTexto normalizador,
        TimeProvider relogio,
        ILogger<ExtrairTextoDoPdf> log,
        OpcoesDeIndexacao? opcoes = null)
    {
        _extrator = extrator ?? throw new ArgumentNullException(nameof(extrator));
        _classificador = classificador ?? throw new ArgumentNullException(nameof(classificador));
        _normalizador = normalizador ?? throw new ArgumentNullException(nameof(normalizador));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _opcoes = opcoes ?? OpcoesDeIndexacao.Padrao;
        _opcoes.Validar();
    }

    public async Task<TextoPreparado> ExecutarAsync(string caminhoPdf, int totalDePaginas, IProgress<ProgressoExtracao>? progresso, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoPdf);
        ArgumentOutOfRangeException.ThrowIfLessThan(totalDePaginas, 1);

        var coleta = new Coleta(_classificador, progresso, totalDePaginas, _relogio, _opcoes.IntervaloDoProgresso);
        var primeira = 1;
        var ignoradas = new SortedSet<int>();
        var reinicios = 0;

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var opcoes = new OpcoesDeExtracao(primeira, ignoradas.Count == 0 ? null : ignoradas.ToHashSet());
            var resultado = await _extrator.ExtrairAsync(caminhoPdf, opcoes, coleta.AoReceberAsync, ct).ConfigureAwait(false);

            if (resultado.Sucesso)
            {
                return Concluir(coleta, resultado.Valor.Inspecao, reinicios);
            }

            var erro = resultado.Erro;
            if (!ReiniciaResolve(erro.Codigo))
            {
                _log.LogWarning("Extracao: o extrator falhou sem recuperacao ({Codigo}).", erro.Codigo.Valor);
                return Falha(CausaDaFalha(erro.Codigo), erro.Codigo.Valor, reinicios);
            }

            if (reinicios >= _opcoes.MaximoDeReinicios)
            {
                _log.LogWarning(
                    "Extracao: o extrator falhou ({Codigo}) e os {Reinicios} reinicios permitidos acabaram; nada sera indexado.", erro.Codigo.Valor, reinicios);
                return Falha(CausaDoIndice.ExtratorCaiu, erro.Codigo.Valor, reinicios);
            }

            if (erro.Detalhe is InterrupcaoDaExtracao interrupcao)
            {
                var ultimaLida = Math.Max(interrupcao.UltimaPaginaEntregue, primeira - 1);
                var suspeita = ProximaPagina(ultimaLida, interrupcao.TotalPaginas, ignoradas);
                if (suspeita is null)
                {
                    // Todas as paginas chegaram; so faltou a mensagem final. Nao ha o que reler.
                    _log.LogWarning("Extracao: o extrator caiu ({Codigo}) depois da ultima pagina; todas as paginas ja tinham chegado.", erro.Codigo.Valor);
                    return Concluir(coleta, new InspecaoPdf(ClasseDoPdf.Ok, interrupcao.TotalPaginas, null, true, null), reinicios);
                }

                ignoradas.Add(suspeita.Value);
                coleta.MarcarComoFalha(suspeita.Value);
                _log.LogWarning(
                    "Extracao: o extrator caiu ({Codigo}) na pagina {Pagina} de {Total}; a pagina sera ignorada ({Reinicio} de {Maximo}).",
                    erro.Codigo.Valor, suspeita.Value, interrupcao.TotalPaginas, reinicios + 1, _opcoes.MaximoDeReinicios);
                reinicios++;
                if (ProximaPagina(suspeita.Value, interrupcao.TotalPaginas, ignoradas) is null)
                {
                    return Concluir(coleta, new InspecaoPdf(ClasseDoPdf.Ok, interrupcao.TotalPaginas, null, true, null), reinicios);
                }

                primeira = suspeita.Value + 1;
            }
            else
            {
                // Caiu antes de a inspecao terminar: nenhuma pagina e suspeita, o reinicio repete o pedido igual.
                reinicios++;
                _log.LogWarning(
                    "Extracao: o extrator caiu ({Codigo}) antes de inspecionar o PDF ({Reinicio} de {Maximo}).",
                    erro.Codigo.Valor, reinicios, _opcoes.MaximoDeReinicios);
            }
        }
    }

    /// <summary>Queda, travamento e saida fora do protocolo podem ser de UMA pagina ruim; um reinicio pulando-a pode resolver. O resto e sistematico.</summary>
    private static bool ReiniciaResolve(CodigoErro codigo) =>
        codigo == CodigosDeErro.Extracao.ExtratorCaiu
        || codigo == CodigosDeErro.Extracao.ExtratorTempoEsgotado
        || codigo == CodigosDeErro.Extracao.ExtratorRespostaInvalida;

    private static CausaDoIndice CausaDaFalha(CodigoErro codigo) =>
        codigo == CodigosDeErro.Extracao.ExtratorCaiu
        || codigo == CodigosDeErro.Extracao.ExtratorTempoEsgotado
        || codigo == CodigosDeErro.Extracao.ExtratorRespostaInvalida
            ? CausaDoIndice.ExtratorCaiu
            : CausaDoIndice.Inesperada;

    /// <summary>A primeira pagina depois de <paramref name="ultima"/>, ate <paramref name="total"/>, que ainda nao foi pedida para ignorar; nulo se nao ha.</summary>
    private static int? ProximaPagina(int ultima, int total, SortedSet<int> ignoradas)
    {
        for (var pagina = ultima + 1; pagina <= total; pagina++)
        {
            if (!ignoradas.Contains(pagina))
            {
                return pagina;
            }
        }

        return null;
    }

    private TextoPreparado Concluir(Coleta coleta, InspecaoPdf inspecao, int reinicios)
    {
        if (inspecao.Classe != ClasseDoPdf.Ok)
        {
            return Falha(CausaDaClasse(inspecao.Classe), "pdf_" + inspecao.Classe.ToString().ToLowerInvariant(), reinicios);
        }

        if (inspecao.TotalPaginas != coleta.TotalDePaginas || coleta.Resolvidas != inspecao.TotalPaginas)
        {
            // O livro diz N paginas e o extrator leu outra coisa: indexar assim deixaria o indice incoerente com o livro.
            _log.LogWarning(
                "Extracao: o extrator resolveu {Resolvidas} de {Total} paginas (o livro tem {Esperado}); nada sera indexado.",
                coleta.Resolvidas, inspecao.TotalPaginas, coleta.TotalDePaginas);
            return Falha(CausaDoIndice.Inesperada, "paginas_divergentes", reinicios);
        }

        var classes = coleta.ClassesDeTodasAsPaginas();
        var situacao = _classificador.Classificar(classes);
        var comTexto = classes.Count(c => c == ClasseDaPagina.TextoBom);
        var falhas = classes.Count(c => c == ClasseDaPagina.Falhou);
        var (extrator, versaoDoExtrator) = DividirIdentificador(_extrator.Identificador);
        var resumo = ResumoDoIndice.Lido(
            situacao, comTexto, falhas, extrator, versaoDoExtrator, _normalizador.VersaoDoNormalizador, _relogio.GetUtcNow());
        return new TextoPreparado(coleta.Paginas, resumo, reinicios);
    }

    private static TextoPreparado Falha(CausaDoIndice causa, string detalhe, int reinicios) =>
        new([], ResumoDoIndice.Falhou(causa, detalhe), reinicios);

    private static CausaDoIndice CausaDaClasse(ClasseDoPdf classe) => classe switch
    {
        ClasseDoPdf.ProtegidoPorSenha => CausaDoIndice.PdfComSenha,
        ClasseDoPdf.Danificado => CausaDoIndice.PdfDanificado,
        ClasseDoPdf.NaoEPdf => CausaDoIndice.NaoEPdf,
        ClasseDoPdf.Vazio => CausaDoIndice.PdfVazio,
        _ => CausaDoIndice.Inesperada,
    };

    /// <summary>"pdfium-157.0.8100" vira ("pdfium", "157.0.8100"): as duas colunas do book_file (DATA-MODEL 2.4).</summary>
    internal static (string Extrator, string Versao) DividirIdentificador(string identificador)
    {
        var corte = identificador.IndexOf('-', StringComparison.Ordinal);
        return corte > 0 && corte < identificador.Length - 1
            ? (identificador[..corte], identificador[(corte + 1)..])
            : (identificador, "0");
    }

    /// <summary>Estado de UMA extracao, entre os reinicios: o que ja chegou, classificado e normalizado.</summary>
    private sealed class Coleta
    {
        private readonly IClassificadorDeTexto _classificador;
        private readonly IProgress<ProgressoExtracao>? _progresso;
        private readonly TimeProvider _relogio;
        private readonly TimeSpan _intervalo;
        private readonly List<PaginaIndexada> _paginas = [];
        private readonly List<ClasseDaPagina> _classes = [];
        private int _falhasPuladas;
        private long _ultimoRelato;
        private bool _relatou;

        public Coleta(IClassificadorDeTexto classificador, IProgress<ProgressoExtracao>? progresso, int total, TimeProvider relogio, TimeSpan intervalo)
        {
            _classificador = classificador;
            _progresso = progresso;
            TotalDePaginas = total;
            _relogio = relogio;
            _intervalo = intervalo;
        }

        public int TotalDePaginas { get; }

        public IReadOnlyList<PaginaIndexada> Paginas => _paginas;

        /// <summary>Paginas entregues mais as puladas por queda.</summary>
        public int Resolvidas => _classes.Count + _falhasPuladas;

        public ValueTask AoReceberAsync(PaginaExtraida pagina, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var avaliacao = _classificador.AvaliarPagina(pagina);
            _classes.Add(avaliacao.Classe);
            if (avaliacao.Indexavel)
            {
                _paginas.Add(new PaginaIndexada(avaliacao.Numero, avaliacao.TextoNormalizado));
            }

            Relatar();
            return ValueTask.CompletedTask;
        }

        public void MarcarComoFalha(int pagina)
        {
            _falhasPuladas++;
            Relatar();
        }

        public IReadOnlyCollection<ClasseDaPagina> ClassesDeTodasAsPaginas()
        {
            var todas = new List<ClasseDaPagina>(_classes);
            todas.AddRange(Enumerable.Repeat(ClasseDaPagina.Falhou, _falhasPuladas));
            return todas;
        }

        private void Relatar()
        {
            if (_progresso is null)
            {
                return;
            }

            var ultima = Resolvidas >= TotalDePaginas;
            var agora = _relogio.GetTimestamp();
            if (!ultima && _relatou && _relogio.GetElapsedTime(_ultimoRelato, agora) < _intervalo)
            {
                return;
            }

            _ultimoRelato = agora;
            _relatou = true;
            _progresso.Report(new ProgressoExtracao(Math.Min(Resolvidas, TotalDePaginas), TotalDePaginas));
        }
    }
}
