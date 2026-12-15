using System.Text;
using System.Text.RegularExpressions;
using Alexandria.Application.Extracao;
using Alexandria.Domain;

namespace Alexandria.Application.Catalogo.Metadados;

/// <summary>
/// Heuristica de titulo e autor da importacao (ARCHITECTURE 4.2, DEC-006). Funcao pura: sem E/S, sem relogio.
/// Usa o Title/Author do PDF quando parecem de gente e cai para o nome do arquivo quando o Title e lixo comum
/// (vazio, placeholder de programa, "Microsoft Word - x.docx", nome de arquivo, caminho, so numero/id, nome de programa,
/// grande demais, texto que nao decodificou, sobra de modelo). O autor so vale quando o titulo do PDF tambem vale.
/// Nunca inventa acento nem reescreve um titulo bom alem de espacos e NFC.
/// </summary>
public static class HeuristicaDeMetadados
{
    /// <summary>Limite de titulo e autor, em caracteres (ARCHITECTURE 4.2; <c>book.title</c> e texto livre, o limite e do app).</summary>
    public const int TamanhoMaximo = 500;

    public const string TituloQuandoNaoHaNome = "Sem título";

    private const RegexOptions Opcoes = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

    // Todas as expressoes abaixo rodam sobre a chave normalizada (minusculas, sem acento, espacos colapsados) ou sobre o texto
    // higienizado, conforme indicado. NonBacktracking: tempo linear mesmo para 10 mil caracteres hostis.
    private static readonly string Extensoes =
        "doc|docx|docm|dot|dotx|pdf|indd|odt|rtf|txt|tex|ps|psd|qxd|qxp|pub|wps|tmp|xls|xlsx|ppt|pptx|htm|html|xml|epub|mobi|jpg|jpeg|png|tif|tiff|dll|exe";

    private static readonly Regex TerminaEmExtensao = new($@"\.({Extensoes})$", Opcoes);

    private static readonly Regex CaminhoOuUrl = new(@"^[A-Za-z]:[\\/]|^\\\\|\\|^[A-Za-z][A-Za-z0-9+.\-]*://|^/|^\.{1,2}/|^~/", Opcoes);

    /// <summary>Titulo que e so um numero de ate 4 digitos sem zero a esquerda: "1984", "2001", "451" (calibracao: "1984" e titulo de verdade).</summary>
    private static readonly Regex NumeroCurto = new(@"^[1-9][0-9]{0,3}$", Opcoes);

    private static readonly Regex IdentificadorHexadecimal = new(@"^[0-9a-f]{16,}$", Opcoes);

    private static readonly Regex Placeholder = new(
        @"^(untitled|sem titulo|document|documento|novo documento|new document|nome do documento|document name|doc|title|titulo|"
        + @"no title|unknown|desconhecido|desconhecida|null|none|undefined|default)([ _\-]*\d+)?$", Opcoes);

    /// <summary>Sobra de modelo: "Modelo PageMaker", "Template Word". Sozinho ou com programa; "Modelo Atomico" nao casa.</summary>
    private static readonly Regex SobraDeModelo = new(
        @"^(modelo|template|plantilla)( (pagemaker|word|excel|powerpoint|indesign|quark|publisher|writer))?([ _\-]*\d+)?$", Opcoes);

    private static readonly Regex OfficeComTraco = new(
        @"^microsoft (word|excel|powerpoint|publisher|visio|access|project|outlook|office) - ", Opcoes);

    private static readonly Regex NomeDePrograma = new(
        @"^(microsoft (word|excel|powerpoint|publisher|visio|access|project|outlook|office|office word)|acrobat distiller|acrobat pdfmaker|"
        + @"adobe acrobat( pro)?|adobe pdf library|adobe indesign|indesign|adobe illustrator|adobe photoshop|pscript5|pdfcreator|cutepdf( writer)?|"
        + @"dopdf|pdf24( creator)?|foxit (reader|phantompdf|pdf creator)|openoffice(\.org)?|libreoffice( writer)?|pdftex|xetex|luatex|latex|"
        + @"calibre|ghostscript|scribus|quartz pdfcontext|skia/pdf|microsoft print to pdf|print to pdf|google docs|wps (office|writer)|"
        + @"abbyy finereader|finereader|canva|pdfsharp|itext|itextsharp|reportlab pdf library|tcpdf|dompdf|wkhtmltopdf|pdf)"
        + @"([ _\-]*(version|versao|v|cs|m)?[ ]*\d[\d.]*)*$", Opcoes);

    /// <summary>Site ou e-mail no lugar do autor: URL, dominio, "@". Pega "baixelivros.com.br" e "www.x.com".</summary>
    private static readonly Regex AutorDeSite = new(@"(^|[ /])www\.|https?:|@|\.(com|net|org|info|br)( |$)", Opcoes);

    private static readonly Regex AutorPlaceholder = new(
        @"^(baixe livros|baixelivros|microsoft|adobe|unknown|desconhecido|desconhecida|admin|administrator|administrador|user|usuario|owner|proprietario|autor|author|default|null|none|"
        + @"undefined|n/a|na|nome|name|windows user|pc|computer|root|guest|convidado)([ _\-]*\d+)?$", Opcoes);

    // ------------------------------------------------------------------------------------------------------------- entrada

    /// <summary>
    /// Titulo, autor e fonte do livro. <paramref name="pdf"/> pode ser nulo (o extrator nao trouxe metadados);
    /// <paramref name="caminhoOrigem"/> e o caminho do arquivo que o gestor escolheu (so o nome e usado).
    /// </summary>
    public static MetadadosResolvidos Resolver(MetadadosPdf? pdf, string caminhoOrigem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoOrigem);

        // O PDF e uma unidade: se o titulo e lixo (modelo, programa, vazio), o autor da mesma ficha tambem nao e de confianca
        // (calibracao: titulo de modelo vinha com autor do modelo). Assim a fonte "pdf" quer dizer "titulo E autor vieram do PDF".
        if (TituloConfiavel(pdf?.Titulo) is { } doPdf)
        {
            return new MetadadosResolvidos(doPdf, AutorConfiavel(pdf?.Autor), FonteDosMetadados.Pdf);
        }

        return new MetadadosResolvidos(TituloDoNomeDoArquivo(caminhoOrigem), null, FonteDosMetadados.NomeDoArquivo);
    }

    // ------------------------------------------------------------------------------------------------------------- titulo

    private static string? TituloConfiavel(string? bruto)
    {
        var limpo = HigieneDeTexto.Higienizar(bruto);
        return limpo.Suspeito || EhLixo(limpo.Texto) ? null : limpo.Texto;
    }

    private static bool EhLixo(string texto)
    {
        if (texto.Length == 0 || texto.Length > TamanhoMaximo)
        {
            return true;
        }

        if (!TemLetra(texto))
        {
            // So numero/pontuacao: lixo ("...", "20190312", "0001234"), exceto titulo-numero curto sem zero a esquerda ("1984", "451").
            return !NumeroCurto.IsMatch(texto);
        }

        var chave = TextoDeBusca.Normalizar(texto);
        return TerminaEmExtensao.IsMatch(chave)
            || CaminhoOuUrl.IsMatch(texto)
            || ParecePalavraDeArquivo(texto)
            || EhIdentificadorHexadecimal(chave)
            || Placeholder.IsMatch(chave)
            || SobraDeModelo.IsMatch(chave)
            || OfficeComTraco.IsMatch(chave)
            || NomeDePrograma.IsMatch(chave);
    }

    /// <summary>MD5, SHA, GUID (com ou sem hifens e chaves): 16+ digitos hexadecimais, com ao menos um algarismo (so letras a-f nao e id).</summary>
    private static bool EhIdentificadorHexadecimal(string chave)
    {
        var semSeparadores = chave.Replace("-", "").Replace("{", "").Replace("}", "");
        return IdentificadorHexadecimal.IsMatch(semSeparadores) && semSeparadores.Any(char.IsAsciiDigit);
    }

    /// <summary>"dom_casmurro": uma palavra so, com sublinhado, e nome de arquivo e nao titulo (o nome limpo e melhor).</summary>
    private static bool ParecePalavraDeArquivo(string texto) => texto.Contains('_') && !texto.Any(char.IsWhiteSpace);

    private static bool TemLetra(string texto) => texto.EnumerateRunes().Any(Rune.IsLetter);

    // ------------------------------------------------------------------------------------------------------------- autor

    private static string? AutorConfiavel(string? bruto)
    {
        var limpo = HigieneDeTexto.Higienizar(bruto);
        if (limpo.Suspeito || EhLixo(limpo.Texto))
        {
            return null;
        }

        var chave = TextoDeBusca.Normalizar(limpo.Texto);
        return AutorPlaceholder.IsMatch(chave) || AutorDeSite.IsMatch(chave) ? null : limpo.Texto;
    }

    // ------------------------------------------------------------------------------------------------------------- nome do arquivo

    private static string TituloDoNomeDoArquivo(string caminhoOrigem)
    {
        var nome = caminhoOrigem[(caminhoOrigem.LastIndexOfAny(['\\', '/']) + 1)..];
        nome = SemExtensoes(nome).Replace('_', ' ');

        var legivel = HigieneDeTexto.Higienizar(HifenParaEspaco(nome)).Texto;
        legivel = HigieneDeTexto.Truncar(legivel, TamanhoMaximo);
        if (!legivel.EnumerateRunes().Any(Rune.IsLetterOrDigit))
        {
            return TituloQuandoNaoHaNome;
        }

        return PrimeiraLetraMaiuscula(legivel);
    }

    /// <summary>Tira ".pdf" e, se houver, as extensoes de documento antes dele ("livro.docx.pdf" vira "livro").</summary>
    private static string SemExtensoes(string nome)
    {
        var atual = nome;
        while (true)
        {
            var corte = atual.LastIndexOf('.');
            if (corte < 0 || !TerminaEmExtensao.IsMatch(atual.ToLowerInvariant()))
            {
                return atual;
            }

            atual = atual[..corte];
        }
    }

    /// <summary>
    /// "-" vira espaco, exceto o separador " - " (hifen com espaco dos dois lados), que e a forma comum de
    /// "Autor - Titulo" e perderia o sentido: "Machado_-_Dom-Casmurro" vira "Machado - Dom Casmurro".
    /// </summary>
    private static string HifenParaEspaco(string texto)
    {
        var saida = new StringBuilder(texto.Length);
        for (var i = 0; i < texto.Length; i++)
        {
            var separador = texto[i] == '-'
                && i > 0 && char.IsWhiteSpace(texto[i - 1])
                && i < texto.Length - 1 && char.IsWhiteSpace(texto[i + 1]);
            saida.Append(texto[i] == '-' && !separador ? ' ' : texto[i]);
        }

        return saida.ToString();
    }

    /// <summary>
    /// Capitalizacao conservadora: so quando nao ha nenhuma letra maiuscula ("dom casmurro" vira "Dom casmurro").
    /// MAIUSCULAS, mistura ("iPhone") e titulos ja capitalizados nao sao tocados; nada de "Title Case" (as regras de
    /// artigos e preposicoes mudam de idioma para idioma). Nunca acrescenta acento.
    /// </summary>
    private static string PrimeiraLetraMaiuscula(string texto)
    {
        var simbolos = texto.EnumerateRunes().ToList();
        var temMaiuscula = simbolos.Any(s => Rune.IsUpper(s) || Rune.GetUnicodeCategory(s) == System.Globalization.UnicodeCategory.TitlecaseLetter);
        if (temMaiuscula || !Rune.IsLetter(simbolos[0]))
        {
            return texto;
        }

        return Rune.ToUpperInvariant(simbolos[0]).ToString() + texto[simbolos[0].Utf16SequenceLength..];
    }
}
