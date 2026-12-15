using System.Globalization;
using Alexandria.Application.Persistencia;

namespace Alexandria.Desktop.Leitor;

/// <summary>Por que o campo de busca do Leitor esta desabilitado (A-07; <c>BUSCA-NO-LEITOR.md</c> 5.4). <see cref="Nenhum"/> = a busca esta disponivel.</summary>
public enum MotivoSemBusca
{
    Nenhum,

    /// <summary><c>NaoIndexado</c>: "Busca ainda nao preparada".</summary>
    NaoPreparada,

    /// <summary><c>ExtracaoFalhou</c>: "Sem busca: nao deu para preparar" (a causa vem de <see cref="CausaDoIndice"/>).</summary>
    FalhouAoPreparar,

    /// <summary><c>SemCamadaDeTexto</c>: "Sem busca: PDF digitalizado".</summary>
    Digitalizado,
}

/// <summary>Cor do texto de contagem dentro do campo: tinta2 (normal), tinta3 (suave) ou terracota (erro).</summary>
public enum TomDaContagem
{
    Normal,
    Suave,
    Erro,
}

/// <summary>Como a consulta sem resultado foi digitada: decide a dica (5.2). Uma so dica por vez.</summary>
public enum FormaDaConsulta
{
    UmaPalavra,
    VariasPalavras,
    FraseEntreAspas,
}

/// <summary>Uma linha da dica do campo desabilitado (Popup): <see cref="Destaque"/> em marmore 600, <see cref="Apoio"/> em tinta2 logo depois, no mesmo paragrafo.</summary>
public sealed record ParagrafoDaDica(string Destaque, string Apoio = "");

/// <summary>O aviso da busca na faixa acima da regua (painel fechado): o que houve em marmore + consequencia em tinta2. <see cref="Neutro"/> = filete tinta3; senao terracota.</summary>
public sealed record AvisoDaBusca(string OQueHouve, string Consequencia, bool Neutro, string Nome)
{
    public string Completo => $"{OQueHouve} {Consequencia}";
}

/// <summary>
/// TODOS os textos da busca no Leitor (E5-4, <c>design/alexandria/busca-no-leitor/BUSCA-NO-LEITOR.md</c> secoes 5 e 7), em um so lugar (padrao
/// <c>TextosDeBackup</c>/<c>TextosDePartida</c>). Funcoes puras: sem tipos WPF. Alterar um texto aqui muda a tela e os testes que o comparam com o desenho.
/// </summary>
public static class TextosDeBusca
{
    // ---------- campo ----------

    public const string Placeholder = "Buscar neste livro";

    public const string AtalhoDoCampo = "Ctrl+F";

    /// <summary>Nome acessivel do campo (secao 7).</summary>
    public const string NomeDoCampo = "Buscar neste livro";

    public const string AjudaDoCampo = "Enter: próxima. Shift+Enter: anterior. Esc: limpar";

    public const string NomeDoCampoIndisponivel = "Buscar neste livro, indisponível";

    public const string NomeDaSetaAnterior = "Anterior (Shift+Enter)";

    public const string NomeDaSetaProxima = "Próxima (Enter)";

    public const string SemOcorrencia = "Nenhuma ocorrência";

    public const string Buscando = "Buscando…";

    public const string Falhou = "Falhou";

    // ---------- campo desabilitado ----------

    public const string CampoNaoPreparada = "Busca ainda não preparada";

    public const string CampoFalhouAoPreparar = "Sem busca: não deu para preparar";

    public const string CampoDigitalizado = "Sem busca: PDF digitalizado";

    public static string TextoDoCampoDesabilitado(MotivoSemBusca motivo) => motivo switch
    {
        MotivoSemBusca.NaoPreparada => CampoNaoPreparada,
        MotivoSemBusca.FalhouAoPreparar => CampoFalhouAoPreparar,
        MotivoSemBusca.Digitalizado => CampoDigitalizado,
        _ => Placeholder,
    };

    // ---------- dica do campo desabilitado (5.4; a linha 3 entrou com o E5-5) ----------

    private const string DaParaLerMarcarDestacarEAnotar = "Dá para ler, marcar, destacar e anotar.";

    private const string DaParaLerMarcarEAnotar = "Dá para ler, marcar e anotar.";

    private const string OutraCopia = "Se tiver outra cópia do PDF, importe-a: ela entra como um livro novo.";

    /// <summary>Linha 3 do <c>NaoIndexado</c> (5.4): a leitura automatica do E5-5 existe e a busca aparece sozinha ao terminar.</summary>
    public const string LeituraAconteceSozinha = "A leitura do texto acontece sozinha, em segundo plano; a busca aparece aqui quando ela terminar.";

    /// <summary>Linha 3 do <c>ExtracaoFalhou</c> (5.4): uma nova tentativa por abertura do app (ARCHITECTURE 4.5).</summary>
    public const string TentaDeNovoNaProximaAbertura = "O ALEXANDRIA tenta de novo uma vez, na próxima vez que abrir.";

    /// <summary>Os paragrafos da dica do campo desabilitado. Vazio com <see cref="MotivoSemBusca.Nenhum"/>.</summary>
    public static IReadOnlyList<ParagrafoDaDica> DicaDoCampoDesabilitado(MotivoSemBusca motivo, CausaDoIndice causa) => motivo switch
    {
        MotivoSemBusca.NaoPreparada => [new("A busca deste livro ainda não foi preparada."), new(DaParaLerMarcarDestacarEAnotar), new(LeituraAconteceSozinha)],
        MotivoSemBusca.FalhouAoPreparar =>
        [
            new("Não deu para preparar a busca deste livro.", CausaDaFalha(causa)),
            new(DaParaLerMarcarEAnotar),
            new(OutraCopia),
            new(TentaDeNovoNaProximaAbertura),
        ],
        MotivoSemBusca.Digitalizado => [new("PDF digitalizado: as páginas são imagens, não há texto para buscar."), new("Dá para ler, marcar e anotar a página.")],
        _ => [],
    };

    /// <summary>A dica inteira em uma linha por paragrafo (HelpText do campo desabilitado, secao 7).</summary>
    public static string DicaEmTexto(MotivoSemBusca motivo, CausaDoIndice causa) =>
        string.Join(" ", DicaDoCampoDesabilitado(motivo, causa).Select(p => string.IsNullOrEmpty(p.Apoio) ? p.Destaque : p.Destaque + " " + p.Apoio));

    /// <summary>A causa em linguagem de gente (5.4), sem jargao; o codigo vai so para o log. Causa desconhecida (ainda nao lida) fica sem causa.</summary>
    public static string CausaDaFalha(CausaDoIndice causa) => causa switch
    {
        CausaDoIndice.ExtratorCaiu => "A leitura do texto parou no meio, mais de uma vez.",
        CausaDoIndice.PaginasComErro => "Nenhuma página deixou o texto ser lido.",
        CausaDoIndice.PdfComSenha => "O PDF passou a pedir senha.",
        CausaDoIndice.PdfDanificado => "Uma parte do arquivo está danificada: as páginas abrem, mas o texto delas não pôde ser lido.",
        CausaDoIndice.NaoEPdf => "O arquivo não é mais um PDF.",
        CausaDoIndice.PdfVazio => "O arquivo do PDF está vazio.",
        CausaDoIndice.Inesperada => "Um erro inesperado parou a leitura do texto.",
        _ => string.Empty,
    };

    // ---------- contagem ----------

    /// <summary>Milhar com ponto (14.922).</summary>
    public static string Numero(int n) => n.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');

    /// <summary>"neste livro" so cabe na barra larga (&gt;= 1200) e com N &lt; 1.000 (5.1).</summary>
    public const int LimiteDoNesteLivro = 1000;

    /// <summary>"23 neste livro" / "23" (antes do Enter) e "3 de 7 neste livro" / "3 de 7" (com a atual).</summary>
    public static string Contagem(int total, int? atual, bool larga)
    {
        var corpo = atual is { } n ? $"{Numero(n)} de {Numero(total)}" : Numero(total);
        return larga && total < LimiteDoNesteLivro ? corpo + " neste livro" : corpo;
    }

    // ---------- painel: abas ----------

    public const string AbaResultados = "Resultados";

    public const string AbaMarcasENotas = "Marcas e notas";

    public static string RotuloDaAbaDeResultados(int? total) => total is { } n ? $"{AbaResultados} {Numero(n)}" : AbaResultados;

    public const string NomeDasAbasDeBusca = "Seções da busca";

    public const string NomeDaListaDeResultados = "Resultados da busca";

    // ---------- painel: linhas ----------

    public static string AntesDoEnter(int ocorrencias, int paginas) =>
        $"{Numero(ocorrencias)} {Plural(ocorrencias, "ocorrência", "ocorrências")} em {Numero(paginas)} {Plural(paginas, "página", "páginas")}. Enter leva à primeira a partir desta página.";

    public static string ListaTruncadaNoTopo(int listadas, int total, int paginas) =>
        $"Mostrando as primeiras {Numero(listadas)} de {Numero(total)} ocorrências (em {Numero(paginas)} páginas).";

    public static string FimDaListaTruncada(int listadas, int ultimaPagina) =>
        $"Fim da lista: as primeiras {Numero(listadas)} ocorrências, até a p. {Numero(ultimaPagina)}. As setas andam só por elas; daqui, Enter volta à primeira.";

    public const string FimDaListaTruncadaApoio = "Para chegar às outras, acrescente uma palavra que esteja na mesma página ou busque uma expressão entre aspas.";

    public const string ConsultaTruncada = "O texto era longo: a busca usou só o começo dele (até 12 palavras ou 200 letras).";

    public const string ConsultaVazia = "Sinais e pontuação não entram na busca. Digite uma palavra.";

    /// <summary>"18 das 340 páginas deste livro não têm texto; nelas a busca não encontra nada." (singular: "1 das 340 ... não tem texto; nela ...").</summary>
    public static string PaginasSemTexto(int semTexto, int total) => semTexto == 1
        ? $"1 das {Numero(total)} páginas deste livro não tem texto; nela a busca não encontra nada."
        : $"{Numero(semTexto)} das {Numero(total)} páginas deste livro não têm texto; nelas a busca não encontra nada.";

    public const string OcorrenciaNaoMostrada = "Ela está nesta página, mas não deu para mostrar onde (a palavra pode estar partida no fim de uma linha).";

    public static string NenhumaOcorrenciaDe(string termo) => $"Nenhuma ocorrência de “{termo}” neste livro.";

    private const string DicaDaFrase = "Entre aspas, as palavras precisam estar juntas e nessa ordem. Tente sem as aspas.";

    private const string DicaDeVariasPalavras = "Todas as palavras precisam estar na mesma página. Tente com menos palavras.";

    private const string DicaDaPalavra = "A busca ignora acentos e maiúsculas e aceita o começo da palavra, mas não o fim: tente uma parte menor";

    /// <summary>
    /// A dica unica do sem resultado, pela forma da consulta (5.2, opcao A). Uma palavra: sugere o termo sem as 3 ultimas letras (minimo 3); sem
    /// parte menor possivel (termo de ate 5 letras) a frase termina em "tente uma parte menor.".
    /// </summary>
    public static string DicaDoSemResultado(FormaDaConsulta forma, string? termo = null)
    {
        switch (forma)
        {
            case FormaDaConsulta.FraseEntreAspas:
                return DicaDaFrase;
            case FormaDaConsulta.VariasPalavras:
                return DicaDeVariasPalavras;
            default:
                var parte = termo is { Length: >= 6 } ? termo[..^3] : null;
                return parte is null ? DicaDaPalavra + "." : $"{DicaDaPalavra}, como “{parte}”.";
        }
    }

    // ---------- banco indisponivel ----------

    public const string BancoTitulo = "Não deu para buscar agora";

    public const string BancoCorpo = "A biblioteca não respondeu. Às vezes outro programa, como um antivírus ou uma ferramenta de backup, está usando o arquivo dela. Se não voltar, feche e abra o ALEXANDRIA.";

    public const string TentarDeNovo = "Tentar de novo";

    public const string BancoFaixaOQueHouve = "Não deu para buscar agora.";

    public const string BancoFaixaConsequencia = "A biblioteca não respondeu; tecle Enter no campo para tentar de novo. Se não voltar, feche e abra o ALEXANDRIA.";

    // ---------- faixa da ocorrencia nao mostrada (painel fechado) ----------

    public static string FaixaOcorrenciaOQueHouve(int ordem, int pagina) => $"Ocorrência {Numero(ordem)} na p. {Numero(pagina)}.";

    // ---------- avisos de teclado e nomes ----------

    public const string DispensarAviso = "Dispensar o aviso";

    public const string NomeDoItemDeResultado = "Vai para a ocorrência";

    public static string RotuloDaPagina(int pagina) => $"P. {Numero(pagina)}";

    // ---------- anuncios do leitor de tela (7) ----------

    public static string AnuncioDoResumo(int ocorrencias, int paginas, bool truncado, int listadas) => truncado
        ? $"{Numero(ocorrencias)} ocorrências em {Numero(paginas)} páginas; a lista mostra as primeiras {Numero(listadas)}"
        : $"{Numero(ocorrencias)} {Plural(ocorrencias, "ocorrência", "ocorrências")} em {Numero(paginas)} {Plural(paginas, "página", "páginas")}";

    public static string AnuncioDoSemResultado(string termo) => $"Nenhuma ocorrência de {termo} neste livro";

    public static string AnuncioDaPosicao(int atual, int total, int pagina) => $"{Numero(atual)} de {Numero(total)}, página {Numero(pagina)}";

    public static string AnuncioDaVoltaAoInicio(int atual, int total, int pagina) => AnuncioDaPosicao(atual, total, pagina) + ", voltou ao início do livro";

    public static string AnuncioDaVoltaAoFim(int atual, int total, int pagina) => AnuncioDaPosicao(atual, total, pagina) + ", voltou ao fim do livro";

    /// <summary>Enter na 200a (lista truncada) volta a 1a (6.8).</summary>
    public const string AnuncioDoFimDaListaTruncada = "Fim da lista; voltou à primeira";

    public static string AnuncioDoItem(int pagina, int ordem, int total, string trecho) =>
        $"Página {Numero(pagina)}, ocorrência {Numero(ordem)} de {Numero(total)}: {trecho}";

    public static string AnuncioDaNaoContornada(int ordem, int pagina) => $"Ocorrência {Numero(ordem)}, página {Numero(pagina)}, não contornada na página";

    public const string AnuncioDoBanco = "Não deu para buscar agora";

    private static string Plural(int n, string singular, string plural) => n == 1 ? singular : plural;
}
