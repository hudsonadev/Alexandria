namespace Alexandria.Application.Extracao;

/// <summary>
/// Classe do texto de uma pagina (ARCHITECTURE 4.4). So <see cref="TextoBom"/> entra no indice. Pagina sem texto pesquisavel NAO e erro:
/// PDF escaneado e uma sequencia de paginas <see cref="SuspeitaDeEscaneada"/> e vira "sem texto pesquisavel", nao falha de importacao.
/// </summary>
public enum ClasseDaPagina
{
    /// <summary>Texto utilizavel: tem letras ou digitos suficientes e nenhum sinal de lixo.</summary>
    TextoBom,

    /// <summary>Sem texto utilizavel e sem imagem: pagina em branco ou so de graficos vetoriais.</summary>
    Vazia,

    /// <summary>Sem texto utilizavel, mas com imagem na pagina: tipico de pagina digitalizada sem camada de OCR.</summary>
    SuspeitaDeEscaneada,

    /// <summary>Tem caracteres, mas dominados por substituicao (U+FFFD), controle ou nao-letras: codificacao de fonte quebrada ou OCR ruim.</summary>
    Lixo,

    /// <summary>O extrator nao conseguiu ler a pagina.</summary>
    Falhou,
}
