using Alexandria.Domain;

namespace Alexandria.Desktop.Viewer.Protocolo;

/// <summary>Como o viewer ajusta a pagina: largura ("ajustar", ARCHITECTURE 3.2), pagina inteira ou fator fixo.</summary>
public enum ModoDeZoomDoViewer
{
    Ajustar,
    Pagina,
    Fator,
}

/// <summary>
/// Zoom na ponte. Em <see cref="ModoDeZoomDoViewer.Fator"/> o valor e o fator pedido (0,5 a 4,0) e e obrigatorio;
/// nos modos de ajuste o host nao informa valor, e o viewer devolve a escala efetiva so como informacao.
/// </summary>
public readonly record struct ZoomDoViewer(ModoDeZoomDoViewer Modo, double? Valor = null)
{
    public static ZoomDoViewer AjustarALargura => new(ModoDeZoomDoViewer.Ajustar);

    public static ZoomDoViewer AjustarAPagina => new(ModoDeZoomDoViewer.Pagina);

    public static ZoomDoViewer ComFator(double fator) => new(ModoDeZoomDoViewer.Fator, fator);
}

/// <summary>Comando do host para o viewer (3.2, "Host para viewer"). Cada um vira uma mensagem JSON versionada.</summary>
public abstract record ComandoDoViewer
{
    /// <summary>Nome do campo <c>tipo</c> do envelope.</summary>
    public abstract string Tipo { get; }
}

/// <summary>Abre o PDF e restaura a posicao. <c>Url</c> e a URL virtual do livro (nunca um caminho de arquivo).</summary>
public sealed record ComandoAbrir(string Url, int PaginaInicial, double Fracao, ZoomDoViewer Zoom, bool AltoContraste, string? Titulo = null) : ComandoDoViewer
{
    public override string Tipo => "abrir";
}

/// <summary>Cancela renders, destroi o loadingTask do PDF.js e libera canvases; o viewer responde <c>fechado</c>.</summary>
public sealed record ComandoFechar : ComandoDoViewer
{
    public override string Tipo => "fechar";
}

public sealed record ComandoIrParaPagina(int Pagina, double? Fracao = null) : ComandoDoViewer
{
    public override string Tipo => "irParaPagina";
}

public sealed record ComandoDefinirZoom(ZoomDoViewer Zoom) : ComandoDoViewer
{
    public override string Tipo => "definirZoom";
}

/// <summary>Rotacao do usuario (0, 90, 180, 270). Nao exposta na UI do G3: existe para os testes de regressao (8.4).</summary>
public sealed record ComandoDefinirRotacao(int Graus) : ComandoDoViewer
{
    public override string Tipo => "definirRotacao";
}

/// <summary>Tira a selecao de texto do documento (por exemplo, depois de destacar). O viewer responde com <c>selecaoMudou</c> sem selecao.</summary>
public sealed record ComandoLimparSelecao : ComandoDoViewer
{
    public override string Tipo => "limparSelecao";
}

/// <summary>
/// Um destaque como o viewer o recebe (ARCHITECTURE 3.2): id, pagina fisica e retangulos normalizados em [0,1] (espaco da pagina sem
/// rotacao, origem no canto superior esquerdo, ARCHITECTURE 3.4). <see cref="TemNota"/> faz o viewer desenhar o pino de nota na margem (E4-3). O viewer nao grava nada: so desenha.
/// </summary>
public sealed record DestaqueNoViewer(Guid Id, int Pagina, IReadOnlyList<RetanguloNormalizado> Retangulos, bool TemNota = false)
{
    /// <summary>
    /// Converte o destaque do dominio para o que o viewer aceita: o dominio tolera 0,01 de arredondamento fora de [0,1] e o viewer nao,
    /// entao cada coordenada e presa a [0,1] e retangulo que perde a area vira nada. Devolve nulo se nao sobrar retangulo.
    /// </summary>
    public static DestaqueNoViewer? De(Destaque destaque, bool temNota = false)
    {
        ArgumentNullException.ThrowIfNull(destaque);
        var retangulos = new List<RetanguloNormalizado>(destaque.Retangulos.Count);
        foreach (var r in destaque.Retangulos)
        {
            if (RetanguloNormalizado.TentarCriar(Preso(r.X0), Preso(r.Y0), Preso(r.X1), Preso(r.Y1), out var preso))
            {
                retangulos.Add(preso);
            }
        }

        return retangulos.Count == 0 ? null : new DestaqueNoViewer(destaque.Id, destaque.Pagina.Valor, retangulos, temNota);
    }

    private static double Preso(double v) => Math.Clamp(v, 0d, 1d);
}

/// <summary>Substitui TODOS os destaques desenhados (ao abrir o livro). O host manda em lotes dentro dos limites; ver <see cref="LimitesDoProtocolo"/>.</summary>
public sealed record ComandoDefinirDestaques(IReadOnlyList<DestaqueNoViewer> Itens) : ComandoDoViewer
{
    public override string Tipo => "definirDestaques";
}

/// <summary>Desenha um destaque novo (ou troca o de mesmo id: idempotente).</summary>
public sealed record ComandoAdicionarDestaque(DestaqueNoViewer Destaque) : ComandoDoViewer
{
    public override string Tipo => "adicionarDestaque";
}

/// <summary>Troca a geometria ou o estado de um destaque (mesmo id). Id desconhecido no viewer vale como adicionar.</summary>
public sealed record ComandoAtualizarDestaque(DestaqueNoViewer Destaque) : ComandoDoViewer
{
    public override string Tipo => "atualizarDestaque";
}

/// <summary>Apaga o desenho de um destaque. Id desconhecido no viewer nao faz nada.</summary>
public sealed record ComandoRemoverDestaque(Guid Id) : ComandoDoViewer
{
    public override string Tipo => "removerDestaque";
}

/// <summary>A ocorrencia ATUAL da busca: pagina FISICA e posicao (1 a N) entre as ocorrencias daquela pagina, como em <c>OcorrenciaDeBusca.OrdemNaPagina</c>.</summary>
public sealed record OcorrenciaAtual(int Pagina, int OrdemNaPagina);

/// <summary>
/// Manda o viewer contornar as ocorrencias da busca nas paginas (E5-4, ARCHITECTURE 3.8, melhor esforco). <paramref name="Termos"/> sao os termos NORMALIZADOS de
/// <c>ConsultaFts.Termos</c> (ate 12, ate 200 caracteres cada; cada um e uma palavra ou uma frase) e <paramref name="PrefixoNoUltimoTermo"/> o <c>ComPrefixo</c> da consulta:
/// o viewer contorna pela mesma regra do indice. <paramref name="Atual"/> e a ocorrencia que ganha o veu (sem ela, so contornos e a pagina nao se mexe); se a pagina
/// dela ainda nao esta desenhada o viewer rola ate la e, quando a pagina fica pronta, responde <see cref="OcorrenciaMarcada"/> (com o <c>id</c> do comando).
/// Substitui a busca anterior. NAO leva texto de livro: so o que o usuario digitou, normalizado.
/// </summary>
public sealed record ComandoDefinirOcorrencias(IReadOnlyList<string> Termos, bool PrefixoNoUltimoTermo, OcorrenciaAtual? Atual = null) : ComandoDoViewer
{
    public override string Tipo => "definirOcorrencias";
}

/// <summary>Apaga todos os contornos e o veu da busca (campo limpo, Esc, outra consulta sem resultado). Idempotente.</summary>
public sealed record ComandoLimparOcorrencias : ComandoDoViewer
{
    public override string Tipo => "limparOcorrencias";
}

/// <summary>Preferencias do Windows. Campo nulo = nao muda.</summary>
public sealed record ComandoDefinirPreferencias(bool? AltoContraste, bool? ReduzirMovimento) : ComandoDoViewer
{
    public override string Tipo => "definirPreferencias";
}

/// <summary>Evento do viewer para o host (3.2, "Viewer para host"), ja validado. <c>Id</c> repete o do comando que o originou.</summary>
public abstract record EventoDoViewer
{
    public abstract string Tipo { get; }

    public string? Id { get; init; }
}

public sealed record ViewerPronto(int Protocolo, string VersaoPdfjs) : EventoDoViewer
{
    public override string Tipo => "pronto";
}

public sealed record DocumentoAberto(int TotalPaginas) : EventoDoViewer
{
    public override string Tipo => "documentoAberto";
}

/// <summary>Classe da falha ao abrir (RF-027, ver A-02).</summary>
public enum ClasseDeErroDoDocumento
{
    Senha,
    Invalido,
    Ausente,
    Outro,
}

public sealed record ErroDeDocumento(ClasseDeErroDoDocumento Classe, string MensagemTecnica) : EventoDoViewer
{
    public override string Tipo => "erroDocumento";
}

public sealed record PosicaoRestaurada(int Pagina, double Fracao, ZoomDoViewer Zoom) : EventoDoViewer
{
    public override string Tipo => "posicaoRestaurada";
}

/// <summary>Rolagem ou zoom mudaram. O viewer envia no maximo 4 por segundo; o host aplica o debounce de gravacao.</summary>
public sealed record PosicaoMudou(int Pagina, double Fracao, ZoomDoViewer Zoom) : EventoDoViewer
{
    public override string Tipo => "posicaoMudou";
}

/// <summary>A selecao de texto do usuario mudou (ou acabou). So os valores ja validados chegam aqui; ver <see cref="SelecaoDoLeitor"/>.</summary>
public sealed record SelecaoMudou(SelecaoDoLeitor Selecao) : EventoDoViewer
{
    public override string Tipo => "selecaoMudou";
}

/// <summary>O que a barra de selecao pode pedir: so o destaque, ou o destaque com uma nota ligada (E4-3).</summary>
public enum AcaoDeSelecao
{
    Destacar,
    Anotar,
}

/// <summary>
/// Clique em "Destacar" ou "Anotar" na barra de selecao do viewer (<c>acaoSelecao</c>, ARCHITECTURE 3.2). Traz a selecao COMPLETA do momento do clique
/// (mesmas regras de <c>selecaoMudou</c>, e <c>incompleta</c> sempre falso: o viewer nao oferece o botao e o host recusa a mensagem).
/// </summary>
public sealed record AcaoDaSelecao(AcaoDeSelecao Acao, SelecaoDoLeitor Selecao) : EventoDoViewer
{
    public override string Tipo => "acaoSelecao";
}

/// <summary>Clique (ou Enter no ponto de foco) do usuario sobre um destaque desenhado (<c>destaqueClicado</c>). O host seleciona o item no painel.</summary>
public sealed record DestaqueClicado(Guid DestaqueId) : EventoDoViewer
{
    public override string Tipo => "destaqueClicado";
}

/// <summary>
/// Clique, Enter ou Espaco no pino de nota da margem de um destaque (<c>pinoClicado</c>, E4-3). Traz o id do DESTAQUE que tem a nota (o pino
/// so existe para destaque com <c>temNota</c>; a nota de pagina solta nao tem pino neste incremento). O host abre a nota no painel.
/// </summary>
public sealed record PinoClicado(Guid DestaqueId) : EventoDoViewer
{
    public override string Tipo => "pinoClicado";
}

/// <summary>
/// Resposta a <see cref="ComandoDefinirOcorrencias"/> com ocorrencia atual (E5-4, R-B7): se o viewer ACHOU na pagina a ocorrencia <see cref="OrdemNaPagina"/>
/// (a n-esima do texto da pagina, pela mesma contagem do indice) e a marcou. <c>Achada = false</c>: a pagina esta pronta mas a ocorrencia nao foi achada
/// (palavra partida no fim da linha, cabecalho, pagina sem texto): o painel continua sendo a autoridade e a tela mostra o aviso. O <c>Id</c> repete o do comando.
/// Uma por comando com atual; nenhuma se outro comando chegou antes de a pagina ficar pronta.
/// </summary>
public sealed record OcorrenciaMarcada(int Pagina, int OrdemNaPagina, bool Achada) : EventoDoViewer
{
    public override string Tipo => "ocorrenciaMarcada";
}

/// <summary>
/// Botao direito na pagina, ou Shift+F10 / tecla Menu com o foco na area de leitura (<c>menuDaPagina</c>, 1.1.0): a pessoa quer o menu da pagina ("Usar esta pagina como capa").
/// <see cref="Pagina"/> e a pagina sob o ponteiro (ou a pagina atual, quando o menu vem do teclado) e <see cref="X"/> e <see cref="Y"/> sao o ponto do menu em pixels da pagina web
/// (iguais a DIPs: o zoom do WebView2 esta desligado), relativos ao canto da area do viewer. O viewer so avisa; quem decide e desenha o menu e o host.
/// </summary>
public sealed record MenuDaPaginaPedido(int Pagina, double X, double Y) : EventoDoViewer
{
    public override string Tipo => "menuDaPagina";
}

public sealed record AtalhoPressionado(string Combinacao) : EventoDoViewer
{
    public override string Tipo => "atalho";
}

public sealed record DocumentoFechado : EventoDoViewer
{
    public override string Tipo => "fechado";
}

public enum EventoDeDiagnostico
{
    PrimeiroTexto,
    Fechamento,
}

/// <summary>Metricas do viewer, so em build de teste (o viewer so envia com <c>?diag=1</c>).</summary>
public sealed record Diagnostico : EventoDoViewer
{
    public override string Tipo => "diagnostico";

    public EventoDeDiagnostico Evento { get; init; }

    /// <summary>Tempo desde o recebimento do <c>abrir</c> ate o primeiro texto visivel (so em PrimeiroTexto).</summary>
    public double? Milissegundos { get; init; }

    public double? HeapJsEmMb { get; init; }

    public int? Canvases { get; init; }

    public int? CamadasDeTexto { get; init; }

    public int? PaginasNoDom { get; init; }

    public bool? TarefaDestruida { get; init; }

    /// <summary>Variancia da luminancia dos pixels do canvas da pagina 1 (renderizacao nao vazia: maior que 0).</summary>
    public double? VarianciaDaPrimeiraPagina { get; init; }

    public int? MensagensIgnoradas { get; init; }

    public int? ViolacoesDeCsp { get; init; }
}
