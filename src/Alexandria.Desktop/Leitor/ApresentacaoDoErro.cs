namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Os 11 estados de erro de tela cheia do Leitor (LEITOR-ERROS.md seção 3). A tela escolhe só o desenho; o que diz e que botões tem vem de
/// <see cref="ApresentacaoDoErro"/>.
/// </summary>
public enum EstadoDeErroDoLeitor
{
    /// <summary><c>arquivo_ausente</c> (A-01): o PDF sumiu da pasta da biblioteca; o livro e as marcas continuam.</summary>
    ArquivoAusente,

    /// <summary><c>leitor_pdf_protegido_por_senha</c>.</summary>
    PdfSenha,

    /// <summary><c>leitor_pdf_invalido</c>.</summary>
    PdfInvalido,

    /// <summary><c>viewer_indisponivel</c>: as páginas não iniciaram.</summary>
    ViewerIndisponivel,

    /// <summary><c>viewer_nao_respondeu</c>: as páginas demoraram demais.</summary>
    ViewerNaoRespondeu,

    /// <summary><c>viewer_versao_incompativel</c>: instalação incompleta.</summary>
    ViewerVersaoIncompativel,

    /// <summary><c>viewer_caiu</c> (primeira queda do livro nesta sessão do app): "Reabrir na p. N".</summary>
    ViewerCaiu,

    /// <summary><c>viewer_caiu</c> a partir da segunda queda do mesmo livro na mesma sessão do app (texto manda fechar e abrir o app).</summary>
    ViewerCaiuDeNovo,

    /// <summary><c>leitor_falha_ao_abrir</c> e qualquer código inesperado.</summary>
    FalhaAoAbrir,

    /// <summary><c>falha_ao_ler</c>: o banco não respondeu ao abrir (barra sem título).</summary>
    FalhaAoLer,

    /// <summary><c>livro_nao_encontrado</c> (barra sem título).</summary>
    LivroNaoEncontrado,
}

/// <summary>O que um botão do bloco de erro faz.</summary>
public enum AcaoDoErro
{
    /// <summary>Repete a abertura inteira (<see cref="LeitorViewModel.TentarDeNovoCommand"/>).</summary>
    TentarDeNovo,

    /// <summary>"Reabrir na p. N": o mesmo comando de <see cref="TentarDeNovo"/>, com outro rótulo (a posição vem do banco).</summary>
    Reabrir,

    /// <summary>"Abrir a pasta do livro" (<see cref="LeitorViewModel.AbrirPastaDoLivroCommand"/>).</summary>
    AbrirPastaDoLivro,

    /// <summary>"Remover…" (<see cref="LeitorViewModel.RemoverLivroCommand"/>).</summary>
    Remover,

    /// <summary>"Voltar à biblioteca" (<see cref="LeitorViewModel.VoltarCommand"/>).</summary>
    VoltarABiblioteca,

    /// <summary>Alterna o bloco Detalhes (estado da tela; o ViewModel só diz se existe: <see cref="ApresentacaoDoErro.TemDetalhes"/>).</summary>
    Detalhes,

    /// <summary>"Copiar" dentro de Detalhes (<see cref="LeitorViewModel.CopiarDetalhesCommand"/>).</summary>
    Copiar,

    /// <summary>"Abrir pasta de logs" dentro de Detalhes (<see cref="LeitorViewModel.AbrirPastaDeLogsCommand"/>).</summary>
    AbrirPastaDeLogs,
}

/// <summary>O peso visual do botão (as receitas do projeto): um principal por estado, no máximo.</summary>
public enum HierarquiaDoBotao
{
    Principal,
    Secundario,
    Fantasma,
    PerigoContorno,
}

/// <summary>Um botão do bloco de erro. <paramref name="AlinhadoADireita"/>: Remover… e Detalhes encostam à direita do bloco.</summary>
/// <param name="Acao">O que faz.</param>
/// <param name="Rotulo">Texto do botão ("Reabrir na p. 112").</param>
/// <param name="NomeAcessivel">Nome para o leitor de tela ("Reabrir na página 112").</param>
/// <param name="Hierarquia">Principal, secundário, fantasma ou perigo-contorno.</param>
/// <param name="AlinhadoADireita">Vai à direita do bloco.</param>
/// <param name="AjudaAcessivel">HelpText, quando há ("Abre a confirmação").</param>
public sealed record BotaoDoErro(
    AcaoDoErro Acao, string Rotulo, string NomeAcessivel, HierarquiaDoBotao Hierarquia, bool AlinhadoADireita = false, string? AjudaAcessivel = null);

/// <summary>Um parágrafo do bloco de erro; <paramref name="Firme"/> é a linha em mármore ("o que continua salvo").</summary>
public sealed record ParagrafoDoErro(string Texto, bool Firme = false);

/// <summary>
/// Tudo que a tela de erro cheia mostra, já decidido (LEITOR-ERROS.md seções 2.2, 3 e 6). Imutável: quando algo muda (a posição gravada
/// chega depois da queda), o <see cref="LeitorViewModel"/> publica uma nova em <see cref="LeitorViewModel.ApresentacaoDoErro"/>.
/// Nunca contém caminho absoluto nem o texto técnico do catálogo; o nome do PDF é só o nome, cortado no meio acima de 48 caracteres.
/// </summary>
/// <param name="Estado">Qual dos 11 estados.</param>
/// <param name="Codigo">Código estável do erro (<c>viewer_caiu</c>...): só para Detalhes, log e Copiar.</param>
/// <param name="Titulo">Título display 26.</param>
/// <param name="Paragrafos">Corpo, na ordem; um deles é a linha firme em mármore. Vazio em <see cref="EstadoDeErroDoLeitor.LivroNaoEncontrado"/>.</param>
/// <param name="Acoes">Botões da fila, da esquerda para a direita; o primeiro recebe o foco. Inclui Detalhes (à direita) quando há.</param>
/// <param name="FocoInicial">A ação que recebe o foco ao entrar (o primeiro botão).</param>
/// <param name="TemDetalhes">Há o bloco Detalhes recolhível.</param>
/// <param name="LinhasDeDetalhes">"Código: viewer_caiu" e "Detalhes no log: %LOCALAPPDATA%\ALEXANDRIA\logs" (sem caminho de livro).</param>
/// <param name="AcoesDosDetalhes">Copiar e Abrir pasta de logs (dentro de Detalhes aberto).</param>
/// <param name="PaginaParaReabrir">N de "Reabrir na p. N" quando o botão é Reabrir; nulo nos demais.</param>
public sealed record ApresentacaoDoErro(
    EstadoDeErroDoLeitor Estado,
    string Codigo,
    string Titulo,
    IReadOnlyList<ParagrafoDoErro> Paragrafos,
    IReadOnlyList<BotaoDoErro> Acoes,
    AcaoDoErro FocoInicial,
    bool TemDetalhes,
    IReadOnlyList<string> LinhasDeDetalhes,
    IReadOnlyList<BotaoDoErro> AcoesDosDetalhes,
    int? PaginaParaReabrir)
{
    /// <summary>A linha em mármore ("Os marcadores, destaques e notas deste livro continuam salvos."), se houver.</summary>
    public string? LinhaFirme => Paragrafos.FirstOrDefault(p => p.Firme)?.Texto;

    /// <summary>Os parágrafos em sequência, para o <c>HelpText</c> do bloco (leitor de tela).</summary>
    public string TextoCorrido => string.Join(" ", Paragrafos.Select(p => p.Texto));

    /// <summary>O bloco nomeia o livro na barra? (Falso em <c>falha_ao_ler</c> e <c>livro_nao_encontrado</c>: não há título a mostrar.)</summary>
    public bool BarraTemTitulo => Estado is not (EstadoDeErroDoLeitor.FalhaAoLer or EstadoDeErroDoLeitor.LivroNaoEncontrado);

    /// <summary>O painel ficará só de leitura nestes estados a partir do E4 (13.3). No E3-5 continua escondido em todos os erros.</summary>
    public bool PainelSoDeLeituraNoE4 => Estado is EstadoDeErroDoLeitor.ArquivoAusente or EstadoDeErroDoLeitor.PdfSenha or EstadoDeErroDoLeitor.PdfInvalido;
}
