using Alexandria.Application.Backup;

namespace Alexandria.Desktop.Composicao;

/// <summary>Por que o aplicativo nao abriu. Cada motivo tem sua janela (PARTIDA.md secao 3, <c>Janelas/TextosDePartida</c>).</summary>
public enum MotivoDaFalhaDePartida
{
    /// <summary>Estado <c>webview2</c>.</summary>
    WebView2Ausente,

    /// <summary>Estado <c>banco-alheio</c>: nao e SQLite ou e SQLite de outro programa (NOTADB nao distingue de danificado).</summary>
    BancoAlheio,

    /// <summary>Estado <c>banco-novo</c>.</summary>
    BancoMaisNovo,

    /// <summary>Estado <c>banco-danificado</c>: SQLITE_CORRUPT ou quick_check com problemas.</summary>
    BancoDanificado,

    /// <summary>Estado <c>banco-em-uso</c>: SQLITE_BUSY, SQLITE_LOCKED ou arquivo bloqueado ao abrir.</summary>
    BancoEmUso,

    /// <summary>Estado <c>banco-atualizacao</c>: script adulterado, estado inconsistente ou migracao que falhou e foi desfeita.</summary>
    AtualizacaoFalhou,

    /// <summary>
    /// A copia de seguranca do banco, feita antes de atualizar a biblioteca (DATA-MODEL 5.3), nao pode ser feita ou nao passou na verificacao.
    /// A atualizacao NAO foi aplicada. Texto PROPOSTO (precisa de aprovacao do gestor).
    /// </summary>
    CopiaDeSegurancaFalhou,

    /// <summary>O banco nao abriu por motivo que nao tem janela propria (texto atual da partida).</summary>
    BancoNaoAbriu,

    /// <summary>Estado <c>segunda</c>: a primeira instancia nao respondeu em 5 s.</summary>
    SegundaInstanciaSemResposta,

    /// <summary>Nao deu para criar as pastas (janela pequena, so Fechar).</summary>
    Pastas,

    /// <summary>Nao deu para abrir o arquivo de log (janela pequena, so Fechar).</summary>
    Log,

    /// <summary>ALEXANDRIA_RAIZ_DE_DADOS invalida (so em desenvolvimento).</summary>
    RaizInvalida,

    /// <summary>
    /// A restauracao de backup foi interrompida e a pasta de dados nao pode ser refeita com seguranca (E6-4). Nada foi apagado e nenhuma
    /// biblioteca vazia foi criada por cima.
    /// </summary>
    RestauracaoIrrecuperavel,

    /// <summary>Qualquer outra falha da partida.</summary>
    Inesperada,
}

/// <summary>
/// O que a janela de falha de partida precisa. <paramref name="PastaDeLogs"/> e a pasta real (para abrir no Explorer) e e nula
/// quando ainda nao ha log; <paramref name="RaizDeDesenvolvimento"/> so existe com ALEXANDRIA_RAIZ_DE_DADOS (o caminho exibido
/// e a raiz da variavel; sem ela e sempre %LOCALAPPDATA%\ALEXANDRIA\logs, sem o nome do usuario).
/// <paramref name="PastaDeResgate"/> so vale em <see cref="MotivoDaFalhaDePartida.RestauracaoIrrecuperavel"/>: qual pasta guarda os livros
/// (<c>dados.anterior</c>, a area da restauracao ou nenhuma), para a janela dizer o passo certo sem caminho absoluto (E6-5, T-8).
/// <paramref name="PastaDoAplicativo"/> e a pasta do ALEXANDRIA (a raiz, com <c>logs</c>, <c>dados.anterior</c> e <c>temp</c>): o botao
/// "Abrir a pasta do ALEXANDRIA" da janela de restauracao irrecuperavel a abre no Explorer; o caminho nunca e escrito na tela.
/// </summary>
public sealed record FalhaDePartida(
    MotivoDaFalhaDePartida Motivo,
    string? PastaDeLogs = null,
    string? RaizDeDesenvolvimento = null,
    string VersaoDoAplicativo = "0.0.0",
    PastaDeResgate PastaDeResgate = PastaDeResgate.Nenhuma,
    string? PastaDoAplicativo = null);
