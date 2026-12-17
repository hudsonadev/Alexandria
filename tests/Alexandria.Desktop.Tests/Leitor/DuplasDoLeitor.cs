using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Linha do tempo compartilhada pelos fakes: o teste confere a ORDEM do que o ViewModel fez.</summary>
internal sealed class Registro
{
    private readonly List<string> _linhas = [];

    public IReadOnlyList<string> Linhas
    {
        get
        {
            lock (_linhas)
            {
                return [.. _linhas];
            }
        }
    }

    public void Anotar(string linha)
    {
        lock (_linhas)
        {
            _linhas.Add(linha);
        }
    }

    public int Contar(string prefixo) => Linhas.Count(l => l.StartsWith(prefixo, StringComparison.Ordinal));
}

internal sealed class ShellFalso(Registro registro) : IShell
{
    public int Leitores { get; private set; }

    public int Estantes { get; private set; }

    public void MostrarLeitor()
    {
        Leitores++;
        registro.Anotar("shell:leitor");
    }

    public void MostrarEstante()
    {
        Estantes++;
        registro.Anotar("shell:estante");
    }
}

/// <summary>Viewer de mentira: o teste decide quando abrir termina, falha ou fica pendurado, e dispara os eventos do viewer.</summary>
internal sealed class ViewerFalso(Registro registro, string nome = "v1") : IViewerDoLeitor
{
    public EstadoDoViewer Estado { get; set; } = EstadoDoViewer.Pronto;

    public List<PedidoDeAbertura> Pedidos { get; } = [];

    public int Fechamentos { get; private set; }

    public List<int> PaginasPedidas { get; } = [];

    public List<ZoomDoViewer> ZoomsPedidos { get; } = [];

    public int TotalDePaginas { get; set; } = 340;

    public Func<PedidoDeAbertura, CancellationToken, Task<Resultado<AberturaDoDocumento>>>? AoAbrir { get; set; }

    public Func<Task<Resultado>>? AoFechar { get; set; }

    public event Action<PosicaoMudou>? AoMudarPosicao;

    public event Action<PosicaoRestaurada>? AoRestaurarPosicao;

    public event Action<string>? AoPressionarAtalho;

    public event Action<SelecaoDoLeitor>? AoMudarSelecao;

    public event Action<AcaoDaSelecao>? AoAcionarSelecao;

    public event Action<Guid>? AoClicarDestaque;

    public event Action<Guid>? AoClicarPino;

    public event Action<OcorrenciaMarcada>? AoMarcarOcorrencia;

    public event Action<MenuDaPaginaPedido>? AoPedirMenuDaPagina;

    public void DispararMenuDaPagina(MenuDaPaginaPedido pedido) => AoPedirMenuDaPagina?.Invoke(pedido);

    public event Action<Erro>? AoFalhar;

    /// <summary>Comandos de busca que o Leitor mandou ao viewer (E5-4): termos, prefixo, atual e o id de correlacao, e quantas vezes limpou.</summary>
    public List<(IReadOnlyList<string> Termos, bool Prefixo, OcorrenciaAtual? Atual, string? Id)> OcorrenciasDefinidas { get; } = [];

    public int OcorrenciasLimpas { get; private set; }

    public bool RecusarOcorrencias { get; set; }

    public Task<Resultado> DefinirOcorrenciasAsync(IReadOnlyList<string> termos, bool prefixoNoUltimoTermo, OcorrenciaAtual? atual = null, string? id = null)
    {
        if (RecusarOcorrencias)
        {
            return Task.FromResult(Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ComandoInvalido)));
        }

        OcorrenciasDefinidas.Add((termos, prefixoNoUltimoTermo, atual, id));
        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado> LimparOcorrenciasAsync()
    {
        OcorrenciasLimpas++;
        return Task.FromResult(Resultado.Ok());
    }

    /// <summary>O teste imita a resposta do viewer a um definirOcorrencias com atual.</summary>
    public void DispararOcorrenciaMarcada(OcorrenciaMarcada evento) => AoMarcarOcorrencia?.Invoke(evento);

    public async Task<Resultado<AberturaDoDocumento>> AbrirAsync(PedidoDeAbertura pedido, CancellationToken ct = default)
    {
        Pedidos.Add(pedido);
        registro.Anotar($"{nome}:abrir:{pedido.CaminhoRelativo}");
        Estado = EstadoDoViewer.Abrindo;
        var resultado = AoAbrir is null
            ? Resultado<AberturaDoDocumento>.Ok(new AberturaDoDocumento(TotalDePaginas))
            : await AoAbrir(pedido, ct);
        Estado = resultado.Sucesso ? EstadoDoViewer.Aberto : EstadoDoViewer.Pronto;
        return resultado;
    }

    public async Task<Resultado> FecharAsync(CancellationToken ct = default)
    {
        Fechamentos++;
        registro.Anotar($"{nome}:fechar");
        if (AoFechar is not null)
        {
            return await AoFechar();
        }

        if (Estado == EstadoDoViewer.Indisponivel)
        {
            return Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerIndisponivel));
        }

        Estado = EstadoDoViewer.Pronto;
        return Resultado.Ok();
    }

    public bool RecusarPagina { get; set; }

    public bool RecusarZoom { get; set; }

    public Task<Resultado> IrParaPaginaAsync(int pagina, double? fracao = null)
    {
        if (RecusarPagina)
        {
            return Task.FromResult(Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ComandoInvalido)));
        }

        PaginasPedidas.Add(pagina);
        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado> DefinirZoomAsync(ZoomDoViewer zoom)
    {
        if (RecusarZoom)
        {
            return Task.FromResult(Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ComandoInvalido)));
        }

        ZoomsPedidos.Add(zoom);
        return Task.FromResult(Resultado.Ok());
    }

    public void Mudou(int pagina, double fracao = 0, ZoomDoViewer? zoom = null) =>
        AoMudarPosicao?.Invoke(new PosicaoMudou(pagina, fracao, zoom ?? ZoomDoViewer.AjustarALargura));

    public void Restaurou(int pagina, double fracao = 0, ZoomDoViewer? zoom = null) =>
        AoRestaurarPosicao?.Invoke(new PosicaoRestaurada(pagina, fracao, zoom ?? ZoomDoViewer.AjustarALargura));

    public int SelecoesLimpas { get; private set; }

    public Task<Resultado> LimparSelecaoAsync()
    {
        SelecoesLimpas++;
        return Task.FromResult(Resultado.Ok());
    }

    /// <summary>O que o viewer recebeu de destaques: o ultimo definirDestaques e as operacoes seguintes, em ordem.</summary>
    public List<string> OperacoesDeDestaque { get; } = [];

    public List<DestaqueNoViewer> DestaquesDesenhados { get; } = [];

    public bool RecusarDestaques { get; set; }

    /// <summary>Se definido, <c>removerDestaque</c> lanca esta excecao (o viewer sumiu no meio): o que a tela nunca deve ver.</summary>
    public Exception? ExcecaoAoRemoverDestaque { get; set; }

    private Task<Resultado> Destaque(string operacao, Action? aplicar = null)
    {
        OperacoesDeDestaque.Add(operacao);
        if (RecusarDestaques)
        {
            return Task.FromResult(Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ComandoInvalido)));
        }

        aplicar?.Invoke();
        return Task.FromResult(Resultado.Ok());
    }

    public Task<Resultado> DefinirDestaquesAsync(IReadOnlyList<DestaqueNoViewer> itens) =>
        Destaque($"definir:{itens.Count}", () => { DestaquesDesenhados.Clear(); DestaquesDesenhados.AddRange(itens); });

    public Task<Resultado> AdicionarDestaqueAsync(DestaqueNoViewer destaque) =>
        Destaque($"adicionar:{destaque.Pagina}", () => DestaquesDesenhados.Add(destaque));

    public List<DestaqueNoViewer> DestaquesAtualizados { get; } = [];

    public Task<Resultado> AtualizarDestaqueAsync(DestaqueNoViewer destaque)
    {
        DestaquesAtualizados.Add(destaque);
        return Destaque($"atualizar:{destaque.Pagina}");
    }

    public Task<Resultado> RemoverDestaqueAsync(Guid id)
    {
        if (ExcecaoAoRemoverDestaque is { } excecao)
        {
            OperacoesDeDestaque.Add("remover");
            throw excecao;
        }

        return Destaque("remover", () => DestaquesDesenhados.RemoveAll(d => d.Id == id));
    }

    public void AcionouASelecao(AcaoDaSelecao acao) => AoAcionarSelecao?.Invoke(acao);

    public void ClicouNoDestaque(Guid id) => AoClicarDestaque?.Invoke(id);

    public void ClicouNoPino(Guid id) => AoClicarPino?.Invoke(id);

    public void Selecionou(SelecaoDoLeitor selecao) => AoMudarSelecao?.Invoke(selecao);

    public void Atalho(string combinacao) => AoPressionarAtalho?.Invoke(combinacao);

    public void Cair()
    {
        Estado = EstadoDoViewer.Indisponivel;
        AoFalhar?.Invoke(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerCaiu));
    }

    public int AssinantesDeEventos =>
        (AoMudarPosicao?.GetInvocationList().Length ?? 0) + (AoRestaurarPosicao?.GetInvocationList().Length ?? 0)
        + (AoPressionarAtalho?.GetInvocationList().Length ?? 0) + (AoMudarSelecao?.GetInvocationList().Length ?? 0) + (AoFalhar?.GetInvocationList().Length ?? 0);
}

internal sealed class JanelaFalsa(Registro registro, params ViewerFalso[] viewers) : IJanelaDoLeitor
{
    private int _proximo;

    public int Pedidos { get; private set; }

    public CodigoErro? Falha { get; set; }

    public Task<Resultado<IViewerDoLeitor>> ObterViewerAsync(CancellationToken ct)
    {
        Pedidos++;
        registro.Anotar("janela:obter");
        ct.ThrowIfCancellationRequested();
        if (Falha is { } codigo)
        {
            return Task.FromResult(Resultado<IViewerDoLeitor>.Falha(CodigosDeErro.ErroPadrao(codigo)));
        }

        var viewer = viewers[Math.Min(_proximo, viewers.Length - 1)];
        _proximo++;
        return Task.FromResult(Resultado<IViewerDoLeitor>.Ok(viewer));
    }
}

/// <summary>Guarda a ultima posicao por livro (como o banco) e deixa o teste recusar gravacoes.</summary>
internal sealed class SalvarEmMemoria(Registro registro) : ISalvarPosicao
{
    private readonly object _trava = new();
    private readonly Dictionary<LivroId, PosicaoLeitura> _gravadas = [];
    private readonly List<PontoDeLeitura> _chamadas = [];

    public Func<Resultado>? Recusar { get; set; }

    public IReadOnlyList<PontoDeLeitura> Chamadas
    {
        get
        {
            lock (_trava)
            {
                return [.. _chamadas];
            }
        }
    }

    public PosicaoLeitura? Gravada(LivroId id)
    {
        lock (_trava)
        {
            return _gravadas.GetValueOrDefault(id);
        }
    }

    public Task<Resultado> ExecutarAsync(LivroId livro, PontoDeLeitura ponto, CancellationToken ct)
    {
        registro.Anotar($"salvar:{ponto.Pagina.Valor}:{ponto.Fracao.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        if (Recusar?.Invoke() is { } falha)
        {
            return Task.FromResult(falha);
        }

        lock (_trava)
        {
            _chamadas.Add(ponto);
            _gravadas[livro] = new PosicaoLeitura(livro, ponto.Pagina, ponto.Fracao, ponto.Zoom, DateTimeOffset.UnixEpoch);
        }

        return Task.FromResult(Resultado.Ok());
    }
}

/// <summary>
/// Marcadores em memoria (alternar e excluir), como o banco os serviria: um por (livro, pagina), ordenados por pagina. O teste pode
/// recusar operacoes, segurar uma resposta no ar e conferir a ordem pelo <see cref="Registro"/>.
/// </summary>
internal sealed class MarcadoresEmMemoria(Registro? registro = null) : IAlternarMarcador, IExcluirMarcador
{
    private readonly object _trava = new();
    private readonly List<Marcador> _todos = [];

    public Func<Resultado?>? Recusar { get; set; }

    /// <summary>Se definido, cada operacao espera por ele antes de responder (para testar fila e corrida).</summary>
    public Func<Task>? AntesDeResponder { get; set; }

    public int Chamadas { get; private set; }

    public (int Destaques, int Notas) Outras { get; set; }

    public Marcador Semear(LivroId livro, int pagina)
    {
        var marcador = Marcador.Novo(livro, new NumeroPagina(pagina), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero).AddMinutes(pagina));
        lock (_trava)
        {
            _todos.Add(marcador);
        }

        return marcador;
    }

    /// <summary>Simula o INSERT OR IGNORE do desfazer: o mesmo id nao duplica.</summary>
    public void Reinserir(Marcador marcador)
    {
        lock (_trava)
        {
            if (_todos.All(m => m.Id != marcador.Id))
            {
                _todos.Add(marcador);
            }
        }
    }

    public MarcasDoLivro Marcas(LivroId livro)
    {
        lock (_trava)
        {
            var doLivro = _todos.Where(m => m.LivroId == livro).OrderBy(m => m.Pagina).ToList();
            return new MarcasDoLivro(doLivro, new ContagensDoLivro(doLivro.Count, Outras.Destaques, Outras.Notas));
        }
    }

    public IReadOnlyList<int> Paginas(LivroId livro) => [.. Marcas(livro).Marcadores.Select(m => m.Pagina.Valor)];

    public async Task<Resultado<EstadoDoMarcador>> ExecutarAsync(LivroId livro, NumeroPagina pagina, CancellationToken ct)
    {
        registro?.Anotar($"marcador:alternar:{pagina}");
        Chamadas++;
        if (AntesDeResponder is { } espera)
        {
            await espera();
        }

        if (Recusar?.Invoke() is { } falha)
        {
            return Resultado<EstadoDoMarcador>.Falha(falha.Erro);
        }

        bool marcada;
        lock (_trava)
        {
            var existente = _todos.FirstOrDefault(m => m.LivroId == livro && m.Pagina == pagina);
            marcada = existente is null;
            if (existente is null)
            {
                _todos.Add(Marcador.Novo(livro, pagina, DateTimeOffset.UnixEpoch.AddDays(30)));
            }
            else
            {
                _todos.Remove(existente);
            }
        }

        return Resultado<EstadoDoMarcador>.Ok(new EstadoDoMarcador(pagina, marcada, Marcas(livro)));
    }

    public async Task<Resultado<MarcasDoLivro>> ExecutarAsync(LivroId livro, Guid marcadorId, CancellationToken ct)
    {
        registro?.Anotar($"marcador:excluir:{marcadorId}");
        Chamadas++;
        if (AntesDeResponder is { } espera)
        {
            await espera();
        }

        if (Recusar?.Invoke() is { } falha)
        {
            return Resultado<MarcasDoLivro>.Falha(falha.Erro);
        }

        lock (_trava)
        {
            _todos.RemoveAll(m => m.Id == marcadorId && m.LivroId == livro);
        }

        return Resultado<MarcasDoLivro>.Ok(Marcas(livro));
    }
}

/// <summary>Serve o livro e a posicao que o <see cref="SalvarEmMemoria"/> gravou, e os marcadores salvos, como a leitura do banco faria.</summary>
internal sealed class AbrirEmMemoria(SalvarEmMemoria gravadas, MarcadoresEmMemoria? marcadores = null) : IAbrirLivroParaLeitura
{
    private readonly Dictionary<LivroId, Livro> _livros = [];

    public CodigoErro? Falha { get; set; }

    public Livro Semear(int totalPaginas = 340, string titulo = "Meditações", SituacaoTexto situacao = SituacaoTexto.Ok)
    {
        var instante = new DateTimeOffset(2026, 11, 3, 10, 0, 0, TimeSpan.Zero);
        var id = LivroId.Novo(instante);
        var livro = new Livro(
            id, titulo, "Marco Aurélio", null, null, null, FonteDosMetadados.Pdf, $"livros/{id}/arquivo.pdf", "arquivo.pdf", 1000,
            new HashSha256(new string('a', 64)), totalPaginas, situacao, 1, instante, null);
        _livros[id] = livro;
        return livro;
    }

    public Task<Resultado<SessaoDeLeitura>> ExecutarAsync(LivroId id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Falha is { } codigo)
        {
            return Task.FromResult(Resultado<SessaoDeLeitura>.Falha(CodigosDeErro.ErroPadrao(codigo)));
        }

        return Task.FromResult(_livros.TryGetValue(id, out var livro)
            ? Resultado<SessaoDeLeitura>.Ok(new SessaoDeLeitura(livro, gravadas.Gravada(id), marcadores?.Marcas(id) ?? MarcasDoLivro.Vazias))
            : Resultado<SessaoDeLeitura>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Catalogo.LivroNaoEncontrado)));
    }
}
