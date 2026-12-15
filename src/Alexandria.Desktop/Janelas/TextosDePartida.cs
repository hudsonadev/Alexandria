using Alexandria.Application.Backup;
using Alexandria.Desktop.Composicao;

namespace Alexandria.Desktop.Janelas;

/// <summary>Papel de um paragrafo: texto comum (tinta2), frase que tranquiliza (marmore) ou linha do log (tinta3, 12).</summary>
public enum PapelDoParagrafo
{
    Texto,
    Firme,
    Log,
}

public abstract record BlocoDePartida;

public sealed record ParagrafoDePartida(string Texto, PapelDoParagrafo Papel = PapelDoParagrafo.Texto) : BlocoDePartida;

/// <summary>Campo de endereco selecionavel (so a janela do WebView2).</summary>
public sealed record EnderecoDePartida(string Url) : BlocoDePartida;

/// <summary>Tudo o que a janela de partida mostra. Funcao pura dos textos: <see cref="TextosDePartida"/>.</summary>
public sealed record ModeloDaJanelaDePartida(
    string Titulo,
    IReadOnlyList<BlocoDePartida> Blocos,
    double Largura,
    string RotuloDaSaida,
    string? PastaDeLogs,
    string? Url,
    bool MostrarMarca,
    string? PastaDoAplicativo = null)
{
    public bool TemEndereco => Url is not null;

    /// <summary>"Abrir a pasta do ALEXANDRIA" (so na restauracao irrecuperavel): a pasta que o botao abre; nunca e escrita na tela.</summary>
    public bool TemPastaDoAplicativo => PastaDoAplicativo is not null;

    public bool TemPastaDeLogs => PastaDeLogs is not null;
}

/// <summary>
/// Os textos das janelas de partida e de falha geral, palavra por palavra como em PARTIDA.md secao 3 (DEC-022). So a versao
/// e o caminho do log vem do aplicativo. O caminho exibido nunca tem o nome do usuario.
/// </summary>
public static class TextosDePartida
{
    public const string UrlDoWebView2 = SequenciaDePartida.UrlDoWebView2;
    public const string CaminhoPadraoDosLogs = @"%LOCALAPPDATA%\ALEXANDRIA\logs";
    public const double LarguraPadrao = 480;
    public const double LarguraDaSegundaInstancia = 400;
    public const double LarguraDoDialogoGeral = 440;

    public const string NadaFoiAlterado = "Nada foi alterado.";
    public const string RotuloCopiar = "Copiar endereço";
    public const string RotuloCopiado = "✓ Copiado";
    public const string RotuloAbrirLogs = "Abrir pasta de logs";

    /// <summary>"%LOCALAPPDATA%\ALEXANDRIA\logs", ou a raiz da variavel de desenvolvimento mais "\logs".</summary>
    public static string CaminhoExibidoDosLogs(string? raizDeDesenvolvimento) =>
        string.IsNullOrWhiteSpace(raizDeDesenvolvimento) ? CaminhoPadraoDosLogs : Path.Combine(raizDeDesenvolvimento, "logs");

    public static ModeloDaJanelaDePartida Para(FalhaDePartida falha)
    {
        ArgumentNullException.ThrowIfNull(falha);
        var log = new ParagrafoDePartida("Detalhes no log: " + CaminhoExibidoDosLogs(falha.RaizDeDesenvolvimento), PapelDoParagrafo.Log);
        var versao = string.IsNullOrWhiteSpace(falha.VersaoDoAplicativo) ? "0.0.0" : falha.VersaoDoAplicativo;

        ModeloDaJanelaDePartida Banco(string titulo, params BlocoDePartida[] corpo) =>
            Montar(titulo, [.. corpo, log], LarguraPadrao, falha.PastaDeLogs);

        return falha.Motivo switch
        {
            MotivoDaFalhaDePartida.WebView2Ausente => Montar(
                "Falta o WebView2 Runtime",
                [
                    Texto("O ALEXANDRIA usa o Microsoft Edge WebView2 Runtime para mostrar as páginas dos livros. Ele não está instalado neste computador."),
                    Firme("Nada foi baixado nem alterado."),
                    Texto("Instale pelo site da Microsoft (gratuito) e abra o ALEXANDRIA de novo:"),
                    new EnderecoDePartida(UrlDoWebView2),
                    Texto("Na página, escolha “Evergreen Bootstrapper”."),
                ],
                LarguraPadrao, pastaDeLogs: null, url: UrlDoWebView2),

            MotivoDaFalhaDePartida.BancoAlheio => Banco(
                "A biblioteca não foi reconhecida",
                Texto("O arquivo alexandria.db, na pasta de dados, foi criado por outro programa ou está danificado."),
                Firme(NadaFoiAlterado),
                Texto("Para começar uma biblioteca vazia, tire esse arquivo da pasta e abra o ALEXANDRIA de novo. Se tiver um backup, restaure depois pelo menu de três pontos, no alto da biblioteca.")),

            MotivoDaFalhaDePartida.BancoMaisNovo => Banco(
                "A biblioteca é de uma versão mais nova",
                Texto($"Ela foi aberta por um ALEXANDRIA mais recente e mudou de formato. Esta versão ({versao}) não consegue lê-la."),
                Firme(NadaFoiAlterado),
                Texto("Instale a versão mais recente do ALEXANDRIA e abra de novo.")),

            MotivoDaFalhaDePartida.BancoDanificado => Banco(
                "A biblioteca está danificada",
                Texto("O banco de dados, onde ficam marcadores, destaques e notas, está danificado e não pode ser lido. Seus PDFs ficam em outra pasta e não são afetados."),
                Firme(NadaFoiAlterado),
                Texto("Para voltar a usar, tire o arquivo alexandria.db da pasta de dados e abra o ALEXANDRIA de novo. A biblioteca recomeça vazia; um backup (.alexandria-backup) traz tudo de volta pelo menu de três pontos, no alto da biblioteca.")),

            MotivoDaFalhaDePartida.BancoEmUso => Banco(
                "A biblioteca está em uso por outro programa",
                Texto("Outro programa está com o arquivo alexandria.db aberto. Em geral é um antivírus ou uma ferramenta de backup, e ele solta o arquivo sozinho."),
                Firme(NadaFoiAlterado),
                Texto("Espere um minuto e abra o ALEXANDRIA de novo. Se continuar, reinicie o computador.")),

            MotivoDaFalhaDePartida.AtualizacaoFalhou => Banco(
                "Não deu para atualizar a biblioteca",
                Texto("Esta versão do ALEXANDRIA precisava ajustar o banco de dados, e o ajuste não terminou. A biblioteca voltou a ser como era antes."),
                Firme(NadaFoiAlterado),
                Texto("Abra o ALEXANDRIA de novo. Se o erro voltar, os detalhes estão no log.")),

            // PROPOSTO (E7-5, Q-10 c; Newt): texto novo, SEM aprovacao do gestor e sem estado desenhado em PARTIDA.md. Mesma forma das outras
            // janelas de banco (titulo, o que houve, "Nada foi alterado.", o que fazer, log).
            MotivoDaFalhaDePartida.CopiaDeSegurancaFalhou => Banco(
                "Não deu para proteger a biblioteca antes de atualizar",
                Texto("Antes de ajustar o banco de dados, o ALEXANDRIA guarda uma cópia de segurança dele, e essa cópia não pôde ser feita. Em geral falta espaço livre no disco, ou a pasta de dados não aceita gravação."),
                Firme(NadaFoiAlterado),
                Texto("Libere espaço no disco e abra o ALEXANDRIA de novo. Se o erro voltar, os detalhes estão no log.")),

            // Sem estado desenhado: o texto atual da partida, so com titulo de janela (Orochi pode rever).
            MotivoDaFalhaDePartida.BancoNaoAbriu => Montar(
                "O ALEXANDRIA não abriu",
                [Texto("Não foi possível abrir o banco de dados do ALEXANDRIA. Seus dados não foram alterados. Verifique se outro programa não está usando o arquivo e tente de novo.")],
                LarguraPadrao, falha.PastaDeLogs),

            // partida-irrecuperavel (BACKUP-RESTAURACAO.md secao 10): a variante vem da pasta que guarda os livros. O botao "Abrir a pasta do
            // ALEXANDRIA" substitui "Abrir pasta de logs" (o log continua citado na ultima linha).
            MotivoDaFalhaDePartida.RestauracaoIrrecuperavel => Montar(
                "A restauração não terminou",
                [
                    Texto("Uma restauração de backup foi interrompida, e o ALEXANDRIA não conseguiu pôr a pasta de dados de volta no lugar."),
                    Firme(NadaFoiApagado),
                    .. VarianteDaRestauracaoIrrecuperavel(falha.PastaDeResgate),
                    log,
                ],
                LarguraPadrao, pastaDeLogs: null, pastaDoAplicativo: falha.PastaDoAplicativo),

            MotivoDaFalhaDePartida.SegundaInstanciaSemResposta => Montar(
                "O ALEXANDRIA já está aberto",
                [Texto("A janela aberta não respondeu. Espere alguns segundos e abra de novo. Se não adiantar, feche o ALEXANDRIA pelo Gerenciador de Tarefas. Uma nota que estava sendo digitada pode se perder.")],
                LarguraDaSegundaInstancia, pastaDeLogs: null),

            MotivoDaFalhaDePartida.Pastas => Montar(
                "O ALEXANDRIA não abriu",
                [Texto("Não foi possível preparar as pastas do ALEXANDRIA. Verifique o espaço em disco e as permissões do seu usuário e tente de novo.")],
                LarguraPadrao, pastaDeLogs: null),

            MotivoDaFalhaDePartida.Log => Montar(
                "O ALEXANDRIA não abriu",
                [Texto("Não foi possível abrir o arquivo de registro (log) do ALEXANDRIA. Verifique o espaço em disco e as permissões do seu usuário e tente de novo.")],
                LarguraPadrao, pastaDeLogs: null),

            MotivoDaFalhaDePartida.RaizInvalida => Montar(
                "O ALEXANDRIA não abriu",
                [Texto($"A pasta de dados indicada em {OpcoesDePartida.VariavelDaRaizDosDados} não é válida. Use um caminho completo, sem \"..\".")],
                LarguraPadrao, pastaDeLogs: null),

            _ => Montar(
                "O ALEXANDRIA não abriu",
                [Texto("O ALEXANDRIA não conseguiu iniciar por um erro inesperado. Seus dados não foram alterados. O detalhe técnico foi gravado no registro (log).")],
                LarguraPadrao, falha.PastaDeLogs),
        };
    }

    public const string NadaFoiApagado = "Nada foi apagado e nenhuma biblioteca vazia foi criada.";
    public const string RotuloAbrirPastaDoAplicativo = "Abrir a pasta do ALEXANDRIA";
    private const string AteLaNaoAbre = "Até lá, ele não abre, para não criar uma biblioteca nova por cima.";

    /// <summary>Onde estao os livros e o que fazer, pela pasta que existe (sem caminho absoluto com nome de usuario).</summary>
    public static IReadOnlyList<BlocoDePartida> VarianteDaRestauracaoIrrecuperavel(PastaDeResgate resgate) => resgate switch
    {
        PastaDeResgate.DadosAnterior =>
        [
            Texto("Seus livros e anotações estão na pasta “dados.anterior”, dentro da pasta do ALEXANDRIA."),
            Texto("Para voltar a usar: feche esta janela, renomeie “dados.anterior” para “dados” e abra o ALEXANDRIA de novo. " + AteLaNaoAbre),
        ],
        PastaDeResgate.AreaDaRestauracao =>
        [
            Texto("Seus livros e anotações estão na pasta “restauracao-…\\dados”, dentro da pasta “temp” do ALEXANDRIA."),
            Texto("Para voltar a usar: feche esta janela, mova essa pasta “dados” para a pasta do ALEXANDRIA e abra o ALEXANDRIA de novo. " + AteLaNaoAbre),
        ],
        _ =>
        [
            Texto("Seus livros e anotações não foram apagados, mas o ALEXANDRIA não encontrou a pasta deles. O log diz o que foi visto."),
            Texto(AteLaNaoAbre),
        ],
    };

    /// <summary>geral-continua: o app segue aberto. Foco em Continuar.</summary>
    public static ModeloDaJanelaDePartida FalhaGeralQueContinua(string? pastaDeLogs) => Montar(
        "O ALEXANDRIA encontrou um erro",
        [
            Texto("O que você estava fazendo pode não ter terminado."),
            Firme("O que já estava salvo continua salvo."),
            new ParagrafoDePartida("Se acontecer de novo, os detalhes estão no log.", PapelDoParagrafo.Log),
        ],
        LarguraDoDialogoGeral, pastaDeLogs, rotuloDaSaida: "Continuar", mostrarMarca: false);

    /// <summary>geral-fecha: o app precisa fechar. Foco em Fechar.</summary>
    public static ModeloDaJanelaDePartida FalhaGeralQueFecha(string? pastaDeLogs) => Montar(
        "O ALEXANDRIA precisa fechar",
        [
            Texto("Um erro inesperado impediu o app de continuar."),
            Firme("O que já estava salvo continua salvo: livros, marcadores, destaques e notas."),
            Texto("Uma nota que estava sendo digitada pode não ter sido salva."),
            new ParagrafoDePartida("Abra o ALEXANDRIA de novo. Se o erro voltar, os detalhes estão no log.", PapelDoParagrafo.Log),
        ],
        LarguraDoDialogoGeral, pastaDeLogs, rotuloDaSaida: "Fechar", mostrarMarca: false);

    private static ParagrafoDePartida Texto(string texto) => new(texto);

    private static ParagrafoDePartida Firme(string texto) => new(texto, PapelDoParagrafo.Firme);

    private static ModeloDaJanelaDePartida Montar(
        string titulo,
        IReadOnlyList<BlocoDePartida> blocos,
        double largura,
        string? pastaDeLogs,
        string? url = null,
        string rotuloDaSaida = "Fechar",
        bool mostrarMarca = true,
        string? pastaDoAplicativo = null) =>
        new(titulo, blocos, largura, rotuloDaSaida, pastaDeLogs, url, mostrarMarca, pastaDoAplicativo);
}
