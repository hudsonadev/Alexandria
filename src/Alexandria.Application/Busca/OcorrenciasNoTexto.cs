namespace Alexandria.Application.Busca;

/// <summary>
/// O que o <c>highlight()</c> do FTS5 devolve (o texto da pagina com <see cref="Inicio"/> e <see cref="Fim"/> em volta de cada ocorrencia) vira texto limpo mais
/// intervalos, e cada intervalo vira uma janela de ~60 caracteres. PURO. Os marcadores sao caracteres de controle que o normalizador da indexacao
/// remove de todo texto (4.6), entao nao colidem com o conteudo; se vierem fora de par (banco adulterado), os soltos sao ignorados.
/// </summary>
public static class OcorrenciasNoTexto
{
    /// <summary>Abre uma ocorrencia (U+0002, como no DATA-MODEL 4.4).</summary>
    public const char Inicio = '\u0002';

    /// <summary>Fecha uma ocorrencia (U+0003).</summary>
    public const char Fim = '\u0003';

    /// <summary>Contexto de cada lado da ocorrencia, em caracteres: janela total ~60 mais a propria ocorrencia.</summary>
    public const int ContextoDeCadaLado = 30;

    /// <summary>Folga para recuar o corte ate o espaco mais proximo (evita partir a palavra).</summary>
    private const int FolgaParaAcharEspaco = 10;

    /// <summary>Texto sem os marcadores e a posicao de cada ocorrencia nele.</summary>
    public static (string Texto, IReadOnlyList<MarcaNoTrecho> Marcas) Separar(string? marcado)
    {
        if (string.IsNullOrEmpty(marcado))
        {
            return (string.Empty, []);
        }

        var texto = new System.Text.StringBuilder(marcado.Length);
        var marcas = new List<MarcaNoTrecho>();
        var inicioAberto = -1;
        foreach (var c in marcado)
        {
            switch (c)
            {
                case Inicio:
                    inicioAberto = texto.Length;
                    break;
                case Fim:
                    if (inicioAberto >= 0 && texto.Length > inicioAberto)
                    {
                        marcas.Add(new MarcaNoTrecho(inicioAberto, texto.Length - inicioAberto));
                    }

                    inicioAberto = -1;
                    break;
                default:
                    texto.Append(c);
                    break;
            }
        }

        return (texto.ToString(), marcas);
    }

    /// <summary>
    /// A janela em volta da ocorrencia <paramref name="indice"/>: ate <see cref="ContextoDeCadaLado"/> caracteres de cada lado, recuada ate o espaco mais proximo
    /// (ate 10 caracteres) para nao partir palavra, nunca no meio de um par substituto, sempre com a ocorrencia inteira. As outras ocorrencias que caem na
    /// janela entram como marcas (cortadas na borda, se for o caso).
    /// </summary>
    public static TrechoMarcado Janela(string texto, IReadOnlyList<MarcaNoTrecho> marcas, int indice)
    {
        ArgumentNullException.ThrowIfNull(texto);
        ArgumentNullException.ThrowIfNull(marcas);
        var principal = marcas[indice];
        var inicio = Math.Max(0, principal.Inicio - ContextoDeCadaLado);
        var fim = Math.Min(texto.Length, principal.Inicio + principal.Tamanho + ContextoDeCadaLado);

        if (inicio > 0)
        {
            inicio = AvancarAteEspaco(texto, inicio, principal.Inicio);
        }

        if (fim < texto.Length)
        {
            fim = RecuarAteEspaco(texto, fim, principal.Inicio + principal.Tamanho);
        }

        // Sem espaco nas pontas (a ocorrencia nunca comeca nem termina em espaco, entao o aparo nao a atinge).
        while (inicio < principal.Inicio && char.IsWhiteSpace(texto[inicio]))
        {
            inicio++;
        }

        while (fim > principal.Inicio + principal.Tamanho && char.IsWhiteSpace(texto[fim - 1]))
        {
            fim--;
        }

        var recorte = texto[inicio..fim];
        var recortadas = new List<MarcaNoTrecho>();
        var principalNoRecorte = -1;
        for (var i = 0; i < marcas.Count; i++)
        {
            var marca = marcas[i];
            var de = Math.Max(marca.Inicio, inicio);
            var ate = Math.Min(marca.Inicio + marca.Tamanho, fim);
            if (ate <= de)
            {
                continue;
            }

            if (i == indice)
            {
                principalNoRecorte = recortadas.Count;
            }

            recortadas.Add(new MarcaNoTrecho(de - inicio, ate - de));
        }

        return new TrechoMarcado(recorte, recortadas, principalNoRecorte, ComecaNoMeio: inicio > 0, TerminaNoMeio: fim < texto.Length);
    }

    /// <summary>O primeiro corte a partir de <paramref name="inicio"/> que cai logo depois de um espaco; sem espaco na folga, so evita partir par substituto.</summary>
    private static int AvancarAteEspaco(string texto, int inicio, int limite)
    {
        if (char.IsWhiteSpace(texto[inicio - 1]))
        {
            return inicio;
        }

        var teto = Math.Min(inicio + FolgaParaAcharEspaco, limite);
        for (var i = inicio; i < teto; i++)
        {
            if (char.IsWhiteSpace(texto[i]))
            {
                return i + 1;
            }
        }

        return char.IsLowSurrogate(texto[inicio]) ? inicio + 1 : inicio;
    }

    /// <summary>O ultimo corte ate <paramref name="fim"/> que cai logo antes de um espaco; sem espaco na folga, so evita partir par substituto.</summary>
    private static int RecuarAteEspaco(string texto, int fim, int limite)
    {
        if (char.IsWhiteSpace(texto[fim]))
        {
            return fim;
        }

        var piso = Math.Max(fim - FolgaParaAcharEspaco, limite);
        for (var i = fim; i > piso; i--)
        {
            if (char.IsWhiteSpace(texto[i - 1]))
            {
                return i - 1;
            }
        }

        return char.IsHighSurrogate(texto[fim - 1]) ? fim - 1 : fim;
    }
}
