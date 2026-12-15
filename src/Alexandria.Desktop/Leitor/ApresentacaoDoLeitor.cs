using System.Globalization;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Desktop.Viewer.Protocolo;

namespace Alexandria.Desktop.Leitor;

/// <summary>O que a area abaixo da barra do Leitor mostra (FLUXO, secao 3: <c>leitor-abrindo</c>, <c>leitor</c>; erro minimo do E3-2).</summary>
public enum FaseDaTela
{
    /// <summary>Pagina-esqueleto com um texto ("Abrindo na p. 112", "Abrindo" ou "Voltando…"). O WebView2 fica escondido.</summary>
    Esqueleto,

    /// <summary>O WebView2 com o PDF.js.</summary>
    Viewer,

    /// <summary>Mensagem e botoes Tentar de novo / Voltar (texto final e tela completa: E3-5).</summary>
    Erro,
}

/// <summary>
/// Regras de apresentacao do Leitor sem tipos WPF (testaveis sem janela): que fase mostrar para cada estado do
/// <see cref="LeitorViewModel"/> e como escrever o zoom.
/// </summary>
public static class ApresentacaoDoLeitor
{
    /// <summary>Tempo que o fechamento do documento pode levar antes de a tela dizer "Voltando…" (decisao da coordenacao: 300 ms).</summary>
    public static readonly TimeSpan TempoParaDizerVoltando = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// <c>Fechando</c> mantem a pagina a vista ate <paramref name="voltarDemorou"/>: um Voltar rapido nao pisca um esqueleto.
    /// <c>Ocioso</c> (entre uma sessao e outra) mostra o esqueleto, nunca um viewer vazio.
    /// </summary>
    public static FaseDaTela Fase(EstadoDoLeitor estado, bool voltarDemorou) => estado switch
    {
        EstadoDoLeitor.Lendo => FaseDaTela.Viewer,
        EstadoDoLeitor.Erro => FaseDaTela.Erro,
        EstadoDoLeitor.Fechando => voltarDemorou ? FaseDaTela.Esqueleto : FaseDaTela.Viewer,
        _ => FaseDaTela.Esqueleto,
    };

    public static string TextoDoEsqueleto(EstadoDoLeitor estado, string? textoDeAbertura, bool voltarDemorou) =>
        estado == EstadoDoLeitor.Fechando && voltarDemorou
            ? "Voltando…"
            : string.IsNullOrWhiteSpace(textoDeAbertura) ? "Abrindo" : textoDeAbertura;

    /// <summary>
    /// "150%" quando o viewer informou a escala efetiva (em fator e tambem no ajuste a largura); <c>null</c> enquanto ela e desconhecida
    /// (o zoom some da barra em vez de piscar "Ajustar" e depois um numero).
    /// </summary>
    public static string? TextoDoZoom(ZoomDoViewer zoom) =>
        zoom.Valor is { } valor && double.IsFinite(valor) && valor > 0
            ? (Math.Round(valor * 100)).ToString("0", CultureInfo.InvariantCulture) + "%"
            : null;

    /// <summary>Nome acessivel do indicador de pagina ("Página 112 de 340").</summary>
    public static string NomeAcessivelDaPagina(int pagina, int total) => $"Página {pagina} de {total}";

    /// <summary>Nome acessivel do "de 340" ao lado do campo da pagina.</summary>
    public static string NomeAcessivelDoTotal(int total) => $"Total de páginas: {total}";

    /// <summary>
    /// Texto final (LEITOR-ERROS 4.3) do erro de "ir para a pagina", mostrado ao lado do campo. Um texto so para "nao e numero" e "numero fora do
    /// livro": "Digite uma página de 1 a 340". Se o viewer recusou ir (raro): "Não deu para ir à p. 120. Tente de novo.". <c>null</c> sem erro.
    /// </summary>
    public static string? TextoDoErroDaPagina(Erro? erro, int total, int? paginaTentada = null)
    {
        if (erro is not { } e)
        {
            return null;
        }

        if (e.Codigo.Equals(CodigosDeErro.Leitor.PaginaDigitadaInvalida) || e.Codigo.Equals(CodigosDeErro.Leitor.PaginaForaDoLivro))
        {
            return $"Digite uma página de 1 a {total}";
        }

        return paginaTentada is { } n ? $"Não deu para ir à p. {n}. Tente de novo." : "Não deu para ir a essa página. Tente de novo.";
    }
}
