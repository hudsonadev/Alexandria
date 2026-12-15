using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>
/// Extrator de paginas roteirizado: cada chamada de <c>ExtrairAsync</c> consome o proximo passo do roteiro, que escreve as paginas no retorno de
/// chamada e devolve o resultado. Guarda as opcoes de cada chamada (o teste confere o reinicio: <c>de</c> e <c>ignorar</c>).
/// </summary>
internal sealed class ExtratorDePaginasRoteirizado : IExtratorDePaginas
{
    private readonly Queue<Func<OpcoesDeExtracao, Func<PaginaExtraida, CancellationToken, ValueTask>, CancellationToken, Task<Resultado<ResumoDaExtracao>>>> _roteiro = new();

    public string Identificador { get; set; } = MotoresDeExtracao.Pdfium;

    public List<OpcoesDeExtracao> Chamadas { get; } = [];

    public ExtratorDePaginasRoteirizado Passo(Func<OpcoesDeExtracao, Func<PaginaExtraida, CancellationToken, ValueTask>, CancellationToken, Task<Resultado<ResumoDaExtracao>>> passo)
    {
        _roteiro.Enqueue(passo);
        return this;
    }

    /// <summary>Entrega as paginas pedidas (de <c>de</c> ate o total, menos as ignoradas) e termina com sucesso. <paramref name="textos"/> troca o texto de uma pagina.</summary>
    public ExtratorDePaginasRoteirizado Completo(int total, Func<int, PaginaExtraida>? pagina = null) =>
        Passo(async (opcoes, aoReceber, ct) =>
        {
            var entregues = 0;
            foreach (var n in Pedidas(opcoes, total))
            {
                await aoReceber((pagina ?? Paginas.Boa)(n), ct);
                entregues++;
            }

            return Resultado<ResumoDaExtracao>.Ok(new ResumoDaExtracao(Paginas.Inspecao(total), entregues, MotoresDeExtracao.Pdfium));
        });

    /// <summary>Entrega as paginas ate <paramref name="ultimaEntregue"/> e cai: devolve a falha <paramref name="codigo"/> com a interrupcao (como o cliente real).</summary>
    public ExtratorDePaginasRoteirizado CaiDepoisDa(int ultimaEntregue, int total, CodigoErro? codigo = null) =>
        Passo(async (opcoes, aoReceber, ct) =>
        {
            var entregues = 0;
            var ultima = 0;
            foreach (var n in Pedidas(opcoes, total).Where(n => n <= ultimaEntregue))
            {
                await aoReceber(Paginas.Boa(n), ct);
                entregues++;
                ultima = n;
            }

            return Resultado<ResumoDaExtracao>.Falha(new Erro(
                codigo ?? CodigosDeErro.Extracao.ExtratorCaiu, "caiu", new InterrupcaoDaExtracao(total, entregues, ultima)));
        });

    /// <summary>Cai sem nem ter inspecionado o PDF (sem detalhe de interrupcao).</summary>
    public ExtratorDePaginasRoteirizado CaiAntesDaInspecao(CodigoErro? codigo = null) =>
        Passo((_, _, _) => Task.FromResult(Resultado<ResumoDaExtracao>.Falha(new Erro(codigo ?? CodigosDeErro.Extracao.ExtratorCaiu, "caiu"))));

    public ExtratorDePaginasRoteirizado Falha(CodigoErro codigo) =>
        Passo((_, _, _) => Task.FromResult(Resultado<ResumoDaExtracao>.Falha(new Erro(codigo, "falhou"))));

    public async Task<Resultado<ResumoDaExtracao>> ExtrairAsync(
        string caminhoPdf, OpcoesDeExtracao opcoes, Func<PaginaExtraida, CancellationToken, ValueTask> aoReceberPagina, CancellationToken ct)
    {
        Chamadas.Add(opcoes);
        if (_roteiro.Count == 0)
        {
            throw new InvalidOperationException("O roteiro do extrator acabou: o app chamou mais vezes do que o teste previa.");
        }

        return await _roteiro.Dequeue()(opcoes, aoReceberPagina, ct);
    }

    private static IEnumerable<int> Pedidas(OpcoesDeExtracao opcoes, int total) =>
        Enumerable.Range(opcoes.PrimeiraPagina, Math.Max(0, total - opcoes.PrimeiraPagina + 1)).Where(n => opcoes.PaginasAIgnorar?.Contains(n) != true);
}

internal static class Paginas
{
    public static InspecaoPdf Inspecao(int total, ClasseDoPdf classe = ClasseDoPdf.Ok) => new(classe, total, null, true, null);

    public static PaginaExtraida Boa(int n) =>
        new(n, SituacaoDaLeituraDaPagina.Ok, $"Esta e a pagina {n} do livro de teste, com palavras suficientes.", new IndicadoresDaPagina(60, 0, false, 1));

    public static PaginaExtraida BoaComTexto(int n, string texto) =>
        new(n, SituacaoDaLeituraDaPagina.Ok, texto, new IndicadoresDaPagina(texto.Length, 0, false, 1));

    /// <summary>Pagina em branco: sem texto e sem imagem.</summary>
    public static PaginaExtraida Vazia(int n) => new(n, SituacaoDaLeituraDaPagina.Ok, "", new IndicadoresDaPagina(0, 0, false, 1));

    /// <summary>Pagina digitalizada: sem texto e com imagem.</summary>
    public static PaginaExtraida Escaneada(int n) => new(n, SituacaoDaLeituraDaPagina.Ok, "", new IndicadoresDaPagina(0, 1, false, 1));

    public static PaginaExtraida Falhou(int n) => new(n, SituacaoDaLeituraDaPagina.Falhou, "", new IndicadoresDaPagina(0, 0, false, 1), "pdfium_pagina");
}

/// <summary>Relogio que so anda quando o teste manda (o espacamento do progresso depende dele).</summary>
internal sealed class RelogioDoIndice : TimeProvider
{
    private long _ticks;

    public DateTimeOffset Agora { get; set; } = new(2026, 12, 12, 15, 30, 45, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Agora;

    public override long GetTimestamp() => _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public void Avancar(TimeSpan intervalo) => _ticks += intervalo.Ticks;
}

internal sealed class ProgressoSincrono<T> : IProgress<T>
{
    public List<T> Relatos { get; } = [];

    public void Report(T valor) => Relatos.Add(valor);
}

/// <summary>Extracao de texto roteirizada para os casos de uso que a usam (importacao e reindexacao): devolve o que o teste mandar e registra as chamadas.</summary>
internal sealed class ExtracaoDeTextoFalsa : IExtrairTextoDoPdf
{
    public Func<string, int, IProgress<ProgressoExtracao>?, CancellationToken, Task<TextoPreparado>>? Comportamento { get; set; }

    public TextoPreparado Resposta { get; set; } = Boa(3);

    public List<(string Caminho, int Total)> Chamadas { get; } = [];

    public static TextoPreparado Boa(int paginas) => new(
        [.. Enumerable.Range(1, paginas).Select(n => new Alexandria.Application.Persistencia.PaginaIndexada(n, $"texto da pagina {n}"))],
        Alexandria.Application.Persistencia.ResumoDoIndice.Lido(
            SituacaoTexto.Ok, paginas, 0, "pdfium", "157.0.8100", NormalizadorDeTexto.Versao, new DateTimeOffset(2026, 12, 12, 15, 30, 45, TimeSpan.Zero)),
        0);

    public static TextoPreparado Falhou(Alexandria.Application.Persistencia.CausaDoIndice causa = Alexandria.Application.Persistencia.CausaDoIndice.ExtratorCaiu, int reinicios = 3) =>
        new([], Alexandria.Application.Persistencia.ResumoDoIndice.Falhou(causa, "extrator_caiu"), reinicios);

    public Task<TextoPreparado> ExecutarAsync(string caminhoPdf, int totalDePaginas, IProgress<ProgressoExtracao>? progresso, CancellationToken ct)
    {
        Chamadas.Add((caminhoPdf, totalDePaginas));
        ct.ThrowIfCancellationRequested();
        return Comportamento is { } c ? c(caminhoPdf, totalDePaginas, progresso, ct) : Task.FromResult(Resposta);
    }
}
