using System.Globalization;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Desktop.Leitor;

/// <summary>O que o texto do erro precisa saber além do código (tudo já saneado: sem caminho).</summary>
/// <param name="Codigo">Código do erro.</param>
/// <param name="NomeDoArquivo">Nome do PDF na pasta da biblioteca (o fim do caminho relativo); nulo se não se sabe.</param>
/// <param name="PaginaGravada">Última posição gravada de fato (T-2); nulo ou 1 faz o botão dizer "Tentar de novo".</param>
/// <param name="QuedasDoLivro">Quantas vezes o viewer caiu com este livro nesta sessão do app (T-3).</param>
/// <param name="VersaoDoAplicativo">"1.0.0".</param>
public sealed record DadosDoErroDoLeitor(
    CodigoErro Codigo, string? NomeDoArquivo = null, int? PaginaGravada = null, int QuedasDoLivro = 0, string VersaoDoAplicativo = "1.0.0");

/// <summary>
/// Os textos da tela de erro do Leitor (LEITOR-ERROS.md seções 2.2, 3 e 6), em funções puras e testáveis. Nunca usa
/// <see cref="CodigosDeErro.MensagemPadrao"/>: a mensagem técnica do catálogo vai para o log, não para a tela.
/// </summary>
public static class TextosDoErroDoLeitor
{
    public const string FirmeAnotacoes = "Os marcadores, destaques e notas deste livro continuam salvos.";
    public const string FirmeLivroNaBiblioteca = "O livro continua na biblioteca, com seus marcadores, destaques e notas.";
    public const string FirmeNadaAlterado = "Nada foi alterado.";
    public const string FirmeSoAnotacoes = "As anotações deste livro continuam salvas.";
    public const string TentePeloApp = "Tente de novo. Se o erro voltar, feche e abra o ALEXANDRIA.";
    public const string PastaDeLogs = @"%LOCALAPPDATA%\ALEXANDRIA\logs";
    public const int MaximoDoNomeDoArquivo = 48;

    public const string RotuloTentarDeNovo = "Tentar de novo";
    public const string RotuloAbrirPastaDoLivro = "Abrir a pasta do livro";
    public const string RotuloRemover = "Remover…";
    public const string RotuloVoltar = "Voltar à biblioteca";
    public const string RotuloDetalhes = "Detalhes";
    public const string RotuloCopiar = "Copiar";
    public const string RotuloCopiado = "✓ Copiado";
    public const string RotuloAbrirPastaDeLogs = "Abrir pasta de logs";

    /// <summary>Qual dos 11 estados o código pede. Código desconhecido cai em "Não deu para abrir este livro" (nunca na mensagem técnica).</summary>
    public static EstadoDeErroDoLeitor Classificar(CodigoErro codigo, int quedasDoLivro = 0)
    {
        if (codigo.Equals(CodigosDeErro.Armazenamento.ArquivoAusente))
        {
            return EstadoDeErroDoLeitor.ArquivoAusente;
        }

        if (codigo.Equals(CodigosDeErro.Leitor.PdfProtegidoPorSenha))
        {
            return EstadoDeErroDoLeitor.PdfSenha;
        }

        if (codigo.Equals(CodigosDeErro.Leitor.PdfInvalido))
        {
            return EstadoDeErroDoLeitor.PdfInvalido;
        }

        if (codigo.Equals(CodigosDeErro.Leitor.ViewerIndisponivel))
        {
            return EstadoDeErroDoLeitor.ViewerIndisponivel;
        }

        if (codigo.Equals(CodigosDeErro.Leitor.ViewerNaoRespondeu))
        {
            return EstadoDeErroDoLeitor.ViewerNaoRespondeu;
        }

        if (codigo.Equals(CodigosDeErro.Leitor.ViewerVersaoIncompativel))
        {
            return EstadoDeErroDoLeitor.ViewerVersaoIncompativel;
        }

        if (codigo.Equals(CodigosDeErro.Leitor.ViewerCaiu))
        {
            return quedasDoLivro >= 2 ? EstadoDeErroDoLeitor.ViewerCaiuDeNovo : EstadoDeErroDoLeitor.ViewerCaiu;
        }

        if (codigo.Equals(CodigosDeErro.Persistencia.FalhaAoLer))
        {
            return EstadoDeErroDoLeitor.FalhaAoLer;
        }

        return codigo.Equals(CodigosDeErro.Catalogo.LivroNaoEncontrado) ? EstadoDeErroDoLeitor.LivroNaoEncontrado : EstadoDeErroDoLeitor.FalhaAoAbrir;
    }

    /// <summary>Monta título, corpo, botões e Detalhes do estado que o código pede.</summary>
    public static ApresentacaoDoErro Montar(DadosDoErroDoLeitor dados)
    {
        var estado = Classificar(dados.Codigo, dados.QuedasDoLivro);
        var reabrirEm = PaginaParaReabrir(dados.PaginaGravada);
        var nome = NomeCurtoDoArquivo(dados.NomeDoArquivo);
        var arquivo = nome is null ? "O arquivo" : $"O arquivo “{nome}”";

        var (titulo, paragrafos, acoes, temDetalhes) = estado switch
        {
            EstadoDeErroDoLeitor.ArquivoAusente => (
                "O PDF deste livro não está mais na pasta",
                Corpo(
                    $"{arquivo} pode ter sido movido, renomeado ou apagado por fora do ALEXANDRIA.",
                    Firme(FirmeAnotacoes),
                    "Se ele foi apagado, restaure-o pela Lixeira do Windows e tente de novo. Se não precisa mais dele, remova o livro da biblioteca."),
                new[] { Tentar(HierarquiaDoBotao.Secundario), PastaDoLivro(), Remover() },
                false),
            EstadoDeErroDoLeitor.PdfSenha => (
                "Este PDF pede senha",
                Corpo(
                    $"{arquivo} agora está protegido por senha, e o ALEXANDRIA ainda não abre PDF com senha.",
                    Firme(FirmeAnotacoes),
                    "Tire a senha em outro programa, salve o PDF no mesmo lugar e tente de novo."),
                new[] { Tentar(HierarquiaDoBotao.Secundario), PastaDoLivro() },
                false),
            EstadoDeErroDoLeitor.PdfInvalido => (
                "Este PDF não abre no leitor",
                Corpo(
                    "Ele entrou na biblioteca, mas a parte do ALEXANDRIA que mostra as páginas não consegue lê-lo. O arquivo pode estar danificado ou usar um recurso que o leitor ainda não conhece.",
                    Firme(FirmeLivroNaBiblioteca),
                    "Se tiver outra cópia do PDF, baixada ou exportada de novo, importe-a: ela entra como um livro novo."),
                new[] { Voltar() },
                true),
            EstadoDeErroDoLeitor.ViewerIndisponivel => (
                "As páginas não carregaram",
                Corpo("A parte do ALEXANDRIA que mostra as páginas não iniciou.", Firme(FirmeNadaAlterado), TentePeloApp),
                new[] { Tentar(HierarquiaDoBotao.Principal) },
                true),
            EstadoDeErroDoLeitor.ViewerNaoRespondeu => (
                "As páginas não carregaram",
                Corpo("A parte do ALEXANDRIA que mostra as páginas demorou demais para responder.", Firme(FirmeNadaAlterado), TentePeloApp),
                new[] { Tentar(HierarquiaDoBotao.Principal) },
                true),
            EstadoDeErroDoLeitor.ViewerVersaoIncompativel => (
                "As páginas não carregaram",
                Corpo(
                    $"Os arquivos que mostram as páginas não são desta versão do ALEXANDRIA ({dados.VersaoDoAplicativo}). A instalação pode ter ficado incompleta.",
                    Firme(FirmeNadaAlterado),
                    "Instale o ALEXANDRIA de novo. Seus livros e anotações ficam na pasta de dados e não são afetados."),
                new[] { Voltar() },
                true),
            EstadoDeErroDoLeitor.ViewerCaiu => (
                "A leitura foi interrompida",
                Corpo("A parte do ALEXANDRIA que mostra as páginas fechou sem aviso.", Firme(FirmeDaQueda(reabrirEm))),
                new[] { reabrirEm is { } n ? Reabrir(n) : Tentar(HierarquiaDoBotao.Principal) },
                true),
            EstadoDeErroDoLeitor.ViewerCaiuDeNovo => (
                "A leitura foi interrompida",
                Corpo(
                    "A parte do ALEXANDRIA que mostra as páginas fechou sem aviso, pela segunda vez.",
                    Firme(FirmeDaQueda(reabrirEm)),
                    "Se acontecer de novo, feche e abra o ALEXANDRIA."),
                new[] { reabrirEm is { } n ? Reabrir(n) : Tentar(HierarquiaDoBotao.Principal) },
                true),
            EstadoDeErroDoLeitor.FalhaAoAbrir => (
                "Não deu para abrir este livro",
                Corpo("A parte do ALEXANDRIA que mostra as páginas encontrou um erro inesperado ao abrir o PDF.", Firme(FirmeNadaAlterado), TentePeloApp),
                new[] { Tentar(HierarquiaDoBotao.Principal) },
                true),
            EstadoDeErroDoLeitor.FalhaAoLer => (
                "Não deu para abrir este livro",
                Corpo(
                    "A biblioteca não respondeu ao buscar as informações dele. Às vezes outro programa, como um antivírus ou uma ferramenta de backup, está usando o arquivo dela.",
                    Firme(FirmeNadaAlterado),
                    "Espere alguns segundos e tente de novo."),
                new[] { Tentar(HierarquiaDoBotao.Principal) },
                true),
            _ => (
                "Este livro não está mais na biblioteca",
                (IReadOnlyList<ParagrafoDoErro>)[],
                new[] { Voltar() },
                false),
        };

        var botoes = acoes.ToList();
        var linhas = new List<string>();
        var dosDetalhes = new List<BotaoDoErro>();
        if (temDetalhes)
        {
            botoes.Add(new BotaoDoErro(AcaoDoErro.Detalhes, RotuloDetalhes, "Detalhes do erro", HierarquiaDoBotao.Fantasma, AlinhadoADireita: true));
            linhas.Add($"Código: {dados.Codigo.Valor}");
            linhas.Add($"Detalhes no log: {PastaDeLogs}");
            dosDetalhes.Add(new BotaoDoErro(AcaoDoErro.Copiar, RotuloCopiar, "Copiar detalhes do erro", HierarquiaDoBotao.Fantasma));
            dosDetalhes.Add(new BotaoDoErro(AcaoDoErro.AbrirPastaDeLogs, RotuloAbrirPastaDeLogs, RotuloAbrirPastaDeLogs, HierarquiaDoBotao.Fantasma));
        }

        var usaReabrir = acoes[0].Acao == AcaoDoErro.Reabrir;
        return new ApresentacaoDoErro(
            estado, dados.Codigo.Valor, titulo, paragrafos, botoes, botoes[0].Acao, temDetalhes, linhas, dosDetalhes, usaReabrir ? reabrirEm : null);
    }

    /// <summary>"ALEXANDRIA 1.0.0 · Leitor · viewer_caiu · 2026-12-10 14:32" (sem título do livro, sem caminho; hora local).</summary>
    public static string TextoParaCopiar(string versaoDoAplicativo, CodigoErro codigo, DateTimeOffset horaLocal) =>
        string.Create(CultureInfo.InvariantCulture, $"ALEXANDRIA {versaoDoAplicativo} · Leitor · {codigo.Valor} · {horaLocal:yyyy-MM-dd HH:mm}");

    /// <summary>
    /// O nome do PDF para a tela: nunca o caminho (só o último segmento); acima de 48 caracteres corta no meio, deixando o fim
    /// (e a extensão) visível: "um-nome-muito-…-final.pdf". Nulo ou vazio devolve nulo.
    /// </summary>
    public static string? NomeCurtoDoArquivo(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            return null;
        }

        var fim = nome.LastIndexOfAny(['/', '\\']);
        var puro = (fim < 0 ? nome : nome[(fim + 1)..]).Trim();
        if (puro.Length == 0)
        {
            return null;
        }

        if (puro.Length <= MaximoDoNomeDoArquivo)
        {
            return puro;
        }

        const int disponivel = MaximoDoNomeDoArquivo - 1; // uma posição é o "…"
        var cauda = disponivel / 2;
        var cabeca = disponivel - cauda;
        return puro[..cabeca] + "…" + puro[^cauda..];
    }

    /// <summary>N de "Reabrir na p. N": 2 ou mais. Nulo (e 1) vira "Tentar de novo".</summary>
    public static int? PaginaParaReabrir(int? paginaGravada) => paginaGravada is >= 2 ? paginaGravada : null;

    private static string FirmeDaQueda(int? pagina) =>
        pagina is { } n
            ? string.Create(CultureInfo.InvariantCulture, $"Sua posição na p. {n} e as anotações deste livro continuam salvas.")
            : FirmeSoAnotacoes;

    private static ParagrafoDoErro Firme(string texto) => new(texto, Firme: true);

    private static IReadOnlyList<ParagrafoDoErro> Corpo(params object[] partes) =>
        [.. partes.Select(p => p as ParagrafoDoErro ?? new ParagrafoDoErro((string)p))];

    private static BotaoDoErro Tentar(HierarquiaDoBotao hierarquia) =>
        new(AcaoDoErro.TentarDeNovo, RotuloTentarDeNovo, RotuloTentarDeNovo, hierarquia);

    private static BotaoDoErro Reabrir(int pagina) =>
        new(AcaoDoErro.Reabrir, string.Create(CultureInfo.InvariantCulture, $"Reabrir na p. {pagina}"),
            string.Create(CultureInfo.InvariantCulture, $"Reabrir na página {pagina}"), HierarquiaDoBotao.Principal);

    private static BotaoDoErro PastaDoLivro() =>
        new(AcaoDoErro.AbrirPastaDoLivro, RotuloAbrirPastaDoLivro, RotuloAbrirPastaDoLivro, HierarquiaDoBotao.Fantasma);

    private static BotaoDoErro Remover() =>
        new(AcaoDoErro.Remover, RotuloRemover, "Remover o livro da biblioteca…", HierarquiaDoBotao.PerigoContorno, AlinhadoADireita: true, AjudaAcessivel: "Abre a confirmação");

    private static BotaoDoErro Voltar() =>
        new(AcaoDoErro.VoltarABiblioteca, RotuloVoltar, RotuloVoltar, HierarquiaDoBotao.Secundario);
}
