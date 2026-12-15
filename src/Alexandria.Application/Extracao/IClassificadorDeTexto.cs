using Alexandria.Domain;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Resultado da avaliacao de uma pagina: a classe, o texto ja normalizado e os numeros que levaram a classe (para teste, log e calibragem).
/// <see cref="TextoNormalizado"/> e vazio quando a pagina falhou.
/// </summary>
public sealed record AvaliacaoDaPagina(
    int Numero,
    ClasseDaPagina Classe,
    string TextoNormalizado,
    int LetrasEDigitos,
    int CaracteresVisiveis,
    double ProporcaoDeSubstituicao,
    double ProporcaoDeControle,
    double ProporcaoDeLetrasEDigitos)
{
    /// <summary>So texto bom vai ao indice.</summary>
    public bool Indexavel => Classe == ClasseDaPagina.TextoBom;
}

/// <summary>Classificacao por pagina e do livro inteiro (ARCHITECTURE 4.4, 4.5 e 8.1). Pura.</summary>
public interface IClassificadorDeTexto
{
    /// <summary>Normaliza o texto da pagina e decide a classe. Nunca lanca por conteudo.</summary>
    AvaliacaoDaPagina AvaliarPagina(PaginaExtraida pagina);

    /// <summary>
    /// Situacao do texto do livro a partir das classes de TODAS as suas paginas: <c>Ok</c>, <c>Parcial</c> (mais de 50% sem texto utilizavel, ou alguma
    /// pagina que falhou), <c>SemCamadaDeTexto</c> (nenhuma pagina utilizavel; escaneado NAO e erro) e <c>ExtracaoFalhou</c> (nenhuma utilizavel e alguma falhou).
    /// Lista vazia = <c>NaoIndexado</c>.
    /// </summary>
    SituacaoTexto Classificar(IReadOnlyCollection<ClasseDaPagina> paginas);
}
