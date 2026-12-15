using Alexandria.Domain;

namespace Alexandria.Application.Persistencia;

/// <summary>
/// Indice de texto dentro de uma <see cref="IUnidadeDeTrabalho"/> (ARCHITECTURE 2.7, DATA-MODEL 4). Cada operacao vale so se a unidade
/// for confirmada: cancelar, falhar ou nao confirmar desfaz tudo, e o livro nunca fica com o indice pela metade.
/// Falha esperada do banco lanca <see cref="FalhaDePersistenciaException"/>.
/// </summary>
public interface IIndiceTexto
{
    /// <summary>
    /// Troca TUDO o que o livro tem de indice, de uma vez: apaga as paginas antigas, grava as novas (ja normalizadas; o texto bruto nao e
    /// guardado, DATA-MODEL D7) e atualiza o estado e os contadores do arquivo do livro (index_state, pages_with_text, pages_failed,
    /// extractor, extractor_version, normalizer_version, indexed_at). Idempotente: repetir com as mesmas paginas deixa o banco igual.
    /// As paginas de um livro entram juntas e em ordem de pagina (o indice por faixa de rowid de DATA-MODEL 4.4 depende de cada livro ocupar
    /// uma faixa propria). Devolve false, sem alterar nada, se o livro nao existe.
    /// Lanca <see cref="ArgumentException"/> (defeito de quem chamou) se alguma pagina for repetida, estiver fora de 1 a total do livro,
    /// ou se o resumo for incoerente com as paginas (contagem de paginas com texto diferente da lista).
    /// </summary>
    Task<bool> SubstituirLivroAsync(LivroId id, IReadOnlyList<PaginaIndexada> paginas, ResumoDoIndice resumo, CancellationToken ct);

    /// <summary>
    /// Apaga o indice do livro e o devolve a <see cref="SituacaoTexto.NaoIndexado"/> (contadores e versoes nulos). Nao toca em destaques,
    /// notas, marcadores nem posicao. Devolve quantas paginas foram apagadas (0 se o livro nao existe ou ja estava sem indice).
    /// </summary>
    Task<int> RemoverLivroAsync(LivroId id, CancellationToken ct);
}

/// <summary>Uma pagina pronta para o indice: numero FISICO (1 a N) e o texto ja normalizado (ARCHITECTURE 4.6). So paginas com texto utilizavel entram.</summary>
public sealed record PaginaIndexada(int Pagina, string TextoNormalizado);

/// <summary>Por que o livro nao ficou totalmente indexado. Cada valor tem um codigo estavel em <c>book_file.index_error_code</c> (DATA-MODEL 2.4).</summary>
public enum CausaDoIndice
{
    /// <summary>Sem problema (Indexado, Parcial por pouco texto, ou escaneado: nada disso e erro).</summary>
    Nenhuma,

    /// <summary>O extrator caiu, travou ou saiu do protocolo mais vezes que o permitido (<c>extractor_crash</c>).</summary>
    ExtratorCaiu,

    /// <summary>Alguma pagina nao pode ser lida (<c>page_errors</c>).</summary>
    PaginasComErro,

    /// <summary>O PDF passou a exigir senha (<c>password_protected</c>).</summary>
    PdfComSenha,

    /// <summary>O PDF nao abre mais (<c>damaged</c>).</summary>
    PdfDanificado,

    /// <summary>O arquivo nao e mais um PDF (<c>not_a_pdf</c>).</summary>
    NaoEPdf,

    /// <summary>O arquivo esta vazio (<c>empty</c>).</summary>
    PdfVazio,

    /// <summary>Qualquer outra falha do extrator (<c>unexpected</c>).</summary>
    Inesperada,
}

/// <summary>
/// O que o livro guarda sobre o seu indice (colunas de <c>book_file</c>). <see cref="DetalheDaCausa"/> e um codigo curto (ex.: <c>extrator_caiu</c>),
/// nunca caminho nem texto de livro. As contagens, o extrator e as versoes so existem quando o texto foi lido ate o fim; numa falha do extrator
/// ficam nulos (nada foi indexado com aquela versao, entao o livro continua na fila de reindexacao, ARCHITECTURE 4.7).
/// </summary>
public sealed record ResumoDoIndice
{
    public SituacaoTexto Situacao { get; }
    public CausaDoIndice Causa { get; }
    public string? DetalheDaCausa { get; }
    public int? PaginasComTexto { get; }
    public int? PaginasFalhas { get; }
    public string? Extrator { get; }
    public string? VersaoDoExtrator { get; }
    public int? VersaoDoNormalizador { get; }
    public DateTimeOffset? IndexadoEm { get; }

    private ResumoDoIndice(
        SituacaoTexto situacao, CausaDoIndice causa, string? detalhe, int? comTexto, int? falhas,
        string? extrator, string? versaoDoExtrator, int? versaoDoNormalizador, DateTimeOffset? indexadoEm)
    {
        Situacao = situacao;
        Causa = causa;
        DetalheDaCausa = detalhe;
        PaginasComTexto = comTexto;
        PaginasFalhas = falhas;
        Extrator = extrator;
        VersaoDoExtrator = versaoDoExtrator;
        VersaoDoNormalizador = versaoDoNormalizador;
        IndexadoEm = indexadoEm;
    }

    /// <summary>Livro sem indice (estado inicial; tambem o resultado de <see cref="IIndiceTexto.RemoverLivroAsync"/>).</summary>
    public static ResumoDoIndice SemIndice { get; } = new(SituacaoTexto.NaoIndexado, CausaDoIndice.Nenhuma, null, null, null, null, null, null, null);

    /// <summary>O texto foi lido ate o fim e classificado. Aceita Ok, Parcial e SemCamadaDeTexto, e ExtracaoFalhou so se TODAS as paginas falharam.</summary>
    public static ResumoDoIndice Lido(
        SituacaoTexto situacao, int paginasComTexto, int paginasFalhas, string extrator, string versaoDoExtrator, int versaoDoNormalizador, DateTimeOffset indexadoEm)
    {
        if (situacao == SituacaoTexto.NaoIndexado)
        {
            throw new ArgumentException("Um texto lido ate o fim nao pode ser 'nao indexado'.", nameof(situacao));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(paginasComTexto);
        ArgumentOutOfRangeException.ThrowIfNegative(paginasFalhas);
        ArgumentException.ThrowIfNullOrWhiteSpace(extrator);
        ArgumentException.ThrowIfNullOrWhiteSpace(versaoDoExtrator);
        ArgumentOutOfRangeException.ThrowIfLessThan(versaoDoNormalizador, 1);

        if (paginasFalhas > 0 && situacao is SituacaoTexto.Ok or SituacaoTexto.SemCamadaDeTexto)
        {
            throw new ArgumentException("Livro 'ok' ou escaneado nao tem paginas com erro.", nameof(paginasFalhas));
        }

        var causa = paginasFalhas > 0 ? CausaDoIndice.PaginasComErro : CausaDoIndice.Nenhuma;
        if (situacao == SituacaoTexto.ExtracaoFalhou && causa == CausaDoIndice.Nenhuma)
        {
            throw new ArgumentException("Extracao falhou exige paginas com erro.", nameof(situacao));
        }

        return new ResumoDoIndice(
            situacao, causa, causa == CausaDoIndice.PaginasComErro ? "paginas_com_erro" : null, paginasComTexto, paginasFalhas,
            extrator, versaoDoExtrator, versaoDoNormalizador, indexadoEm);
    }

    /// <summary>O extrator nao conseguiu entregar o texto (queda, prazo, PDF que nao abre mais). Sem contagens nem versoes.</summary>
    public static ResumoDoIndice Falhou(CausaDoIndice causa, string detalhe)
    {
        if (causa is CausaDoIndice.Nenhuma or CausaDoIndice.PaginasComErro)
        {
            throw new ArgumentOutOfRangeException(nameof(causa), causa, "Falha do extrator exige uma causa propria.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(detalhe);
        return new ResumoDoIndice(SituacaoTexto.ExtracaoFalhou, causa, detalhe, null, null, null, null, null, null);
    }
}
