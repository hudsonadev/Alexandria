using Alexandria.Application.Catalogo;
using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Leitura;

/// <summary>Relogio e temporizadores que so andam quando o teste manda: nenhum teste espera tempo de verdade.</summary>
internal sealed class RelogioManual : TimeProvider
{
    private readonly List<TemporizadorManual> _temporizadores = [];

    public RelogioManual(DateTimeOffset? inicio = null) => Agora = inicio ?? new DateTimeOffset(2026, 12, 12, 15, 12, 0, TimeSpan.Zero);

    public DateTimeOffset Agora { get; private set; }

    public override DateTimeOffset GetUtcNow() => Agora;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var temporizador = new TemporizadorManual(this, callback, state);
        temporizador.Change(dueTime, period);
        _temporizadores.Add(temporizador);
        return temporizador;
    }

    public void Avancar(TimeSpan tempo)
    {
        Agora += tempo;
        foreach (var t in _temporizadores.ToArray())
        {
            t.DispararSeVenceu();
        }
    }

    public void Recuar(TimeSpan tempo) => Agora -= tempo;

    private sealed class TemporizadorManual(RelogioManual relogio, TimerCallback callback, object? estado) : ITimer
    {
        private DateTimeOffset? _vence;
        private bool _descartado;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            _vence = dueTime == Timeout.InfiniteTimeSpan ? null : relogio.Agora + dueTime;
            return true;
        }

        public void DispararSeVenceu()
        {
            if (!_descartado && _vence is { } vence && vence <= relogio.Agora)
            {
                _vence = null;
                callback(estado);
            }
        }

        public void Dispose() => _descartado = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Grava no vetor o que recebeu; o teste decide o resultado de cada chamada (e pode segurar uma gravacao no ar).</summary>
internal sealed class SalvarFalso : ISalvarPosicao
{
    private readonly object _trava = new();
    private readonly List<(LivroId Livro, PontoDeLeitura Ponto)> _chamadas = [];

    public Func<int, Task<Resultado>> Comportamento { get; set; } = _ => Task.FromResult(Resultado.Ok());

    public IReadOnlyList<(LivroId Livro, PontoDeLeitura Ponto)> Chamadas
    {
        get
        {
            lock (_trava)
            {
                return [.. _chamadas];
            }
        }
    }

    public Task<Resultado> ExecutarAsync(LivroId livro, PontoDeLeitura ponto, CancellationToken ct)
    {
        int numero;
        lock (_trava)
        {
            _chamadas.Add((livro, ponto));
            numero = _chamadas.Count;
        }

        return Comportamento(numero);
    }
}

internal static class PontosDeTeste
{
    public static PontoDeLeitura Ponto(int pagina, double fracao = 0, double? zoom = null) =>
        new(new NumeroPagina(pagina), fracao, zoom is { } z ? ModoZoom.ComFator(z) : ModoZoom.Ajustar);

    public static async Task EsperarAsync(Func<bool> condicao, string motivo)
    {
        // Espera so a thread do pool terminar um trabalho de microssegundos: o limite e folga contra travamento, nao tempo de teste.
        for (var i = 0; i < 500 && !condicao(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condicao(), motivo);
    }
}

/// <summary>Posicoes em memoria, com falhas injetaveis. Grava na confirmacao da unidade de trabalho, como o banco.</summary>
internal sealed class PosicoesFalsas : IConsultasDePosicoes
{
    public Dictionary<LivroId, PosicaoLeitura> Gravadas { get; } = [];

    public bool FalharAoLer { get; set; }

    public bool FalharAoGravar { get; set; }

    public bool FalharAoConfirmar { get; set; }

    public int Confirmacoes { get; set; }

    public Task<PosicaoLeitura?> ObterAsync(LivroId id, CancellationToken ct) =>
        FalharAoLer
            ? throw new FalhaDePersistenciaException("falha injetada")
            : Task.FromResult(Gravadas.GetValueOrDefault(id));
}

/// <summary>Envolve o <see cref="BancoFalso"/> (livros) e acrescenta o repositorio de posicoes falso.</summary>
internal sealed class FabricaComPosicoes : IFabricaDeUnidadeDeTrabalho
{
    private readonly IFabricaDeUnidadeDeTrabalho _interna;
    private readonly PosicoesFalsas _posicoes;
    private readonly MarcadoresFalsos? _marcadores;

    public FabricaComPosicoes(IFabricaDeUnidadeDeTrabalho interna, PosicoesFalsas posicoes, MarcadoresFalsos? marcadores = null)
    {
        _interna = interna;
        _posicoes = posicoes;
        _marcadores = marcadores;
    }

    public async Task<IUnidadeDeTrabalho> CriarAsync(CancellationToken ct) => new Unidade(await _interna.CriarAsync(ct), _posicoes, _marcadores);

    private sealed class Unidade : IUnidadeDeTrabalho, IRepositorioPosicoes
    {
        private readonly IUnidadeDeTrabalho _interna;
        private readonly PosicoesFalsas _posicoes;
        private readonly MarcadoresFalsos.Transacao? _marcadores;
        private readonly List<PosicaoLeitura> _pendentes = [];

        public Unidade(IUnidadeDeTrabalho interna, PosicoesFalsas posicoes, MarcadoresFalsos? marcadores)
        {
            _interna = interna;
            _posicoes = posicoes;
            _marcadores = marcadores?.Abrir();
        }

        public IRepositorioLivros Livros => _interna.Livros;

        public IRepositorioPosicoes Posicoes => this;

        public IRepositorioMarcadores Marcadores => (IRepositorioMarcadores?)_marcadores ?? _interna.Marcadores;

        public IRepositorioDestaques Destaques => _interna.Destaques;

        public IRepositorioNotas Notas => _interna.Notas;

        public IIndiceTexto Indice => _interna.Indice;

        public Task<PosicaoLeitura?> ObterAsync(LivroId id, CancellationToken ct) => _posicoes.ObterAsync(id, ct);

        public Task SalvarAsync(PosicaoLeitura posicao, CancellationToken ct)
        {
            if (_posicoes.FalharAoGravar)
            {
                throw new FalhaDePersistenciaException("falha injetada");
            }

            _pendentes.Add(posicao);
            return Task.CompletedTask;
        }

        public async Task ConfirmarAsync(CancellationToken ct)
        {
            if (_posicoes.FalharAoConfirmar)
            {
                throw new FalhaDePersistenciaException("falha injetada");
            }

            _marcadores?.ChecarConfirmacao();
            await _interna.ConfirmarAsync(ct);
            _marcadores?.Confirmar();
            foreach (var p in _pendentes)
            {
                _posicoes.Gravadas[p.LivroId] = p;
            }

            _posicoes.Confirmacoes++;
        }

        public ValueTask DisposeAsync() => _interna.DisposeAsync();
    }
}

/// <summary>
/// Marcadores em memoria, com falhas injetaveis. A escrita acontece numa copia (<see cref="Transacao"/>) que so vira definitiva na
/// confirmacao, como o banco; leituras fora de uma unidade veem so o confirmado.
/// </summary>
internal sealed class MarcadoresFalsos : IConsultasDeMarcadores
{
    public List<Marcador> Gravados { get; } = [];

    public Dictionary<LivroId, (int Destaques, int Notas)> OutrasContagens { get; } = [];

    public bool FalharAoLer { get; set; }

    public bool FalharAoGravar { get; set; }

    public bool FalharAoConfirmar { get; set; }

    public int Confirmacoes { get; private set; }

    public Transacao Abrir() => new(this);

    public Task<IReadOnlyList<Marcador>> ListarAsync(LivroId id, CancellationToken ct) =>
        FalharAoLer ? throw new FalhaDePersistenciaException("falha injetada") : Task.FromResult(Lista(Gravados, id));

    public Task<ContagensDoLivro> ContarAsync(LivroId id, CancellationToken ct) =>
        FalharAoLer ? throw new FalhaDePersistenciaException("falha injetada") : Task.FromResult(Contagens(Gravados, id));

    private static IReadOnlyList<Marcador> Lista(List<Marcador> fonte, LivroId id) =>
        fonte.Where(m => m.LivroId == id).OrderBy(m => m.Pagina).ToList();

    private ContagensDoLivro Contagens(List<Marcador> fonte, LivroId id)
    {
        var (destaques, notas) = OutrasContagens.GetValueOrDefault(id);
        return new ContagensDoLivro(fonte.Count(m => m.LivroId == id), destaques, notas);
    }

    internal sealed class Transacao : IRepositorioMarcadores
    {
        private readonly MarcadoresFalsos _pai;
        private readonly List<Marcador> _copia;

        public Transacao(MarcadoresFalsos pai)
        {
            _pai = pai;
            _copia = [.. pai.Gravados];
        }

        public void ChecarConfirmacao()
        {
            if (_pai.FalharAoConfirmar)
            {
                throw new FalhaDePersistenciaException("falha injetada");
            }
        }

        public void Confirmar()
        {
            _pai.Gravados.Clear();
            _pai.Gravados.AddRange(_copia);
            _pai.Confirmacoes++;
        }

        public Task<IReadOnlyList<Marcador>> ListarAsync(LivroId id, CancellationToken ct) =>
            _pai.FalharAoLer ? throw new FalhaDePersistenciaException("falha injetada") : Task.FromResult(Lista(_copia, id));

        public Task<ContagensDoLivro> ContarAsync(LivroId id, CancellationToken ct) =>
            _pai.FalharAoLer ? throw new FalhaDePersistenciaException("falha injetada") : Task.FromResult(_pai.Contagens(_copia, id));

        public Task<Marcador?> AlternarAsync(LivroId id, NumeroPagina pagina, DateTimeOffset agora, CancellationToken ct)
        {
            if (_pai.FalharAoGravar)
            {
                throw new FalhaDePersistenciaException("falha injetada");
            }

            var existente = _copia.FirstOrDefault(m => m.LivroId == id && m.Pagina == pagina);
            if (existente is not null)
            {
                _copia.Remove(existente);
                return Task.FromResult<Marcador?>(null);
            }

            var novo = Marcador.Novo(id, pagina, agora);
            _copia.Add(novo);
            return Task.FromResult<Marcador?>(novo);
        }

        public Task<bool> ExcluirAsync(LivroId livro, Guid marcadorId, CancellationToken ct)
        {
            if (_pai.FalharAoGravar)
            {
                throw new FalhaDePersistenciaException("falha injetada");
            }

            return Task.FromResult(_copia.RemoveAll(m => m.Id == marcadorId && m.LivroId == livro) > 0);
        }

        public int Reinsercoes { get; private set; }

        public Task<bool> ReinserirAsync(Marcador marcador, CancellationToken ct)
        {
            if (_pai.FalharAoGravar)
            {
                throw new FalhaDePersistenciaException("falha injetada");
            }

            Reinsercoes++;
            if (_copia.Any(m => m.Id == marcador.Id || (m.LivroId == marcador.LivroId && m.Pagina == marcador.Pagina)))
            {
                return Task.FromResult(false);
            }

            _copia.Add(marcador);
            return Task.FromResult(true);
        }
    }
}

internal static class LivrosDeTeste
{
    public static readonly DateTimeOffset Importado = new(2026, 11, 3, 10, 0, 0, TimeSpan.Zero);

    public static Livro Novo(int totalPaginas = 340, DateTimeOffset? importadoEm = null, string? relativo = null)
    {
        var instante = importadoEm ?? Importado;
        var id = LivroId.Novo(instante);
        return new Livro(
            id, "Meditações", "Marco Aurélio", null, null, null, FonteDosMetadados.Pdf, relativo ?? $"livros/{id}/meditacoes.pdf", "meditacoes.pdf", 1000,
            new HashSha256(new string('a', 64)), totalPaginas, SituacaoTexto.Ok, 1, instante, null);
    }
}
