using System.Globalization;
using System.Text;
using Alexandria.Domain;

namespace Alexandria.Application.Extracao;

/// <summary>
/// Classificacao das paginas e do livro (ARCHITECTURE 4.4, 4.5 e 8.1). A pagina e avaliada em duas medidas independentes: quanto texto utilizavel ela tem
/// (letras e digitos do texto JA NORMALIZADO, igual a PoC-2) e se o texto cru parece lixo (proporcoes de U+FFFD, de controle e de nao-letras, medidas no texto CRU:
/// a normalizacao remove justamente esses caracteres e esconderia o sinal). Ordem de decisao:
/// <list type="number">
/// <item>Leitura falhou: <see cref="ClasseDaPagina.Falhou"/>.</item>
/// <item>Com caracteres visiveis suficientes para julgar e alguma proporcao fora do limiar: <see cref="ClasseDaPagina.Lixo"/>.</item>
/// <item>Menos letras e digitos que o minimo: <see cref="ClasseDaPagina.SuspeitaDeEscaneada"/> se a pagina tem imagem, senao <see cref="ClasseDaPagina.Vazia"/>.</item>
/// <item>Do contrario: <see cref="ClasseDaPagina.TextoBom"/>.</item>
/// </list>
/// Escaneado NAO e erro: nenhuma classe aqui interrompe a importacao.
/// </summary>
public sealed class ClassificadorDeTexto : IClassificadorDeTexto
{
    private readonly INormalizadorDeTexto _normalizador;
    private readonly LimiaresDeClassificacao _limiares;

    public ClassificadorDeTexto(INormalizadorDeTexto normalizador, LimiaresDeClassificacao? limiares = null)
    {
        _normalizador = normalizador ?? throw new ArgumentNullException(nameof(normalizador));
        _limiares = limiares ?? LimiaresDeClassificacao.Padrao;
        _limiares.Validar();
    }

    public AvaliacaoDaPagina AvaliarPagina(PaginaExtraida pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        if (pagina.Situacao == SituacaoDaLeituraDaPagina.Falhou)
        {
            return new AvaliacaoDaPagina(pagina.Numero, ClasseDaPagina.Falhou, string.Empty, 0, 0, 0, 0, 0);
        }

        var medidas = Medir(pagina.TextoBruto);
        var normalizado = _normalizador.Normalizar(pagina.TextoBruto);
        var letrasEDigitos = ContarLetrasEDigitos(normalizado);
        var classe = Decidir(pagina, medidas, letrasEDigitos);
        return new AvaliacaoDaPagina(
            pagina.Numero,
            classe,
            normalizado,
            letrasEDigitos,
            medidas.Visiveis,
            medidas.Proporcao(medidas.Substituicao),
            medidas.Proporcao(medidas.Controle),
            medidas.ProporcaoDeLetras());
    }

    public SituacaoTexto Classificar(IReadOnlyCollection<ClasseDaPagina> paginas)
    {
        ArgumentNullException.ThrowIfNull(paginas);
        if (paginas.Count == 0)
        {
            return SituacaoTexto.NaoIndexado;
        }

        var boas = paginas.Count(c => c == ClasseDaPagina.TextoBom);
        var falhas = paginas.Count(c => c == ClasseDaPagina.Falhou);
        var semTexto = paginas.Count - boas - falhas;

        if (boas == 0)
        {
            return falhas > 0 ? SituacaoTexto.ExtracaoFalhou : SituacaoTexto.SemCamadaDeTexto;
        }

        if (falhas > 0 || semTexto > paginas.Count * _limiares.ProporcaoDePaginasSemTextoParaParcial)
        {
            return SituacaoTexto.Parcial;
        }

        return SituacaoTexto.Ok;
    }

    private ClasseDaPagina Decidir(PaginaExtraida pagina, Medidas m, int letrasEDigitos)
    {
        var lixoPorCodigos = m.Visiveis >= _limiares.MinimoDeCaracteresParaJulgarLixo
            && (m.Proporcao(m.Substituicao) > _limiares.MaximoDeProporcaoDeSubstituicao
                || m.Proporcao(m.Controle) > _limiares.MaximoDeProporcaoDeControle);
        // Letras sobre o que nao e pontilhado: um sumario (titulo ......... pagina) tem ~15% de letras e e texto perfeito (calibrado nos 16 livros: 4 sumarios).
        var lixoPorSimbolos = m.SemPontilhado >= _limiares.MinimoDeCaracteresParaJulgarLixo
            && m.ProporcaoDeLetras() < _limiares.MinimoDeProporcaoDeLetrasEDigitos;
        if (lixoPorCodigos || lixoPorSimbolos)
        {
            return ClasseDaPagina.Lixo;
        }

        if (letrasEDigitos < _limiares.MinimoDeLetrasEDigitos)
        {
            return pagina.Indicadores.Imagens > 0 ? ClasseDaPagina.SuspeitaDeEscaneada : ClasseDaPagina.Vazia;
        }

        return ClasseDaPagina.TextoBom;
    }

    private static int ContarLetrasEDigitos(string texto)
    {
        var n = 0;
        foreach (var rune in texto.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>Uma varredura do texto CRU. Substitutos soltos aparecem como U+FFFD (assim o <c>EnumerateRunes</c> os entrega) e contam como substituicao.</summary>
    private static Medidas Medir(string texto)
    {
        int visiveis = 0, substituicao = 0, controle = 0, letrasEDigitos = 0, pontilhado = 0;
        foreach (var rune in texto.EnumerateRunes())
        {
            var v = rune.Value;
            if (Rune.IsWhiteSpace(rune) || EhMarcaOuInvisivelBenigno(v))
            {
                continue;
            }

            visiveis++;
            if (EhPontilhado(v))
            {
                pontilhado++;
            }

            if (v == 0xFFFD)
            {
                substituicao++;
                continue;
            }

            switch (Rune.GetUnicodeCategory(rune))
            {
                case UnicodeCategory.Control when v is < 0x91 or > 0x94: // C1 0x91 a 0x94 sao aspas (o normalizador as converte)
                case UnicodeCategory.PrivateUse:
                case UnicodeCategory.OtherNotAssigned:
                    controle++;
                    break;
            }

            if (Rune.IsLetterOrDigit(rune))
            {
                letrasEDigitos++;
            }
        }

        return new Medidas(visiveis, substituicao, controle, letrasEDigitos, visiveis - pontilhado);
    }

    /// <summary>Marcas de hifen de quebra do PDFium (U+FFFE, U+FFFF), hifen condicional e invisiveis que o normalizador remove: nao contam como caractere de conteudo.</summary>
    private static bool EhMarcaOuInvisivelBenigno(int v) => v is 0xFFFE or 0xFFFF or 0x00AD or 0x200B or 0x2060 or 0xFEFF;

    /// <summary>Caracteres de pontilhado/guia de sumario e linhas decorativas: ponto, reticencias, ponto medio, sublinhado e tracos.</summary>
    private static bool EhPontilhado(int v) => v is '.' or '_' or '-' or 0x2026 or 0x00B7 or 0x2022 or (>= 0x2010 and <= 0x2015) or 0x2212;

    private readonly record struct Medidas(int Visiveis, int Substituicao, int Controle, int LetrasEDigitos, int SemPontilhado)
    {
        public double Proporcao(int parte) => Visiveis == 0 ? 0 : (double)parte / Visiveis;

        /// <summary>Letras e digitos sobre os visiveis que NAO sao pontilhado (sem nada alem de pontilhado, 0).</summary>
        public double ProporcaoDeLetras() => SemPontilhado == 0 ? 0 : (double)LetrasEDigitos / SemPontilhado;
    }
}
