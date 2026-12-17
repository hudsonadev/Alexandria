using System.Globalization;
using System.Text;
using System.Text.Json;
using Alexandria.Domain;

namespace Alexandria.Desktop.Viewer.Protocolo;

/// <summary>Por que uma mensagem do viewer foi descartada. Nunca carrega o conteudo da mensagem (vai para o log).</summary>
public enum MotivoDeRejeicao
{
    MensagemGrandeDemais,
    JsonInvalido,
    NaoEObjeto,
    VersaoDesconhecida,
    TipoDesconhecido,
    IdInvalido,
    CampoAusente,
    CampoDesconhecido,
    CampoDuplicado,
    TipoDeCampoInvalido,
    ValorForaDaFaixa,
}

/// <summary>Resultado da leitura de uma mensagem: ou um evento valido, ou o motivo (e o tipo, se for um dos conhecidos).</summary>
public sealed record LeituraDeEvento
{
    private LeituraDeEvento(EventoDoViewer? evento, MotivoDeRejeicao? motivo, string? tipoConhecido)
    {
        Evento = evento;
        Motivo = motivo;
        TipoConhecido = tipoConhecido;
    }

    public EventoDoViewer? Evento { get; }

    public MotivoDeRejeicao? Motivo { get; }

    /// <summary>Tipo da mensagem, so quando pertence ao conjunto conhecido (seguro para log; texto arbitrario nunca entra aqui).</summary>
    public string? TipoConhecido { get; }

    public bool Valida => Evento is not null;

    public static LeituraDeEvento Aceita(EventoDoViewer evento) => new(evento, null, evento.Tipo);

    public static LeituraDeEvento Rejeitada(MotivoDeRejeicao motivo, string? tipoConhecido = null) => new(null, motivo, tipoConhecido);
}

/// <summary>
/// Valida e converte uma mensagem recebida do viewer (ARCHITECTURE 3.2, "Validacao no host"): tamanho, JSON, versao,
/// tipo conhecido, campos exatos (sem campo faltando, sobrando ou repetido), tipo e faixa de cada valor.
/// O viewer e uma pagina web: pode estar comprometido ou com defeito, entao nada aqui confia no que chega.
/// Qualquer violacao devolve <see cref="LeituraDeEvento.Rejeitada"/>; nunca lanca por causa do conteudo.
/// </summary>
public static class LeitorDeEventos
{
    private static readonly JsonDocumentOptions OpcoesDoJson = new()
    {
        MaxDepth = LimitesDoProtocolo.ProfundidadeMaximaDoJson,
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
    };

    private static readonly HashSet<string> TiposConhecidos =
        ["pronto", "documentoAberto", "erroDocumento", "posicaoRestaurada", "posicaoMudou", "selecaoMudou", "acaoSelecao", "destaqueClicado", "pinoClicado", "ocorrenciaMarcada", "menuDaPagina", "atalho", "fechado", "diagnostico"];

    public static LeituraDeEvento Ler(string? json)
    {
        string? tipoConhecido = null;
        try
        {
            if (json is null || json.Length > LimitesDoProtocolo.TamanhoMaximoDaMensagemEmBytes
                || Encoding.UTF8.GetByteCount(json) > LimitesDoProtocolo.TamanhoMaximoDaMensagemEmBytes)
            {
                return LeituraDeEvento.Rejeitada(MotivoDeRejeicao.MensagemGrandeDemais);
            }

            using var documento = JsonDocument.Parse(json, OpcoesDoJson);
            var raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
            {
                return LeituraDeEvento.Rejeitada(MotivoDeRejeicao.NaoEObjeto);
            }

            var envelope = new ObjetoEstrito(raiz);
            envelope.SoPermite("v", "tipo", "id", "dados");
            if (envelope.Inteiro("v", 0, int.MaxValue) != LimitesDoProtocolo.Versao)
            {
                throw new Rejeicao(MotivoDeRejeicao.VersaoDesconhecida);
            }

            var tipo = envelope.Texto("tipo", 32);
            if (!TiposConhecidos.Contains(tipo))
            {
                throw new Rejeicao(MotivoDeRejeicao.TipoDesconhecido);
            }

            tipoConhecido = tipo;
            string? id = null;
            if (envelope.Tem("id"))
            {
                id = envelope.Texto("id", LimitesDoProtocolo.TamanhoMaximoDoId);
                if (!ValidadorDeId.Valido(id))
                {
                    throw new Rejeicao(MotivoDeRejeicao.IdInvalido);
                }
            }

            var dados = tipo == "fechado" && !envelope.Tem("dados") ? null : envelope.Objeto("dados");
            var evento = Converter(tipo, dados) with { Id = id };
            return LeituraDeEvento.Aceita(evento);
        }
        catch (Rejeicao r)
        {
            return LeituraDeEvento.Rejeitada(r.Motivo, tipoConhecido);
        }
        catch (JsonException)
        {
            return LeituraDeEvento.Rejeitada(MotivoDeRejeicao.JsonInvalido, tipoConhecido);
        }
        catch (InvalidOperationException)
        {
            // JsonElement.GetString com sequencia de escape invalida.
            return LeituraDeEvento.Rejeitada(MotivoDeRejeicao.JsonInvalido, tipoConhecido);
        }
    }

    private static EventoDoViewer Converter(string tipo, ObjetoEstrito? d)
    {
        switch (tipo)
        {
            case "pronto":
                d!.SoPermite("protocolo", "versaoPdfjs");
                return new ViewerPronto(d.Inteiro("protocolo", 0, 1000), d.Texto("versaoPdfjs", LimitesDoProtocolo.TamanhoMaximoDaVersaoDoPdfjs, 1));
            case "documentoAberto":
                d!.SoPermite("totalPaginas");
                return new DocumentoAberto(d.Inteiro("totalPaginas", 1, LimitesDoProtocolo.PaginaMaxima));
            case "erroDocumento":
                d!.SoPermite("classe", "mensagemTecnica");
                return new ErroDeDocumento(Classe(d.Texto("classe", 16)), d.Texto("mensagemTecnica", LimitesDoProtocolo.TamanhoMaximoDaMensagemTecnica));
            case "posicaoRestaurada":
                d!.SoPermite("pagina", "fracao", "zoom");
                return new PosicaoRestaurada(Pagina(d), Fracao(d), Zoom(d.Objeto("zoom")));
            case "posicaoMudou":
                d!.SoPermite("pagina", "fracao", "zoom");
                return new PosicaoMudou(Pagina(d), Fracao(d), Zoom(d.Objeto("zoom")));
            case "selecaoMudou":
                return new SelecaoMudou(LerSelecao(d!, "temSelecao", "paginas", "incompleta"));
            case "acaoSelecao":
                return LerAcaoDaSelecao(d!);
            case "destaqueClicado":
                d!.SoPermite("id");
                return new DestaqueClicado(IdDeDestaque(d.Texto("id", 36, 36)));
            case "pinoClicado":
                d!.SoPermite("id");
                return new PinoClicado(IdDeDestaque(d.Texto("id", 36, 36)));
            case "ocorrenciaMarcada":
                d!.SoPermite("pagina", "ordemNaPagina", "achada");
                return new OcorrenciaMarcada(Pagina(d), d.Inteiro("ordemNaPagina", 1, LimitesDoProtocolo.OrdemNaPaginaMaxima), d.Booleano("achada"));
            case "menuDaPagina":
                d!.SoPermite("pagina", "x", "y");
                return new MenuDaPaginaPedido(Pagina(d), d.Numero("x", 0, LimitesDoProtocolo.PontoDoMenuMaximo), d.Numero("y", 0, LimitesDoProtocolo.PontoDoMenuMaximo));
            case "atalho":
                d!.SoPermite("combinacao");
                var combinacao = d.Texto("combinacao", LimitesDoProtocolo.TamanhoMaximoDaCombinacao, 1);
                if (!LimitesDoProtocolo.AtalhosPermitidos.Contains(combinacao))
                {
                    throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
                }

                return new AtalhoPressionado(combinacao);
            case "fechado":
                d?.SoPermite();
                return new DocumentoFechado();
            default:
                return LerDiagnostico(d!);
        }
    }

    /// <summary>
    /// <c>selecaoMudou</c>: sem selecao => sem paginas e sem incompleta; com selecao => 1 a 2 paginas (0 se incompleta) distintas e crescentes, 1 a 500
    /// retangulos [x0,y0,x1,y1] em [0,1] com x0&lt;x1 e y0&lt;y1, citacao de 1 a 20.000 caracteres; e incompleta=false so com paginas
    /// adjacentes (a regra de 2 paginas). Mesmas regras de <c>validarSelecaoMudou</c> em protocolo.js.
    /// </summary>
    private static SelecaoDoLeitor LerSelecao(ObjetoEstrito d, params string[] campos)
    {
        d.SoPermite(campos);
        var tem = d.Booleano("temSelecao");
        var incompleta = d.Booleano("incompleta");
        var itens = d.Lista("paginas", 0, LimitesDoProtocolo.SelecaoPaginasMaximas);
        if (!tem)
        {
            return itens.Count == 0 && !incompleta ? SelecaoDoLeitor.Vazia : throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
        }

        if (itens.Count == 0 && !incompleta)
        {
            // Sem nenhuma pagina descrita so vale como incompleta (nenhuma ponta tinha camada de texto pronta: o aviso aparece, nada se grava).
            throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
        }

        var paginas = new List<PaginaSelecionada>(itens.Count);
        var anterior = 0;
        foreach (var elemento in itens)
        {
            var p = ObjetoEstrito.De(elemento);
            p.SoPermite("pagina", "retangulos", "citacao");
            var numero = Pagina(p);
            if (numero <= anterior || (!incompleta && anterior != 0 && numero != anterior + 1))
            {
                throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
            }

            anterior = numero;
            var citacao = p.Texto("citacao", LimitesDoProtocolo.CitacaoMaximaPorPagina, 1);
            var retangulos = p.Lista("retangulos", 1, LimitesDoProtocolo.SelecaoRetangulosMaximosPorPagina)
                .Select(LerRetangulo).ToList();
            paginas.Add(new PaginaSelecionada(numero, retangulos, citacao));
        }

        return new SelecaoDoLeitor(true, paginas, incompleta);
    }

    /// <summary>
    /// <c>acaoSelecao</c>: <c>acao</c> "destacar" ou "anotar" (qualquer outra e recusada) mais o corpo de
    /// <c>selecaoMudou</c>, que aqui precisa ter selecao e ser completa: acao sem selecao, ou sobre selecao incompleta, e violacao.
    /// </summary>
    private static AcaoDaSelecao LerAcaoDaSelecao(ObjetoEstrito d)
    {
        var acao = d.Texto("acao", 16) switch
        {
            "destacar" => AcaoDeSelecao.Destacar,
            "anotar" => AcaoDeSelecao.Anotar,
            _ => throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa),
        };
        var selecao = LerSelecao(d, "acao", "temSelecao", "paginas", "incompleta");
        return selecao.PodeGravar ? new AcaoDaSelecao(acao, selecao) : throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
    }

    /// <summary>Id de destaque: UUID em texto minusculo de 36 caracteres (o formato que o host mandou), nunca vazio.</summary>
    private static Guid IdDeDestaque(string texto)
    {
        foreach (var c in texto)
        {
            if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f' or '-'))
            {
                throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
            }
        }

        return Guid.TryParseExact(texto, "D", out var id) && id != Guid.Empty ? id : throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
    }

    private static RetanguloNormalizado LerRetangulo(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Array || el.GetArrayLength() != 4)
        {
            throw new Rejeicao(MotivoDeRejeicao.TipoDeCampoInvalido);
        }

        Span<double> v = stackalloc double[4];
        var i = 0;
        foreach (var n in el.EnumerateArray())
        {
            if (n.ValueKind != JsonValueKind.Number || !n.TryGetDouble(out var valor) || !double.IsFinite(valor))
            {
                throw new Rejeicao(MotivoDeRejeicao.TipoDeCampoInvalido);
            }

            // Mais estrito que o Domain (que tolera 0,01 de arredondamento): o viewer ja prende tudo a [0,1].
            v[i++] = valor is >= 0 and <= 1 ? valor : throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
        }

        return RetanguloNormalizado.TentarCriar(v[0], v[1], v[2], v[3], out var r) ? r : throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
    }

    private static Diagnostico LerDiagnostico(ObjetoEstrito d)
    {
        d.SoPermite("evento", "ms", "heapMb", "canvases", "camadasDeTexto", "paginasNoDom", "tarefaDestruida", "varianciaPrimeiraPagina", "mensagensIgnoradas", "violacoesCsp");
        var evento = d.Texto("evento", 16) switch
        {
            "primeiroTexto" => EventoDeDiagnostico.PrimeiroTexto,
            "fechamento" => EventoDeDiagnostico.Fechamento,
            _ => throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa),
        };

        const double limiteNumerico = 1e9;
        const int limiteInteiro = 10_000_000;
        return new Diagnostico
        {
            Evento = evento,
            Milissegundos = d.Tem("ms") ? d.Numero("ms", 0, limiteNumerico) : null,
            HeapJsEmMb = d.Tem("heapMb") ? d.Numero("heapMb", 0, limiteNumerico) : null,
            Canvases = d.Tem("canvases") ? d.Inteiro("canvases", 0, limiteInteiro) : null,
            CamadasDeTexto = d.Tem("camadasDeTexto") ? d.Inteiro("camadasDeTexto", 0, limiteInteiro) : null,
            PaginasNoDom = d.Tem("paginasNoDom") ? d.Inteiro("paginasNoDom", 0, limiteInteiro) : null,
            TarefaDestruida = d.Tem("tarefaDestruida") ? d.Booleano("tarefaDestruida") : null,
            VarianciaDaPrimeiraPagina = d.Tem("varianciaPrimeiraPagina") ? d.Numero("varianciaPrimeiraPagina", 0, limiteNumerico) : null,
            MensagensIgnoradas = d.Tem("mensagensIgnoradas") ? d.Inteiro("mensagensIgnoradas", 0, limiteInteiro) : null,
            ViolacoesDeCsp = d.Tem("violacoesCsp") ? d.Inteiro("violacoesCsp", 0, limiteInteiro) : null,
        };
    }

    private static ClasseDeErroDoDocumento Classe(string nome) => nome switch
    {
        "senha" => ClasseDeErroDoDocumento.Senha,
        "invalido" => ClasseDeErroDoDocumento.Invalido,
        "ausente" => ClasseDeErroDoDocumento.Ausente,
        "outro" => ClasseDeErroDoDocumento.Outro,
        _ => throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa),
    };

    private static int Pagina(ObjetoEstrito d) => d.Inteiro("pagina", 1, LimitesDoProtocolo.PaginaMaxima);

    private static double Fracao(ObjetoEstrito d) => d.Numero("fracao", 0, 1);

    private static ZoomDoViewer Zoom(ObjetoEstrito z)
    {
        z.SoPermite("modo", "valor");
        if (!NomesNoJson.TentarModo(z.Texto("modo", 16), out var modo))
        {
            throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
        }

        var valor = z.Tem("valor") ? z.Numero("valor", LimitesDoProtocolo.EscalaEfetivaMinima, LimitesDoProtocolo.EscalaEfetivaMaxima) : (double?)null;
        if (modo == ModoDeZoomDoViewer.Fator && valor is null)
        {
            throw new Rejeicao(MotivoDeRejeicao.CampoAusente);
        }

        return new ZoomDoViewer(modo, valor);
    }

    private sealed class Rejeicao(MotivoDeRejeicao motivo) : Exception
    {
        public MotivoDeRejeicao Motivo { get; } = motivo;
    }

    /// <summary>Visao estrita de um objeto JSON: acusa propriedade repetida, desconhecida, ausente, de tipo errado ou fora da faixa.</summary>
    private sealed class ObjetoEstrito
    {
        private readonly Dictionary<string, JsonElement> _campos = new(StringComparer.Ordinal);

        public ObjetoEstrito(JsonElement objeto)
        {
            foreach (var propriedade in objeto.EnumerateObject())
            {
                if (!_campos.TryAdd(propriedade.Name, propriedade.Value))
                {
                    throw new Rejeicao(MotivoDeRejeicao.CampoDuplicado);
                }
            }
        }

        /// <summary>Visao estrita de um elemento que precisa ser objeto.</summary>
        public static ObjetoEstrito De(JsonElement el) =>
            el.ValueKind == JsonValueKind.Object ? new ObjetoEstrito(el) : throw new Rejeicao(MotivoDeRejeicao.TipoDeCampoInvalido);

        /// <summary>Lista (array JSON) com entre <paramref name="minimo"/> e <paramref name="maximo"/> itens.</summary>
        public IReadOnlyList<JsonElement> Lista(string nome, int minimo, int maximo)
        {
            var el = Exigir(nome);
            if (el.ValueKind != JsonValueKind.Array)
            {
                throw new Rejeicao(MotivoDeRejeicao.TipoDeCampoInvalido);
            }

            var tamanho = el.GetArrayLength();
            return tamanho >= minimo && tamanho <= maximo ? [.. el.EnumerateArray()] : throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
        }

        public bool Tem(string nome) => _campos.ContainsKey(nome);

        public void SoPermite(params string[] nomes)
        {
            foreach (var nome in _campos.Keys)
            {
                if (Array.IndexOf(nomes, nome) < 0)
                {
                    throw new Rejeicao(MotivoDeRejeicao.CampoDesconhecido);
                }
            }
        }

        public ObjetoEstrito Objeto(string nome)
        {
            var el = Exigir(nome);
            return el.ValueKind == JsonValueKind.Object ? new ObjetoEstrito(el) : throw new Rejeicao(MotivoDeRejeicao.TipoDeCampoInvalido);
        }

        public int Inteiro(string nome, int minimo, int maximo)
        {
            var el = Exigir(nome);
            if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out var valor))
            {
                throw new Rejeicao(MotivoDeRejeicao.TipoDeCampoInvalido);
            }

            return valor >= minimo && valor <= maximo ? valor : throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
        }

        public double Numero(string nome, double minimo, double maximo)
        {
            var el = Exigir(nome);
            if (el.ValueKind != JsonValueKind.Number || !el.TryGetDouble(out var valor) || !double.IsFinite(valor))
            {
                throw new Rejeicao(MotivoDeRejeicao.TipoDeCampoInvalido);
            }

            return valor >= minimo && valor <= maximo ? valor : throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
        }

        public bool Booleano(string nome)
        {
            var el = Exigir(nome);
            return el.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => throw new Rejeicao(MotivoDeRejeicao.TipoDeCampoInvalido),
            };
        }

        /// <summary>Texto sem caracteres de controle, com tamanho maximo (em chars) e minimo opcional.</summary>
        public string Texto(string nome, int maximo, int minimo = 0)
        {
            var el = Exigir(nome);
            if (el.ValueKind != JsonValueKind.String)
            {
                throw new Rejeicao(MotivoDeRejeicao.TipoDeCampoInvalido);
            }

            var texto = el.GetString() ?? throw new Rejeicao(MotivoDeRejeicao.TipoDeCampoInvalido);
            if (texto.Length < minimo || texto.Length > maximo)
            {
                throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
            }

            foreach (var c in texto)
            {
                if (char.IsControl(c))
                {
                    throw new Rejeicao(MotivoDeRejeicao.ValorForaDaFaixa);
                }
            }

            return texto;
        }

        private JsonElement Exigir(string nome) =>
            _campos.TryGetValue(nome, out var el) ? el : throw new Rejeicao(MotivoDeRejeicao.CampoAusente);
    }

    /// <summary>Texto seguro para log: so o nome do motivo e do tipo conhecido, nunca o conteudo.</summary>
    public static string DescreverParaLog(LeituraDeEvento leitura) =>
        string.Create(CultureInfo.InvariantCulture, $"motivo={leitura.Motivo} tipo={leitura.TipoConhecido ?? "-"}");
}
