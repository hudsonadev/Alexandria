using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;

namespace Alexandria.Desktop.Viewer;

/// <summary>
/// O que o <c>LeitorViewModel</c> usa do viewer (a pagina PDF.js dentro do WebView2). E exatamente a parte do
/// <see cref="ControladorDoViewer"/> que o leitor comanda; existe para o ViewModel ser testavel sem janela nem WebView2
/// (ARCHITECTURE 1.2). Todos os membros sao chamados na thread da interface. Quem cria, inicia e descarta o viewer e a janela
/// (<c>IJanelaDoLeitor</c>); o ViewModel so abre e fecha DOCUMENTOS nele.
/// </summary>
public interface IViewerDoLeitor
{
    EstadoDoViewer Estado { get; }

    /// <summary>Rolagem ou zoom mudaram (no maximo 4 por segundo, vindos do viewer). So chega com documento aberto.</summary>
    event Action<PosicaoMudou>? AoMudarPosicao;

    /// <summary>O viewer aplicou a posicao pedida em <c>abrir</c> (valores efetivos, ja ajustados ao PDF).</summary>
    event Action<PosicaoRestaurada>? AoRestaurarPosicao;

    /// <summary>A selecao de texto mudou (E4-1; sem selecao vem <see cref="SelecaoDoLeitor.Vazia"/>). So chega com documento aberto.</summary>
    event Action<SelecaoDoLeitor>? AoMudarSelecao;

    /// <summary>"Destacar" ou "Anotar" na barra de selecao do viewer (E4-2, E4-3): a acao e a selecao COMPLETA do momento do clique. So chega com documento aberto.</summary>
    event Action<AcaoDaSelecao>? AoAcionarSelecao;

    /// <summary>O usuario clicou num destaque desenhado (E4-2; o painel abre o item, E4-3). So chega com documento aberto.</summary>
    event Action<Guid>? AoClicarDestaque;

    /// <summary>O usuario abriu o pino de nota de um destaque (clique, Enter ou Espaco; E4-3). O Guid e o id do DESTAQUE. So chega com documento aberto.</summary>
    event Action<Guid>? AoClicarPino;

    /// <summary>
    /// O viewer respondeu a um <c>definirOcorrencias</c> com ocorrencia atual: achou (e marcou) ou nao a ocorrencia na pagina (E5-4, R-B7). O <c>Id</c> do evento e o do comando.
    /// So chega com documento aberto.
    /// </summary>
    event Action<OcorrenciaMarcada>? AoMarcarOcorrencia;

    /// <summary>
    /// Botao direito na pagina (ou Shift+F10 / tecla Menu): o viewer pede o menu da pagina (1.1.0, "Usar esta pagina como capa"). So chega com documento aberto.
    /// Membro com implementacao padrao: viewers falsos de teste antigos continuam validos.
    /// </summary>
    event Action<MenuDaPaginaPedido>? AoPedirMenuDaPagina
    {
        add { }
        remove { }
    }

    /// <summary>Tecla que o viewer captura e pertence ao app (ARCHITECTURE 3.10), p.ex. "Escape", "Alt+ArrowLeft", "F9".</summary>
    event Action<string>? AoPressionarAtalho;

    /// <summary>O viewer ficou inutilizavel (o processo do WebView2 caiu). So um viewer novo volta a funcionar.</summary>
    event Action<Erro>? AoFalhar;

    Task<Resultado<AberturaDoDocumento>> AbrirAsync(PedidoDeAbertura pedido, CancellationToken ct = default);

    /// <summary>Manda <c>fechar</c> (destroy do documento) e espera <c>fechado</c>. Sem documento aberto nao faz nada.</summary>
    Task<Resultado> FecharAsync(CancellationToken ct = default);

    Task<Resultado> IrParaPaginaAsync(int pagina, double? fracao = null);

    Task<Resultado> DefinirZoomAsync(ZoomDoViewer zoom);

    /// <summary>Tira a selecao de texto do documento aberto (o viewer confirma com um evento sem selecao).</summary>
    Task<Resultado> LimparSelecaoAsync();

    /// <summary>Manda <c>definirDestaques</c>: troca todos os destaques desenhados (a lista cabe nos limites do protocolo; ver <see cref="LimitesDoProtocolo"/>).</summary>
    Task<Resultado> DefinirDestaquesAsync(IReadOnlyList<DestaqueNoViewer> itens);

    Task<Resultado> AdicionarDestaqueAsync(DestaqueNoViewer destaque);

    Task<Resultado> AtualizarDestaqueAsync(DestaqueNoViewer destaque);

    Task<Resultado> RemoverDestaqueAsync(Guid id);

    /// <summary>
    /// Manda <c>definirOcorrencias</c>: o viewer contorna as ocorrencias dos <paramref name="termos"/> nas paginas e poe o veu na <paramref name="atual"/> (E5-4). Substitui a busca anterior.
    /// Com <paramref name="atual"/> o viewer responde com <see cref="AoMarcarOcorrencia"/> (o <paramref name="id"/>, se houver, volta no evento; letras, digitos, "_" e "-", ate 64).
    /// </summary>
    Task<Resultado> DefinirOcorrenciasAsync(IReadOnlyList<string> termos, bool prefixoNoUltimoTermo, OcorrenciaAtual? atual = null, string? id = null);

    /// <summary>Manda <c>limparOcorrencias</c>: some todo contorno e veu da busca. Idempotente.</summary>
    Task<Resultado> LimparOcorrenciasAsync();
}
