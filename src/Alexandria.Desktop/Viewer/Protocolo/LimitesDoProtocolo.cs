using Alexandria.Domain;

namespace Alexandria.Desktop.Viewer.Protocolo;

/// <summary>
/// Versao e limites do protocolo host-viewer (ARCHITECTURE 3.2, versao 1). Todo valor que chega de fora (o viewer e
/// uma pagina web: entrada nao confiavel) e conferido contra estes limites antes de virar objeto.
/// O viewer repete os mesmos numeros em <c>Viewer/Web/protocolo.js</c>; um teste de contrato confere os dois lados.
/// </summary>
public static class LimitesDoProtocolo
{
    public const int Versao = 1;

    /// <summary>Tamanho maximo de uma mensagem em bytes UTF-8 (proposta de 2 MB do ARCHITECTURE 3.2).</summary>
    public const int TamanhoMaximoDaMensagemEmBytes = 2 * 1024 * 1024;

    public const int ProfundidadeMaximaDoJson = 8;
    public const int TamanhoMaximoDoId = 64;
    public const int PaginaMaxima = 1_000_000;

    /// <summary>Tamanho máximo do título que acompanha o <c>abrir</c> (só para o nome acessível da página).</summary>
    public const int TituloMaximo = 200;
    public const int TamanhoMaximoDaUrl = 2048;
    public const int TamanhoMaximoDaMensagemTecnica = 300;
    public const int TamanhoMaximoDaCombinacao = 32;
    public const int TamanhoMaximoDaVersaoDoPdfjs = 32;

    /// <summary>Selecao longa, opcao A (ARCHITECTURE 3.6, 7(h), DEC-021): no maximo 2 paginas por selecao.</summary>
    public const int SelecaoPaginasMaximas = 2;

    /// <summary>Retangulos por pagina de uma selecao (DEC-019; o mesmo CHECK de <c>highlight.rects</c>).</summary>
    public const int SelecaoRetangulosMaximosPorPagina = 500;

    /// <summary>Caracteres da citacao de UMA pagina; acima disto o viewer corta e marca a selecao como incompleta.</summary>
    public const int CitacaoMaximaPorPagina = 20_000;

    /// <summary>Retangulos por destaque (um destaque e uma pagina; DEC-019): o mesmo limite da selecao por pagina.</summary>
    public const int DestaqueRetangulosMaximos = SelecaoRetangulosMaximosPorPagina;

    /// <summary>Destaques de um <c>definirDestaques</c>. O host manda os demais com <c>adicionarDestaque</c> (um livro tem ate 2.000).</summary>
    public const int DestaquesPorDefinicao = 500;

    /// <summary>Retangulos somados de um <c>definirDestaques</c> (cerca de 50 bytes cada: 10.000 ficam em 500 KB, longe dos 2 MB da mensagem).</summary>
    public const int RetangulosPorDefinicao = 10_000;

    /// <summary>Destaques que o viewer guarda de um livro; igual a <c>LimitesDeDestaque.PorLivro</c> da Application (um teste confere).</summary>
    public const int DestaquesMaximosNoViewer = 2_000;

    /// <summary>Termos de um <c>definirOcorrencias</c> (E5-4): o mesmo teto do construtor da consulta FTS (<c>IConstrutorDeConsultaFts.MaximoDeTermos</c>; um teste confere).</summary>
    public const int OcorrenciasTermosMaximos = 12;

    /// <summary>Caracteres de UM termo de <c>definirOcorrencias</c>: o teto do texto digitado (<c>IConstrutorDeConsultaFts.TamanhoMaximoDoTexto</c>), que um termo so pode igualar.</summary>
    public const int OcorrenciaTermoMaximo = 200;

    /// <summary>Maior "ordem na pagina" aceita (a pagina tem no maximo 100.000 caracteres de texto indexado, entao nao ha mais ocorrencias que isto).</summary>
    public const int OrdemNaPaginaMaxima = 100_000;

    /// <summary>Maior coordenada (x ou y) do ponto de um <c>menuDaPagina</c>, em pixels da pagina web (uma janela muito maior que um monitor 8K).</summary>
    public const double PontoDoMenuMaximo = 20_000;

    public const double FatorDeZoomMinimo = ModoZoom.FatorMinimo;
    public const double FatorDeZoomMaximo = ModoZoom.FatorMaximo;

    /// <summary>Faixa da escala efetiva informada pelo viewer (em "ajustar" a escala nao e escolhida pelo usuario).</summary>
    public const double EscalaEfetivaMinima = 0.1;

    public const double EscalaEfetivaMaxima = 8.0;

    /// <summary>Combinacoes de teclas que o viewer captura e repassa ao host (ARCHITECTURE 3.10).</summary>
    public static readonly IReadOnlySet<string> AtalhosPermitidos = new HashSet<string>(StringComparer.Ordinal)
    {
        "Ctrl+F", "Ctrl+D", "Ctrl+H", "Ctrl+J", "Ctrl+G", "Ctrl+O", "Escape", "Alt+ArrowLeft", "F6", "F9", "Ctrl+0", "Ctrl++", "Ctrl+-",
    };

    public static readonly IReadOnlyList<int> RotacoesValidas = [0, 90, 180, 270];
}
