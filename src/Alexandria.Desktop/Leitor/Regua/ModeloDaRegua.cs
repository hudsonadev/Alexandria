using System.Globalization;

namespace Alexandria.Desktop.Leitor.Regua;

/// <summary>O que a marca da régua representa (FLUXO: marcador tem forma de fita; destaque e nota, de losango). Só marcadores existem até o E4.</summary>
public enum TipoDeMarcaDaRegua
{
    Marcador,
    Destaque,
    Nota,
}

/// <summary>
/// Uma marca da régua. <see cref="Posicao"/> é a fração do livro em [0,1] (0 = primeira página, 1 = última), pronta para a tela
/// multiplicar pela largura útil do trilho. Sem tipo WPF.
/// </summary>
public sealed record MarcaDaRegua
{
    private const string Separador = " · ";

    public MarcaDaRegua(int pagina, TipoDeMarcaDaRegua tipo, double posicao)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pagina, 1);
        if (!double.IsFinite(posicao) || posicao < 0 || posicao > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(posicao), posicao, "Esperado valor em [0,1].");
        }

        Pagina = pagina;
        Tipo = tipo;
        Posicao = posicao;
    }

    public int Pagina { get; }

    public TipoDeMarcaDaRegua Tipo { get; }

    public double Posicao { get; }

    /// <summary>"Marcador", "Destaque" ou "Nota".</summary>
    public string Rotulo => Tipo switch
    {
        TipoDeMarcaDaRegua.Marcador => "Marcador",
        TipoDeMarcaDaRegua.Destaque => "Destaque",
        TipoDeMarcaDaRegua.Nota => "Nota",
        _ => throw new InvalidOperationException("Tipo de marca desconhecido."),
    };

    /// <summary>A dica ao passar o mouse ou focar a marca (FLUXO <c>leitor-regua-dica</c>): "p. 103 · Marcador · clique para ir".</summary>
    public string Dica => string.Create(CultureInfo.InvariantCulture, $"p. {Pagina}{Separador}{Rotulo}{Separador}clique para ir");

    /// <summary>Nome para leitor de tela (FLUXO, acessibilidade): "p. 103, Marcador". Enter na marca vai à página.</summary>
    public string NomeParaLeitorDeTela => string.Create(CultureInfo.InvariantCulture, $"p. {Pagina}, {Rotulo}");
}

/// <summary>
/// Modelo da régua do livro (E3-3), sem tipos WPF e imutável: a tela só desenha o que ele diz e lhe pergunta "que página é esta
/// coordenada?". O trilho vai da primeira página (posição 0) à última (posição 1): <c>posição = (página − 1) / (total − 1)</c>;
/// um livro de 1 página tem tudo em 0. Só conhece páginas físicas (índice do PDF, a partir de 1), nunca rótulos impressos.
/// </summary>
public sealed class ModeloDaRegua
{
    /// <summary>Régua sem livro (nada aberto): sem páginas, sem marcas, tudo em 0.</summary>
    public static ModeloDaRegua Vazia { get; } = new(0, 0, []);

    private ModeloDaRegua(int totalPaginas, int paginaAtual, IReadOnlyList<MarcaDaRegua> marcas, IReadOnlyList<double>? tiquesDaBusca = null)
    {
        TotalPaginas = totalPaginas;
        PaginaAtual = paginaAtual;
        Marcas = marcas;
        TiquesDaBusca = tiquesDaBusca ?? [];
    }

    /// <summary>
    /// Monta a régua. <paramref name="paginaAtual"/> fora de [1, total] é presa a esse intervalo (o leitor passa 0 enquanto abre).
    /// Marcas com página fora do livro (arquivo trocado, DATA-MODEL 7.5) são ignoradas; marcas repetidas (mesma página e tipo)
    /// viram uma. Ordem: página crescente e, na mesma página, marcador, destaque, nota.
    /// </summary>
    public static ModeloDaRegua Criar(int totalPaginas, int paginaAtual, IEnumerable<(int Pagina, TipoDeMarcaDaRegua Tipo)> marcas, IEnumerable<int>? paginasDaBusca = null)
    {
        ArgumentNullException.ThrowIfNull(marcas);
        ArgumentOutOfRangeException.ThrowIfNegative(totalPaginas);
        if (totalPaginas == 0)
        {
            return Vazia;
        }

        var lista = marcas
            .Where(m => m.Pagina >= 1 && m.Pagina <= totalPaginas)
            .Distinct()
            .OrderBy(m => m.Pagina)
            .ThenBy(m => m.Tipo)
            .Select(m => new MarcaDaRegua(m.Pagina, m.Tipo, PosicaoDaPagina(totalPaginas, m.Pagina)))
            .ToList();
        // Tiques da busca (E5-4): um por pagina com ocorrencia, de TODAS as paginas do livro (nao so as da lista). Fora do livro e repetidas sao ignoradas.
        var tiques = paginasDaBusca?
            .Where(p => p >= 1 && p <= totalPaginas)
            .Distinct()
            .Order()
            .Select(p => PosicaoDaPagina(totalPaginas, p))
            .ToList();
        return new ModeloDaRegua(totalPaginas, Math.Clamp(paginaAtual, 1, totalPaginas), lista, tiques);
    }

    /// <summary>
    /// Posicoes [0,1] dos tiques da busca (1 px, tinta2, abaixo do trilho): um por pagina que tem a palavra, em ordem. Vazio sem busca. Nao sao marcas do usuario: nao
    /// recebem foco, clique nem dica (a posicao se muda pelo clique no trilho, como sempre).
    /// </summary>
    public IReadOnlyList<double> TiquesDaBusca { get; }

    public int TotalPaginas { get; }

    /// <summary>A página em leitura, entre 1 e o total (0 só na régua vazia).</summary>
    public int PaginaAtual { get; }

    /// <summary>As marcas, da primeira página à última.</summary>
    public IReadOnlyList<MarcaDaRegua> Marcas { get; }

    /// <summary>Onde o indicador de posição fica no trilho, em [0,1]. Também é o quanto do trilho está "lido" (a parte preenchida).</summary>
    public double PosicaoAtual => PosicaoDaPagina(PaginaAtual);

    /// <summary>A página em leitura tem alguma marca (o quadrado de posição fica cheio de ouro; LEITOR-ERROS 5).</summary>
    public bool PaginaAtualMarcada => Marcas.Any(m => m.Pagina == PaginaAtual);

    /// <summary>"Posição: página 112 de 340" (nome acessível da régua), com ", marcada" quando a página tem marca.</summary>
    public string NomeParaLeitorDeTela => string.Create(CultureInfo.InvariantCulture, $"Posição: página {PaginaAtual} de {TotalPaginas}") + (PaginaAtualMarcada ? ", marcada" : string.Empty);

    /// <summary>Posição no trilho de uma página (presa a [1, total]). Régua vazia devolve 0.</summary>
    public double PosicaoDaPagina(int pagina) =>
        TotalPaginas == 0 ? 0 : PosicaoDaPagina(TotalPaginas, Math.Clamp(pagina, 1, TotalPaginas));

    /// <summary>
    /// Hit-test: a página que corresponde a uma coordenada NORMALIZADA do trilho (0 = ponta esquerda, 1 = ponta direita; a tela divide
    /// o x do mouse pela largura útil). Valores fora de [0,1] (mouse capturado fora do trilho) são presos às pontas. É o inverso de
    /// <see cref="PosicaoDaPagina(int)"/>: ida e volta devolvem a mesma página. Régua vazia devolve 0 (nada a que ir).
    /// </summary>
    public int PaginaNaPosicao(double posicao)
    {
        if (double.IsNaN(posicao))
        {
            throw new ArgumentOutOfRangeException(nameof(posicao), "A coordenada não é um número.");
        }

        if (TotalPaginas == 0)
        {
            return 0;
        }

        var presa = Math.Clamp(posicao, 0d, 1d);
        return (int)Math.Round(presa * (TotalPaginas - 1), MidpointRounding.AwayFromZero) + 1;
    }

    /// <summary>
    /// A marca sob a coordenada (hit-test das marcas, para a dica e o clique): a mais próxima dentro de <paramref name="tolerancia"/>
    /// (fração do trilho; a tela converte "6 px" em fração). Empate fica com a página menor. Nenhuma perto devolve nulo.
    /// </summary>
    public MarcaDaRegua? MarcaNaPosicao(double posicao, double tolerancia)
    {
        if (double.IsNaN(posicao))
        {
            throw new ArgumentOutOfRangeException(nameof(posicao), "A coordenada não é um número.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(tolerancia);
        MarcaDaRegua? melhor = null;
        var menor = double.MaxValue;
        foreach (var marca in Marcas)
        {
            var distancia = Math.Abs(marca.Posicao - posicao);
            if (distancia <= tolerancia && distancia < menor)
            {
                melhor = marca;
                menor = distancia;
            }
        }

        return melhor;
    }

    private static double PosicaoDaPagina(int total, int pagina) => total <= 1 ? 0 : (pagina - 1) / (double)(total - 1);
}
