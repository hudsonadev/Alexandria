using Alexandria.Application.Persistencia;

namespace Alexandria.Application.Busca;

/// <summary>Como a busca terminou. So <see cref="Concluida"/> traz ocorrencias (e pode trazer zero: "sem resultados").</summary>
public enum EstadoDaBusca
{
    /// <summary>A consulta rodou no indice do livro.</summary>
    Concluida,

    /// <summary>O texto digitado e vazio ou so simbolos: nada foi buscado e o banco nem foi consultado.</summary>
    ConsultaVazia,

    /// <summary>O livro nao tem busca (A-07). <see cref="ResultadoBusca.CausaSemBusca"/> diz por que.</summary>
    LivroSemBusca,

    /// <summary>O banco recusou a leitura (esperado: disco, bloqueio). Tentar de novo e razoavel; o detalhe vai so para o log.</summary>
    BancoIndisponivel,
}

/// <summary>Por que um livro nao tem busca (ARCHITECTURE 9.4, A-07). Cada causa tem texto proprio na tela (E5-4).</summary>
public enum CausaSemBusca
{
    /// <summary>O livro nao existe (removido enquanto a busca estava aberta).</summary>
    LivroNaoEncontrado,

    /// <summary>O texto ainda nao foi indexado (importacao em andamento ou reindexacao pendente).</summary>
    NaoIndexado,

    /// <summary>O PDF nao tem camada de texto (escaneado): nao ha o que buscar.</summary>
    SemCamadaDeTexto,

    /// <summary>A leitura do texto falhou (<see cref="ResultadoBusca.CausaDoIndice"/> detalha).</summary>
    ExtracaoFalhou,
}

/// <summary>Uma ocorrencia na lista "Resultados" (uma LINHA por ocorrencia, ARCHITECTURE 2.5). <see cref="Ordem"/> e o "3" de "3 de 7".</summary>
/// <param name="Pagina">Pagina FISICA do PDF (1 a N).</param>
/// <param name="Ordem">1 a TotalOcorrencias, em ordem de pagina e de posicao no texto.</param>
/// <param name="OrdemNaPagina">1 a N dentro da pagina (qual contornar no viewer).</param>
/// <param name="Posicao">Deslocamento do inicio da ocorrencia no texto normalizado da pagina (UTF-16).</param>
/// <param name="Trecho">A janela de texto em volta, com as marcas.</param>
public sealed record OcorrenciaDeBusca(int Pagina, int Ordem, int OrdemNaPagina, int Posicao, TrechoMarcado Trecho);

/// <summary>Um trecho de texto sem marcadores embutidos: <see cref="Marcas"/> diz onde destacar (UI e acessibilidade nao precisam interpretar caracteres especiais).</summary>
/// <param name="Texto">Texto da janela (~60 caracteres de contexto mais a ocorrencia). Sem quebra de linha.</param>
/// <param name="Marcas">Intervalos a destacar, ordenados e sem sobreposicao; um termo da consulta que cai na janela tambem e marcado.</param>
/// <param name="IndiceDaMarcaPrincipal">Qual marca de <see cref="Marcas"/> e a ocorrencia desta linha.</param>
/// <param name="ComecaNoMeio">O texto continua antes do trecho (a tela pode mostrar reticencias).</param>
/// <param name="TerminaNoMeio">O texto continua depois do trecho.</param>
public sealed record TrechoMarcado(string Texto, IReadOnlyList<MarcaNoTrecho> Marcas, int IndiceDaMarcaPrincipal, bool ComecaNoMeio, bool TerminaNoMeio)
{
    // Igualdade pelo CONTEUDO (as marcas sao uma lista): dois trechos iguais sao iguais, para a tela e para os testes.
    public bool Equals(TrechoMarcado? outro) =>
        outro is not null && Texto == outro.Texto && IndiceDaMarcaPrincipal == outro.IndiceDaMarcaPrincipal && ComecaNoMeio == outro.ComecaNoMeio
        && TerminaNoMeio == outro.TerminaNoMeio && Marcas.SequenceEqual(outro.Marcas);

    public override int GetHashCode() => HashCode.Combine(Texto, IndiceDaMarcaPrincipal, Marcas.Count, ComecaNoMeio, TerminaNoMeio);
}

/// <summary>Intervalo [Inicio, Inicio + Tamanho) em <see cref="TrechoMarcado.Texto"/> (UTF-16; nunca no meio de um par substituto).</summary>
public readonly record struct MarcaNoTrecho(int Inicio, int Tamanho);

/// <summary>
/// O resultado de <see cref="IBuscarNoLivro"/>. Nunca e excecao: livro sem busca e consulta vazia tem estado proprio.
/// <see cref="TotalOcorrencias"/> e <see cref="TotalPaginas"/> sao do livro inteiro (o "7" de "3 de 7"), mesmo quando <see cref="Truncado"/>.
/// </summary>
public sealed record ResultadoBusca
{
    private static readonly IReadOnlyList<OcorrenciaDeBusca> SemOcorrencias = [];

    private ResultadoBusca(
        EstadoDaBusca estado, IReadOnlyList<OcorrenciaDeBusca> ocorrencias, int totalOcorrencias, int totalPaginas, bool truncado, bool consultaTruncada, IReadOnlyList<string> termos,
        CausaSemBusca? causaSemBusca, CausaDoIndice causaDoIndice, IReadOnlyList<ContagemDaPagina> ocorrenciasPorPagina, bool prefixoNoUltimoTermo, TextoDoLivro? texto)
    {
        Estado = estado;
        Ocorrencias = ocorrencias;
        TotalOcorrencias = totalOcorrencias;
        TotalPaginas = totalPaginas;
        Truncado = truncado;
        ConsultaTruncada = consultaTruncada;
        Termos = termos;
        CausaSemBusca = causaSemBusca;
        CausaDoIndice = causaDoIndice;
        OcorrenciasPorPagina = ocorrenciasPorPagina;
        PrefixoNoUltimoTermo = prefixoNoUltimoTermo;
        Texto = texto;
    }

    public EstadoDaBusca Estado { get; }

    /// <summary>Em ordem de pagina e posicao; no maximo o limite pedido.</summary>
    public IReadOnlyList<OcorrenciaDeBusca> Ocorrencias { get; }

    /// <summary>Todas as ocorrencias do livro (nao so as devolvidas).</summary>
    public int TotalOcorrencias { get; }

    /// <summary>Paginas do livro com ao menos uma ocorrencia.</summary>
    public int TotalPaginas { get; }

    /// <summary>Ha mais ocorrencias do que as devolvidas (o limite cortou a lista).</summary>
    public bool Truncado { get; }

    /// <summary>O TEXTO digitado foi cortado (200 caracteres ou 12 termos): a tela pode avisar que parte dele foi ignorada.</summary>
    public bool ConsultaTruncada { get; }

    /// <summary>Os termos normalizados da consulta (para o viewer contornar a pagina, ARCHITECTURE 3.8).</summary>
    public IReadOnlyList<string> Termos { get; }

    /// <summary>So em <see cref="EstadoDaBusca.LivroSemBusca"/>.</summary>
    public CausaSemBusca? CausaSemBusca { get; }

    /// <summary>Detalhe da falha de leitura (so quando <see cref="CausaSemBusca"/> e <see cref="Busca.CausaSemBusca.ExtracaoFalhou"/>); senao <see cref="Persistencia.CausaDoIndice.Nenhuma"/>.</summary>
    public CausaDoIndice CausaDoIndice { get; }

    /// <summary>
    /// A contagem de ocorrencias de CADA pagina do livro que tem ao menos uma (E5-4, a regua: um tique por pagina), em ordem de pagina. Cobre o livro inteiro mesmo quando a
    /// lista (<see cref="Ocorrencias"/>) e cortada no limite: <c>Sum(Ocorrencias) == TotalOcorrencias</c> e <c>Count == TotalPaginas</c>. Vazia fora de <see cref="EstadoDaBusca.Concluida"/>.
    /// </summary>
    public IReadOnlyList<ContagemDaPagina> OcorrenciasPorPagina { get; }

    /// <summary>
    /// O ultimo termo de <see cref="Termos"/> foi buscado como PREFIXO (so se o chamador pediu e o termo e palavra solta de 3 letras ou mais). O viewer precisa saber para
    /// contornar pela mesma regra do indice (R-B2). Falso fora de <see cref="EstadoDaBusca.Concluida"/>.
    /// </summary>
    public bool PrefixoNoUltimoTermo { get; }

    /// <summary>
    /// Quanto do livro tem texto (estado "parcial" do desenho, R-B3). Preenchido em <see cref="EstadoDaBusca.Concluida"/> quando o indice tem os contadores; nulo nos demais estados
    /// (o motivo de um livro sem busca ja esta em <see cref="CausaSemBusca"/>).
    /// </summary>
    public TextoDoLivro? Texto { get; }

    public static ResultadoBusca Vazia(bool consultaTruncada) =>
        new(EstadoDaBusca.ConsultaVazia, SemOcorrencias, 0, 0, false, consultaTruncada, [], null, CausaDoIndice.Nenhuma, [], false, null);

    public static ResultadoBusca SemBusca(CausaSemBusca causa, CausaDoIndice causaDoIndice, bool consultaTruncada) =>
        new(EstadoDaBusca.LivroSemBusca, SemOcorrencias, 0, 0, false, consultaTruncada, [], causa, causaDoIndice, [], false, null);

    public static ResultadoBusca Indisponivel(bool consultaTruncada) =>
        new(EstadoDaBusca.BancoIndisponivel, SemOcorrencias, 0, 0, false, consultaTruncada, [], null, CausaDoIndice.Nenhuma, [], false, null);

    public static ResultadoBusca Com(
        IReadOnlyList<OcorrenciaDeBusca> ocorrencias, int totalOcorrencias, int totalPaginas, bool consultaTruncada, IReadOnlyList<string> termos,
        IReadOnlyList<ContagemDaPagina>? ocorrenciasPorPagina = null, bool prefixoNoUltimoTermo = false, TextoDoLivro? texto = null) =>
        new(EstadoDaBusca.Concluida, ocorrencias, totalOcorrencias, totalPaginas, totalOcorrencias > ocorrencias.Count, consultaTruncada, termos, null, CausaDoIndice.Nenhuma,
            ocorrenciasPorPagina ?? [], prefixoNoUltimoTermo, texto);
}
