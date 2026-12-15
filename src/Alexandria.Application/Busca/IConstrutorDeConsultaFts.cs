namespace Alexandria.Application.Busca;

/// <summary>
/// Transforma o que o usuario digitou em uma <see cref="ConsultaFts"/> que o FTS5 nunca recusa (ARCHITECTURE 6.4, DATA-MODEL 4.3). PURO: sem banco, relogio
/// nem estado. NUNCA lanca, qualquer que seja o texto (nulo, NUL, emoji, substitutos soltos, 10.000 caracteres, operadores do FTS5).
/// </summary>
public interface IConstrutorDeConsultaFts
{
    /// <summary>Limite do texto digitado, em caracteres (UTF-16). O excedente e descartado e <see cref="ConsultaFts.Truncada"/> avisa.</summary>
    const int TamanhoMaximoDoTexto = 200;

    /// <summary>Limite de termos (uma frase entre aspas conta como um). O excedente e descartado e <see cref="ConsultaFts.Truncada"/> avisa.</summary>
    const int MaximoDeTermos = 12;

    /// <summary>Menor numero de letras/digitos do ultimo termo para ele virar prefixo (DATA-MODEL 4.3, item 5): prefixo curto e caro e ruidoso.</summary>
    const int MenorTermoComPrefixo = 3;

    /// <param name="textoDigitado">O que o usuario digitou. Aspas duplas fecham uma frase literal; o resto e separado por espaco.</param>
    /// <param name="prefixoNoUltimoTermo">
    /// Q-03: o ultimo termo (se for palavra solta de 3 ou mais letras) vira prefixo, para "informac" achar "informacao" enquanto o usuario digita.
    /// Falso por padrao: palavra exata.
    /// </param>
    ConsultaFts Construir(string? textoDigitado, bool prefixoNoUltimoTermo = false);
}
