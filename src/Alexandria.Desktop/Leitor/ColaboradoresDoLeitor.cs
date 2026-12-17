using Alexandria.Application.Busca;
using Alexandria.Application.Capas;
using Alexandria.Application.Extracao;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Servicos;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Os colaboradores do <see cref="LeitorViewModel"/> que entraram no E3-5 (erros do Leitor, desfazer do marcador e Ctrl+O). Todos opcionais
/// para o ViewModel poder ser montado só com o que o teste usa; sem um deles, a função correspondente não faz nada (e o que falha, falha
/// de forma tipada, nunca com exceção). No app todos vêm do contêiner de DI.
/// </summary>
public sealed class ColaboradoresDoLeitor
{
    /// <summary>Título, autor, nome do PDF e caminho relativo quando a abertura falha antes de entregar a sessão (T-1).</summary>
    public IIdentificarLivro? Identificar { get; init; }

    /// <summary>Desfazer a exclusão de marcador.</summary>
    public IReinserirMarcador? Reinserir { get; init; }

    /// <summary>Destacar a selecao (E4-2).</summary>
    public ICriarDestaque? CriarDestaque { get; init; }

    /// <summary>Carregar os destaques do livro ao abrir (E4-2).</summary>
    public IListarDestaquesDoLivro? ListarDestaques { get; init; }

    /// <summary>Excluir destaque (E4-2; E4-3 liga ao painel).</summary>
    public IExcluirDestaque? ExcluirDestaque { get; init; }

    /// <summary>Excluir destaque devolvendo a linha excluida, para o desfazer de 5 s (E7-5, A-05). Contrato pronto; a tela liga depois.</summary>
    public IExcluirDestaqueComDesfazer? ExcluirDestaqueComDesfazer { get; init; }

    /// <summary>Desfazer a exclusao de destaque a partir do instantaneo devolvido por <see cref="ExcluirDestaqueComDesfazer"/> (E7-5, A-05).</summary>
    public IDesfazerExclusaoDeDestaque? DesfazerExclusaoDeDestaque { get; init; }

    /// <summary>Conferir em segundo plano se o PDF do livro mudou desde a importacao (E7-5): chamar DEPOIS de o viewer abrir o documento.</summary>
    public IConferirArquivoDoLivro? ConferirArquivo { get; init; }

    /// <summary>Dispensar a faixa de arquivo alterado para a versao atual do arquivo (E7-5).</summary>
    public IDispensarAvisoDeArquivoAlterado? DispensarAvisoDeArquivoAlterado { get; init; }

    /// <summary>Criar notas: de selecao (Anotar), de pagina e de destaque (E4-3).</summary>
    public ICriarNota? CriarNota { get; init; }

    /// <summary>Gravar o texto da nota (autosave, E4-3).</summary>
    public IAtualizarNota? AtualizarNota { get; init; }

    /// <summary>Excluir nota (E4-3).</summary>
    public IExcluirNota? ExcluirNota { get; init; }

    /// <summary>Carregar as notas do livro ao abrir (E4-3).</summary>
    public IListarNotasDoLivro? ListarNotas { get; init; }

    /// <summary>Tempos do autosave das notas (debounce de 600 ms, espera maxima); nulo = os padroes. Os testes usam tempos controlados.</summary>
    public OpcoesDoGravadorDeNota? OpcoesDoGravadorDeNota { get; init; }

    /// <summary>Ler a escolha da capa do livro aberto (o item do menu da pagina fica desabilitado quando a pagina ja e a capa; 1.1.0).</summary>
    public IObterCapaDoLivro? ObterCapa { get; init; }

    /// <summary>Gravar "Usar esta pagina como capa" (1.1.0).</summary>
    public IDefinirCapaDoLivro? DefinirCapa { get; init; }

    /// <summary>Importar (Ctrl+O) e remover (erro "arquivo ausente") pela Estante.</summary>
    public IPonteDaEstante? Estante { get; init; }

    /// <summary>O seletor de PDFs do Windows (Ctrl+O). Nos testes, um falso: nunca o diálogo real.</summary>
    public ISeletorDeArquivos? Seletor { get; init; }

    /// <summary>"Abrir a pasta do livro" e "Abrir pasta de logs".</summary>
    public IExploradorDeArquivos? Explorador { get; init; }

    /// <summary>Resolve as pastas a abrir sem expor caminho ao ViewModel.</summary>
    public IPastasDoLeitor? Pastas { get; init; }

    /// <summary>"Copiar" dos Detalhes.</summary>
    public IAreaDeTransferencia? Area { get; init; }

    /// <summary>A thread da interface, para os temporizadores (desfazer, "Copiado"). Nulo: executa na hora (testes).</summary>
    public IDespachanteDaUi? Ui { get; init; }

    /// <summary>Busca no livro (E5-4). Sem ele o campo de busca nao faz nada (testes que nao usam a busca).</summary>
    public IBuscarNoLivro? Busca { get; init; }

    /// <summary>
    /// Andamento da reindexacao em segundo plano (E5-5, A-07): com um livro aberto em "Busca ainda nao preparada" ou "nao deu para preparar", o Leitor relê o estado do
    /// indice quando a fila termina esse livro e libera o campo. Nulo = o campo so muda ao reabrir o livro.
    /// </summary>
    public IObservarReindexacao? Reindexacao { get; init; }

    /// <summary>Construtor PURO de consulta: so serve para saber, antes de buscar, se o ultimo termo ja tem 3 letras (busca ao digitar).</summary>
    public IConstrutorDeConsultaFts? ConstrutorDeConsulta { get; init; }

    /// <summary>Tempos da busca (250 ms ao digitar, "Buscando..." depois de 300 ms, anuncio depois de 700 ms); os testes usam o relogio manual com os padroes.</summary>
    public OpcoesDaBusca OpcoesDaBusca { get; init; } = new();

    /// <summary>"1.0.0" (texto de <c>viewer_versao_incompativel</c> e do Copiar).</summary>
    public string VersaoDoAplicativo { get; init; } = "1.0.0";
}

/// <summary>Tempos da busca no Leitor (<c>BUSCA-NO-LEITOR.md</c> 3.3 e 7): 250 ms depois da ultima tecla; "Buscando..." so se passar de 300 ms; anuncio ao leitor de tela depois de 700 ms sem digitar.</summary>
public sealed record OpcoesDaBusca
{
    public TimeSpan AtrasoAoDigitar { get; init; } = TimeSpan.FromMilliseconds(250);

    public TimeSpan PrazoParaDizerBuscando { get; init; } = TimeSpan.FromMilliseconds(300);

    public TimeSpan PrazoDoAnuncio { get; init; } = TimeSpan.FromMilliseconds(700);
}
