using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>Posse da instancia unica de mentira: so diz se e a primeira.</summary>
internal sealed class PosseFalsa(bool ehPrimeira) : IPosseDaInstancia
{
    public bool EhPrimeira { get; } = ehPrimeira;
}

/// <summary>
/// Onde as pastas estao, em cada ponto de uma troca. Todas partem do mesmo par (biblioteca ANTIGA em <c>dados</c>, biblioteca NOVA na area
/// preparada) e so mudam de lugar.
/// </summary>
internal enum Disposicao
{
    /// <summary>dados = antiga; area\dados = nova (nada foi renomeado).</summary>
    Inicio,

    /// <summary>dados ausente; dados.anterior = antiga; area\dados = nova (entre as duas renomeacoes).</summary>
    Entre,

    /// <summary>dados = nova; dados.anterior = antiga; area sem dados (depois das duas renomeacoes).</summary>
    Depois,

    /// <summary>dados = nova; sem dados.anterior; area sem dados (depois da limpeza da copia anterior).</summary>
    Limpo,

    /// <summary>dados = antiga; sem dados.anterior; area sem dados (a restauracao foi desfeita).</summary>
    Desfeito,
}

/// <summary>
/// Uma raiz de aplicativo CLONADA do modelo: dados (biblioteca antiga), temp\restauracao-id (biblioteca nova + diario pronto-para-trocar),
/// config.json e logs. Cada teste mexe so na sua copia. Tudo dentro de uma pasta temporaria.
/// </summary>
internal sealed class RaizClonada : IDisposable
{
    private readonly RaizTemporaria _raiz = new();

    public RaizClonada(CenarioDeRestauracao modelo)
    {
        Modelo = modelo;
        Pastas = new PastasDoAplicativo(Path.Combine(_raiz.Caminho, "app"));
        CenarioDeRestauracao.CopiarPasta(modelo.Pastas.Raiz, Pastas.Raiz);
    }

    public CenarioDeRestauracao Modelo { get; }

    public PastasDoAplicativo Pastas { get; }

    public string Area => Path.Combine(Pastas.Raiz, modeloArea);

    private string modeloArea => Modelo.AreaNaRaiz ? "restauracao-" + Modelo.Id.ToString("N") : Path.Combine("temp", "restauracao-" + Modelo.Id.ToString("N"));

    public string AreaDados => Path.Combine(Area, "dados");

    public string Diario => Path.Combine(Area, "diario.json");

    public string Anterior => Path.Combine(Pastas.Raiz, "dados.anterior");

    public string Raiz => _raiz.Caminho;

    public OpcoesDaRecuperacao Opcoes(Action<PassoDaRecuperacao, bool>? gancho = null, Action<string, string>? mover = null) => new()
    {
        Esperar = _ => { },
        Gancho = gancho,
        IdentificarVolume = Modelo.IdentificarVolume,
        MoverPasta = mover ?? MovedorAtomico.MoverPasta,
    };

    public ResultadoDaRecuperacao Recuperar(OpcoesDaRecuperacao? opcoes = null, bool ehPrimeira = true) =>
        new RecuperacaoDeRestauracao(Pastas, TimeProvider.System, opcoes ?? Opcoes()).Executar(new PosseFalsa(ehPrimeira));

    public IReadOnlyList<ItemDaArvore> ArvoreDosDados() => RestauracaoDeTeste.Arvore(Pastas.Dados);

    public IReadOnlyList<ItemDaArvore> ArvoreDeTudo() => RestauracaoDeTeste.Arvore(Pastas.Raiz);

    public DiarioDaRestauracao LerDiario()
    {
        var leitura = ArquivoDoDiario.Ler(Area, Modelo.Id, Modelo.AreaNaRaiz);
        Assert.NotNull(leitura.Diario);
        return leitura.Diario;
    }

    public void GravarDiario(DiarioDaRestauracao diario) =>
        ArquivoDoDiario.Gravar(Area, diario, ArquivoDoDiario.CriarTemporarioPadrao, aposOTemporario: null);

    /// <summary>Poe as pastas fisicamente na disposicao pedida e grava o diario no estado pedido.</summary>
    public RaizClonada Montar(EstadoDoDiario estado, Disposicao disposicao, string? erro = null)
    {
        switch (disposicao)
        {
            case Disposicao.Inicio:
                break;
            case Disposicao.Entre:
                Directory.Move(Pastas.Dados, Anterior);
                break;
            case Disposicao.Depois:
                Directory.Move(Pastas.Dados, Anterior);
                Directory.Move(AreaDados, Pastas.Dados);
                break;
            case Disposicao.Limpo:
                Directory.Move(Pastas.Dados, Anterior);
                Directory.Move(AreaDados, Pastas.Dados);
                Directory.Delete(Anterior, recursive: true);
                break;
            case Disposicao.Desfeito:
                Directory.Delete(AreaDados, recursive: true);
                break;
        }

        var diario = LerDiarioSeExiste() ?? throw new InvalidOperationException("sem diario");
        GravarDiario(diario with { Estado = estado, Erro = erro });
        return this;
    }

    private DiarioDaRestauracao? LerDiarioSeExiste() => ArquivoDoDiario.Ler(Area, Modelo.Id, Modelo.AreaNaRaiz).Diario;

    /// <summary>Pastas e arquivos que a restauracao nao pode deixar para tras (nem com falha nem com sucesso).</summary>
    public List<string> Sobras() =>
        [.. new[] { Pastas.Raiz, Pastas.Temporaria }
            .Where(Directory.Exists)
            .SelectMany(p => Directory.EnumerateFileSystemEntries(p))
            .Select(Path.GetFileName)
            .Where(n => n is not null && (n.StartsWith("restauracao-", StringComparison.Ordinal) || n.StartsWith("dados.", StringComparison.Ordinal)))
            .Select(n => n!)];

    public void Dispose() => _raiz.Dispose();
}

/// <summary>
/// O modelo: uma biblioteca de verdade (livros com PDF, destaques, notas, marcadores, FTS), um backup dela, uma biblioteca DIFERENTE
/// em uso (um livro a mais, mais destaques) e a restauracao PREPARADA e AGENDADA pelo <see cref="RestaurarBackup"/> real (diario
/// pronto-para-trocar). As arvores antiga (dados) e nova (area) sao fotografadas aqui para os testes compararem byte a byte.
/// </summary>
internal sealed class CenarioDeRestauracao : IDisposable
{
    private readonly AmbienteDeBackup _ambiente;
    private Func<string, string?> _identificarVolume = VolumeDoWindows.Identificar;

    private CenarioDeRestauracao(AmbienteDeBackup ambiente)
    {
        _ambiente = ambiente;
        Pastas = ambiente.Pastas;
    }

    public PastasDoAplicativo Pastas { get; }

    public Guid Id { get; private set; }

    public bool AreaNaRaiz { get; private set; }

    public IReadOnlyList<ItemDaArvore> Antiga { get; private set; } = [];

    public IReadOnlyList<ItemDaArvore> Nova { get; private set; } = [];

    public ContagensDoBackup ContagensDaAntiga { get; private set; } = new(0, 0, 0, 0);

    public ContagensDoBackup ContagensDaNova { get; private set; } = new(0, 0, 0, 0);

    public RestauracaoAgendada Agendada { get; private set; } = null!;

    public string ConfigJson { get; private set; } = "";

    public string Backup { get; private set; } = "";

    public Func<string, string?> IdentificarVolume => caminho => _identificarVolume(caminho);

    /// <param name="livrosNoBackup">Livros da biblioteca que vira o backup (a que fica em dados tem um a mais).</param>
    /// <param name="areaNaRaiz">Simula <c>temp\</c> em outro volume: a area fica na raiz do aplicativo, irma de <c>dados\</c>.</param>
    public static async Task<CenarioDeRestauracao> CriarAsync(int livrosNoBackup = 2, bool areaNaRaiz = false)
    {
        var cenario = new CenarioDeRestauracao(new AmbienteDeBackup()) { AreaNaRaiz = areaNaRaiz };
        await cenario.MontarAsync(livrosNoBackup, areaNaRaiz);
        return cenario;
    }

    private async Task MontarAsync(int livrosNoBackup, bool areaNaRaiz)
    {
        var a = _ambiente;
        Backup = await RestauracaoDeTeste.CriarBackupBomAsync(a, livrosNoBackup, tamanhoDoPdf: 40_000);
        ContagensDaNova = (await a.Banco.ContarEmUsoAsync(CancellationToken.None));

        // A biblioteca em uso depois do backup: mais um livro, com destaques, notas e marcadores. E o que a restauracao vai substituir.
        var extra = await a.SemearLivroAsync("Livro posterior ao backup", 33_000, semente: 77, nomeOriginal: "Posterior.pdf");
        a.Biblioteca.SemearDependentes(extra, destaques: 4, notasSoltas: 2, marcadores: 3, paginas: 2);
        a.EscreverArquivosQueNaoEntram();
        ContagensDaAntiga = await a.Banco.ContarEmUsoAsync(CancellationToken.None);
        ConfigJson = File.ReadAllText(Pastas.ArquivoDeConfiguracao);

        var opcoesDoPreparo = new OpcoesDoBackup();
        if (areaNaRaiz)
        {
            // temp\ em outro volume: so a raiz do aplicativo e do mesmo volume de dados\.
            _identificarVolume = caminho => Path.GetFullPath(caminho).StartsWith(Pastas.Temporaria, StringComparison.OrdinalIgnoreCase) ? "VOLUME-DE-FORA" : "VOLUME-DO-APP";
            opcoesDoPreparo = new OpcoesDoBackup { IdentificarVolume = IdentificarVolume };
        }

        var preparar = RestauracaoDeTeste.Preparar(a, opcoesDoPreparo);
        var restaurar = new RestaurarBackup(Pastas, preparar, a.Relogio, new OpcoesDaRecuperacao());
        var agendada = await restaurar.ExecutarAsync(Backup, null, CancellationToken.None);
        Assert.True(agendada.Sucesso, agendada.Sucesso ? "" : agendada.Erro.Mensagem);
        Agendada = agendada.Valor;
        Id = Agendada.Id;

        Antiga = RestauracaoDeTeste.Arvore(Pastas.Dados);
        var area = Path.Combine(areaNaRaiz ? Pastas.Raiz : Pastas.Temporaria, "restauracao-" + Id.ToString("N"));
        Nova = RestauracaoDeTeste.Arvore(Path.Combine(area, "dados"));
        Assert.NotEqual(Antiga, Nova);
    }

    public RaizClonada Clonar() => new(this);

    public static void CopiarPasta(string origem, string destino)
    {
        Directory.CreateDirectory(destino);
        foreach (var arquivo in Directory.EnumerateFiles(origem))
        {
            File.Copy(arquivo, Path.Combine(destino, Path.GetFileName(arquivo)));
        }

        foreach (var pasta in Directory.EnumerateDirectories(origem))
        {
            CopiarPasta(pasta, Path.Combine(destino, Path.GetFileName(pasta)));
        }
    }

    /// <summary>Todo item de <paramref name="obtido"/> e igual a <paramref name="esperado"/> (tamanho e SHA-256 de cada arquivo, nada a mais, nada a menos).</summary>
    public static void AssertArvore(IReadOnlyList<ItemDaArvore> esperado, IReadOnlyList<ItemDaArvore> obtido, string descricao) =>
        RestauracaoDeTeste.AssertIgual(esperado, obtido, descricao);

    public void Dispose() => _ambiente.Dispose();
}
