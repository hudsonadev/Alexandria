using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Busca;

/// <summary>
/// RF-011 (ARCHITECTURE 2.5): o FTS5 devolve uma linha por PAGINA; aqui cada ocorrencia marcada pelo <c>highlight()</c> vira uma linha propria, numerada por pagina
/// e posicao, com a janela de texto em volta. A contagem usa o tokenizador do indice, entao e a autoridade do painel (R-11). O texto digitado nunca e registrado em log.
/// </summary>
public sealed class BuscarNoLivro : IBuscarNoLivro
{
    private readonly IConstrutorDeConsultaFts _construtor;
    private readonly IConsultasDoIndice _indice;
    private readonly ILogger<BuscarNoLivro> _log;

    public BuscarNoLivro(IConstrutorDeConsultaFts construtor, IConsultasDoIndice indice, ILogger<BuscarNoLivro> log)
    {
        _construtor = construtor ?? throw new ArgumentNullException(nameof(construtor));
        _indice = indice ?? throw new ArgumentNullException(nameof(indice));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<ResultadoBusca> ExecutarAsync(LivroId id, string? textoDigitado, int limite, CancellationToken ct, bool prefixoNoUltimoTermo = false)
    {
        ct.ThrowIfCancellationRequested();
        var consulta = _construtor.Construir(textoDigitado, prefixoNoUltimoTermo);
        if (consulta.EstaVazia)
        {
            return ResultadoBusca.Vazia(consulta.Truncada);
        }

        limite = Math.Clamp(limite, 1, IBuscarNoLivro.LimiteMaximo);
        PaginasEncontradas? lido;
        try
        {
            lido = await _indice.BuscarAsync(id, consulta, limite, ct).ConfigureAwait(false);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Busca: o banco recusou a leitura do indice do livro {LivroId}.", id);
            return ResultadoBusca.Indisponivel(consulta.Truncada);
        }

        if (lido is null)
        {
            return ResultadoBusca.SemBusca(CausaSemBusca.LivroNaoEncontrado, CausaDoIndice.Nenhuma, consulta.Truncada);
        }

        if (!lido.Pesquisavel)
        {
            var causa = lido.Situacao switch
            {
                SituacaoTexto.SemCamadaDeTexto => CausaSemBusca.SemCamadaDeTexto,
                SituacaoTexto.ExtracaoFalhou => CausaSemBusca.ExtracaoFalhou,
                _ => CausaSemBusca.NaoIndexado,
            };
            return ResultadoBusca.SemBusca(causa, lido.Causa, consulta.Truncada);
        }

        return Montar(lido, consulta, limite);
    }

    public async Task<CausaDoIndice> CausaDaFalhaDeLeituraAsync(LivroId id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var situacao = await _indice.ObterSituacaoAsync(id, ct).ConfigureAwait(false);
            return situacao is { Situacao: SituacaoTexto.ExtracaoFalhou } ? situacao.Causa : CausaDoIndice.Nenhuma;
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Busca: o banco recusou ler a causa da falha do livro {LivroId}.", id);
            return CausaDoIndice.Nenhuma;
        }
    }

    public async Task<SituacaoDoTextoDoLivro?> SituacaoDoTextoAsync(LivroId id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var situacao = await _indice.ObterSituacaoAsync(id, ct).ConfigureAwait(false);
            return situacao is null
                ? null
                : new SituacaoDoTextoDoLivro(situacao.Situacao, situacao.Situacao == SituacaoTexto.ExtracaoFalhou ? situacao.Causa : CausaDoIndice.Nenhuma);
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Busca: o banco recusou ler a situacao do texto do livro {LivroId}.", id);
            return null;
        }
    }

    private static ResultadoBusca Montar(PaginasEncontradas lido, ConsultaFts consulta, int limite)
    {
        var ocorrencias = new List<OcorrenciaDeBusca>(Math.Min(limite, 64));
        var contadasNoTexto = new Dictionary<int, int>();
        var ordem = 0;
        foreach (var pagina in lido.Paginas.OrderBy(p => p.Pagina))
        {
            var (texto, marcas) = OcorrenciasNoTexto.Separar(pagina.TextoMarcado);
            contadasNoTexto[pagina.Pagina] = marcas.Count;
            for (var i = 0; i < marcas.Count && ocorrencias.Count < limite; i++)
            {
                ordem++;
                ocorrencias.Add(new OcorrenciaDeBusca(pagina.Pagina, ordem, i + 1, marcas[i].Inicio, OcorrenciasNoTexto.Janela(texto, marcas, i)));
            }
        }

        // O total vem da contagem do SQL (todas as paginas); nas paginas lidas vale a marcacao de verdade, que e o que as linhas mostram.
        // A regua (E5-4) usa as MESMAS contagens: a soma delas e o total, e cada tique e uma pagina do livro inteiro.
        var porPagina = lido.Contagens
            .Select(c => contadasNoTexto.TryGetValue(c.Pagina, out var lidas) ? new ContagemDaPagina(c.Pagina, lidas) : c)
            .ToList();
        var total = porPagina.Sum(c => c.Ocorrencias);
        return ResultadoBusca.Com(ocorrencias, total, porPagina.Count, consulta.Truncada, consulta.Termos, porPagina, consulta.ComPrefixo, lido.Texto);
    }
}
