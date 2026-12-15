namespace Alexandria.Desktop.Viewer.Protocolo;

/// <summary>
/// Confere os valores de um comando antes de ele sair do host (o viewer confere de novo ao receber).
/// Devolve o motivo em texto tecnico sem dados do usuario, ou nulo se o comando e valido.
/// </summary>
public static class ValidadorDeComandos
{
    public static string? Validar(ComandoDoViewer comando) => comando switch
    {
        ComandoAbrir a => ValidarAbrir(a),
        ComandoFechar => null,
        ComandoIrParaPagina i => ValidarPagina(i.Pagina) ?? ValidarFracaoOpcional(i.Fracao),
        ComandoDefinirZoom z => ValidarZoom(z.Zoom),
        ComandoDefinirRotacao r => LimitesDoProtocolo.RotacoesValidas.Contains(r.Graus) ? null : "rotacao invalida",
        ComandoLimparSelecao => null,
        ComandoDefinirPreferencias => null,
        ComandoDefinirDestaques d => ValidarDestaques(d),
        ComandoAdicionarDestaque a => ValidarDestaque(a.Destaque),
        ComandoAtualizarDestaque a => ValidarDestaque(a.Destaque),
        ComandoRemoverDestaque r => r.Id == Guid.Empty ? "id de destaque invalido" : null,
        ComandoDefinirOcorrencias o => ValidarOcorrencias(o),
        ComandoLimparOcorrencias => null,
        null => "comando nulo",
        _ => "tipo de comando desconhecido",
    };

    /// <summary>Itens e retangulos dentro dos limites, sem id repetido. Cada item segue <see cref="ValidarDestaque"/>.</summary>
    public static string? ValidarDestaques(ComandoDefinirDestaques comando)
    {
        if (comando.Itens is null || comando.Itens.Count > LimitesDoProtocolo.DestaquesPorDefinicao)
        {
            return "destaques demais para uma mensagem";
        }

        var ids = new HashSet<Guid>();
        var retangulos = 0;
        foreach (var item in comando.Itens)
        {
            var motivo = ValidarDestaque(item);
            if (motivo is not null)
            {
                return motivo;
            }

            retangulos += item.Retangulos.Count;
            if (retangulos > LimitesDoProtocolo.RetangulosPorDefinicao)
            {
                return "retangulos demais para uma mensagem";
            }

            if (!ids.Add(item.Id))
            {
                return "id de destaque repetido";
            }
        }

        return null;
    }

    /// <summary>Id, pagina e 1 a 500 retangulos finitos em [0,1] com x0 &lt; x1 e y0 &lt; y1 (sem a tolerancia do dominio).</summary>
    public static string? ValidarDestaque(DestaqueNoViewer? item)
    {
        if (item is null || item.Id == Guid.Empty)
        {
            return "id de destaque invalido";
        }

        var pagina = ValidarPagina(item.Pagina);
        if (pagina is not null)
        {
            return pagina;
        }

        if (item.Retangulos is null || item.Retangulos.Count < 1 || item.Retangulos.Count > LimitesDoProtocolo.DestaqueRetangulosMaximos)
        {
            return "quantidade de retangulos do destaque fora da faixa";
        }

        foreach (var r in item.Retangulos)
        {
            if (!(DentroDeZeroEUm(r.X0) && DentroDeZeroEUm(r.Y0) && DentroDeZeroEUm(r.X1) && DentroDeZeroEUm(r.Y1)) || !(r.X0 < r.X1) || !(r.Y0 < r.Y1))
            {
                return "retangulo do destaque fora de 0 a 1";
            }
        }

        return null;
    }

    /// <summary>1 a 12 termos de 1 a 200 caracteres, sem controle, sem substituto solto e nao so de espacos; atual (se houver) com pagina e ordem na faixa.</summary>
    public static string? ValidarOcorrencias(ComandoDefinirOcorrencias comando)
    {
        if (comando.Termos is null || comando.Termos.Count < 1 || comando.Termos.Count > LimitesDoProtocolo.OcorrenciasTermosMaximos)
        {
            return "quantidade de termos fora da faixa";
        }

        foreach (var termo in comando.Termos)
        {
            if (string.IsNullOrWhiteSpace(termo) || termo.Length > LimitesDoProtocolo.OcorrenciaTermoMaximo || TextoInvalido(termo))
            {
                return "termo invalido";
            }
        }

        if (comando.Atual is { } atual)
        {
            return ValidarPagina(atual.Pagina)
                ?? (atual.OrdemNaPagina is >= 1 and <= LimitesDoProtocolo.OrdemNaPaginaMaxima ? null : "ordem na pagina fora da faixa");
        }

        return null;
    }

    /// <summary>Controle (C0, C1, DEL) ou substituto solto: nada disso vai ao viewer nem entra num JSON bem formado.</summary>
    private static bool TextoInvalido(string texto)
    {
        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (char.IsControl(c))
            {
                return true;
            }

            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= texto.Length || !char.IsLowSurrogate(texto[i + 1]))
                {
                    return true;
                }

                i++;
            }
            else if (char.IsLowSurrogate(c))
            {
                return true;
            }
        }

        return false;
    }

    private static bool DentroDeZeroEUm(double v) => double.IsFinite(v) && v >= 0 && v <= 1;

    public static string? ValidarZoom(ZoomDoViewer zoom)
    {
        if (!Enum.IsDefined(zoom.Modo))
        {
            return "modo de zoom desconhecido";
        }

        if (zoom.Modo == ModoDeZoomDoViewer.Fator)
        {
            return zoom.Valor is { } v && double.IsFinite(v) && v >= LimitesDoProtocolo.FatorDeZoomMinimo && v <= LimitesDoProtocolo.FatorDeZoomMaximo
                ? null
                : "fator de zoom fora de 0,5 a 4,0";
        }

        return zoom.Valor is null ? null : "modo de ajuste nao leva valor";
    }

    public static string? ValidarPagina(int pagina) =>
        pagina is >= 1 and <= LimitesDoProtocolo.PaginaMaxima ? null : "pagina fora da faixa";

    public static string? ValidarFracao(double fracao) =>
        double.IsFinite(fracao) && fracao >= 0 && fracao <= 1 ? null : "fracao fora de 0 a 1";

    private static string? ValidarFracaoOpcional(double? fracao) => fracao is { } f ? ValidarFracao(f) : null;

    private static string? ValidarAbrir(ComandoAbrir a) =>
        a.Url is null || !HostsDoViewer.UrlDeLivro().IsMatch(a.Url)
            ? "url do livro invalida"
            : ValidarPagina(a.PaginaInicial) ?? ValidarFracao(a.Fracao) ?? ValidarZoom(a.Zoom) ?? ValidarTitulo(a.Titulo);

    private static string? ValidarTitulo(string? titulo) =>
        titulo is null || titulo.Length <= LimitesDoProtocolo.TituloMaximo ? null : "titulo grande demais";
}
