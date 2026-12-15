using System.Globalization;
using System.Text;
using Alexandria.Application.Extracao;

namespace Alexandria.Application.Busca;

/// <summary>
/// Regras de ARCHITECTURE 6.4 e DATA-MODEL 4.3, nesta ordem:
/// <list type="number">
/// <item>Corta o texto em 200 caracteres (sem partir um par substituto); isso limita o trabalho da normalizacao a uma colagem enorme.</item>
/// <item>Normaliza com a MESMA funcao da indexacao (<see cref="INormalizadorDeTexto"/>, 4.6): NFC, ligaduras, hifen de quebra, controles (NUL inclusive) e
/// invisiveis saem, substitutos soltos saem, espacos repetidos viram um. Acento e caixa NAO sao tirados aqui: quem os ignora e o tokenizador do indice
/// (<c>unicode61 remove_diacritics 2</c>), dos dois lados.</item>
/// <item>Separa em termos: o que esta entre aspas duplas e UMA frase; o resto e separado por espaco. Aspas sem par fecham no fim do texto.</item>
/// <item>Corta cada termo em 200 caracteres DEPOIS de normalizar (ligaduras e afins expandem: 200 "ffi" viram 600 letras; o viewer so aceita termos de ate 200),
/// descarta o termo que o tokenizador reduziria a nada (so pontuacao), e para no 12o termo.</item>
/// <item>Cada termo vira uma string entre aspas duplas (aspas internas dobradas): operadores (AND, OR, NOT, NEAR), <c>*</c>, <c>^</c>, <c>:</c>, <c>-</c>,
/// parenteses e barra perdem o sentido. Termos em AND implicito. Prefixo (<c>*</c> FORA das aspas) so se pedido, so no ultimo termo, so se for palavra solta.</item>
/// </list>
/// </summary>
public sealed class ConstrutorDeConsultaFts : IConstrutorDeConsultaFts
{
    private readonly INormalizadorDeTexto _normalizador;

    public ConstrutorDeConsultaFts()
        : this(new NormalizadorDeTexto())
    {
    }

    public ConstrutorDeConsultaFts(INormalizadorDeTexto normalizador)
    {
        ArgumentNullException.ThrowIfNull(normalizador);
        _normalizador = normalizador;
    }

    public ConsultaFts Construir(string? textoDigitado, bool prefixoNoUltimoTermo = false)
    {
        if (string.IsNullOrEmpty(textoDigitado))
        {
            return ConsultaFts.Vazia;
        }

        var truncada = false;
        var texto = textoDigitado;
        if (texto.Length > IConstrutorDeConsultaFts.TamanhoMaximoDoTexto)
        {
            var corte = IConstrutorDeConsultaFts.TamanhoMaximoDoTexto;
            texto = texto[..(char.IsHighSurrogate(texto[corte - 1]) ? corte - 1 : corte)];
            truncada = true;
        }

        var termos = Separar(_normalizador.Normalizar(texto));
        var aproveitados = new List<Termo>(IConstrutorDeConsultaFts.MaximoDeTermos);
        foreach (var termoNormalizado in termos)
        {
            var termo = LimitarOTermo(termoNormalizado, ref truncada);
            if (!TemCaractereDeToken(termo.Texto))
            {
                continue;
            }

            if (aproveitados.Count == IConstrutorDeConsultaFts.MaximoDeTermos)
            {
                truncada = true;
                break;
            }

            aproveitados.Add(termo);
        }

        if (aproveitados.Count == 0)
        {
            return truncada ? new ConsultaFts(string.Empty, [], truncada: true, comPrefixo: false) : ConsultaFts.Vazia;
        }

        var ultimo = aproveitados[^1];
        var comPrefixo = prefixoNoUltimoTermo && !ultimo.EhFrase && ContarCaracteresDeToken(ultimo.Texto) >= IConstrutorDeConsultaFts.MenorTermoComPrefixo;

        var expressao = new StringBuilder();
        for (var i = 0; i < aproveitados.Count; i++)
        {
            if (i > 0)
            {
                expressao.Append(' ');
            }

            expressao.Append('"').Append(aproveitados[i].Texto.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
            if (comPrefixo && i == aproveitados.Count - 1)
            {
                expressao.Append('*');
            }
        }

        return new ConsultaFts(expressao.ToString(), [.. aproveitados.Select(t => t.Texto)], truncada, comPrefixo);
    }

    /// <summary>O termo ja normalizado no maximo de 200 caracteres (sem partir um par substituto); se cortou, a consulta e marcada como truncada.</summary>
    private static Termo LimitarOTermo(Termo termo, ref bool truncada)
    {
        var limite = IConstrutorDeConsultaFts.TamanhoMaximoDoTexto;
        if (termo.Texto.Length <= limite)
        {
            return termo;
        }

        truncada = true;
        var texto = termo.Texto[..(char.IsHighSurrogate(termo.Texto[limite - 1]) ? limite - 1 : limite)].TrimEnd();
        return termo with { Texto = texto };
    }

    /// <summary>Aspas duplas abrem e fecham frases; fora delas, o espaco separa. As proprias aspas nunca ficam no termo.</summary>
    private static List<Termo> Separar(string normalizado)
    {
        var termos = new List<Termo>();
        var atual = new StringBuilder();
        var dentroDeFrase = false;

        void Fechar(bool frase)
        {
            var texto = atual.ToString().Trim();
            atual.Clear();
            if (texto.Length > 0)
            {
                termos.Add(new Termo(texto, frase));
            }
        }

        foreach (var c in normalizado)
        {
            if (c == '"')
            {
                Fechar(dentroDeFrase);
                dentroDeFrase = !dentroDeFrase;
            }
            else if (char.IsWhiteSpace(c) && !dentroDeFrase)
            {
                Fechar(frase: false);
            }
            else
            {
                atual.Append(c);
            }
        }

        Fechar(dentroDeFrase);
        return termos;
    }

    /// <summary>Se o tokenizador (<c>unicode61</c>: letras, numeros e uso privado) ve ao menos um token no termo. Sem isso o termo nao tem o que achar.</summary>
    private static bool TemCaractereDeToken(string texto) => ContarCaracteresDeToken(texto) > 0;

    private static int ContarCaracteresDeToken(string texto)
    {
        var total = 0;
        foreach (var r in texto.EnumerateRunes())
        {
            switch (Rune.GetUnicodeCategory(r))
            {
                case UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                    or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber
                    or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber or UnicodeCategory.PrivateUse:
                    total++;
                    break;
            }
        }

        return total;
    }

    private readonly record struct Termo(string Texto, bool EhFrase);
}
