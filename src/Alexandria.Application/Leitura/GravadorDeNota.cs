using Alexandria.Application.Erros;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

/// <summary>Em que ponto esta o texto de uma nota (o "Salvo" do rodape do painel, FLUXO <c>leitor-nota</c>).</summary>
public enum EstadoDeGravacaoDaNota
{
    /// <summary>O banco tem o que a pessoa digitou (ou ela ainda nao digitou nada).</summary>
    Salvo,

    /// <summary>Ha texto digitado que ainda nao chegou ao banco: esperando o debounce, ou gravando agora.</summary>
    Salvando,

    /// <summary>A ultima gravacao falhou. O texto continua guardado aqui e sera gravado de novo (sozinho algumas vezes, e ao pedido).</summary>
    NaoSalvo,
}

/// <summary>Tempos do <see cref="GravadorDeNota"/> (ARCHITECTURE 2.3: autosave com debounce de 600 ms).</summary>
public sealed record OpcoesDoGravadorDeNota
{
    /// <summary>Quieto por este tempo depois da ultima digitacao: grava.</summary>
    public TimeSpan Atraso { get; init; } = TimeSpan.FromMilliseconds(600);

    /// <summary>Teto da espera: quem digita sem parar nunca deixa o debounce vencer, e uma queda do app perderia o texto. Depois deste tempo desde a primeira digitacao nao gravada, grava mesmo digitando.</summary>
    public TimeSpan EsperaMaxima { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Depois de uma falha esperada do banco, tenta de novo sozinho depois deste tempo.</summary>
    public TimeSpan AtrasoDaNovaTentativa { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Quantas vezes tenta sozinho depois de uma falha. Passando disto espera a pessoa (digitar, "Pronto" ou "tentar de novo").</summary>
    public int TentativasAutomaticas { get; init; } = 6;
}

/// <summary>
/// Autosave das notas de UM livro (E4-3), no mesmo molde do <see cref="GravadorDePosicao"/> mas com uma regra a mais: NUNCA perde texto.
/// <see cref="Registrar"/> guarda o texto mais recente de cada nota (os intermediarios nao viram gravacao) e nunca bloqueia; a gravacao
/// acontece quando a pessoa para de digitar por <see cref="OpcoesDoGravadorDeNota.Atraso"/>, no maximo
/// <see cref="OpcoesDoGravadorDeNota.EsperaMaxima"/> depois da primeira digitacao pendente, ou em <see cref="DescarregarAsync"/> (Pronto, trocar
/// de nota, voltar, fechar, abrir outro livro). Uma gravacao por vez, sempre em ordem (a nota que esperou mais vai primeiro), de modo que um
/// texto antigo nunca sobrescreve um novo. Se o banco recusar, o texto fica pendente, o estado vira <see cref="EstadoDeGravacaoDaNota.NaoSalvo"/>
/// e a gravacao e tentada de novo sozinha (<see cref="OpcoesDoGravadorDeNota.TentativasAutomaticas"/> vezes), ao digitar mais e em
/// <see cref="DescarregarAsync"/>. Erro que repetir nao resolve (nota excluida, corpo recusado) nao e repetido sozinho. O tempo vem do
/// <see cref="TimeProvider"/>. O texto da nota nunca vai para o log.
/// </summary>
public sealed class GravadorDeNota : IAsyncDisposable
{
    private readonly IAtualizarNota _atualizar;
    private readonly LivroId _livro;
    private readonly TimeProvider _tempo;
    private readonly ILogger<GravadorDeNota> _log;
    private readonly OpcoesDoGravadorDeNota _opcoes;

    private readonly object _trava = new();
    private readonly SemaphoreSlim _escrita = new(1, 1);
    private readonly Dictionary<Guid, Item> _itens = [];
    private long _sequencia;
    private ITimer? _temporizador;
    private bool _encerrado;

    public GravadorDeNota(IAtualizarNota atualizar, LivroId livro, TimeProvider tempo, ILogger<GravadorDeNota> log, OpcoesDoGravadorDeNota? opcoes = null)
    {
        _atualizar = atualizar ?? throw new ArgumentNullException(nameof(atualizar));
        _livro = livro;
        _tempo = tempo ?? throw new ArgumentNullException(nameof(tempo));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _opcoes = opcoes ?? new OpcoesDoGravadorDeNota();
        if (_opcoes.Atraso <= TimeSpan.Zero || _opcoes.EsperaMaxima < _opcoes.Atraso || _opcoes.AtrasoDaNovaTentativa <= TimeSpan.Zero || _opcoes.TentativasAutomaticas < 0)
        {
            throw new ArgumentException("Os tempos precisam ser positivos e a espera maxima nao pode ser menor que o atraso.", nameof(opcoes));
        }
    }

    /// <summary>
    /// O estado de uma nota mudou (<see cref="Registrar"/>, gravacao concluida ou falha). Pode vir de qualquer thread. Quem ouve deve LER
    /// <see cref="EstadoDe"/> e <see cref="UltimoErroDe"/> na hora (a ordem dos eventos entre threads nao e garantida; o estado lido e o verdadeiro).
    /// </summary>
    public event Action<Guid>? AoMudarEstado;

    /// <summary>Ha texto registrado que ainda nao foi gravado, em qualquer nota.</summary>
    public bool TemPendente
    {
        get
        {
            lock (_trava)
            {
                return _itens.Values.Any(i => i.Pendente is not null);
            }
        }
    }

    /// <summary>Ha texto ainda nao gravado nesta nota.</summary>
    public bool TemPendenteDa(Guid notaId)
    {
        lock (_trava)
        {
            return _itens.TryGetValue(notaId, out var item) && item.Pendente is not null;
        }
    }

    public EstadoDeGravacaoDaNota EstadoDe(Guid notaId)
    {
        lock (_trava)
        {
            return _itens.TryGetValue(notaId, out var item) ? item.Estado : EstadoDeGravacaoDaNota.Salvo;
        }
    }

    /// <summary>A falha da ultima tentativa que nao deu certo (nulo se a nota esta salva ou a gravacao esta em curso sem falha).</summary>
    public Erro? UltimoErroDe(Guid notaId)
    {
        lock (_trava)
        {
            return _itens.TryGetValue(notaId, out var item) && item.Estado == EstadoDeGravacaoDaNota.NaoSalvo ? item.UltimoErro : null;
        }
    }

    /// <summary>
    /// A nota esta em <see cref="EstadoDeGravacaoDaNota.NaoSalvo"/> e o gravador AINDA vai tentar sozinho (ha uma nova tentativa agendada: falha do banco, dentro das
    /// <see cref="OpcoesDoGravadorDeNota.TentativasAutomaticas"/>). Falso depois das tentativas, em erro que repetir nao resolve (corpo longo, nota excluida) e fora de
    /// "Nao salvo". A tela escolhe com isto o texto de apoio do rodape (E7-5, A-06).
    /// </summary>
    public bool VaiTentarDeNovo(Guid notaId)
    {
        lock (_trava)
        {
            return _itens.TryGetValue(notaId, out var item) && item.Estado == EstadoDeGravacaoDaNota.NaoSalvo && item.Pendente is not null && item.Vence is not null;
        }
    }

    /// <summary>
    /// "Descartar" (E7-5, A-06): joga fora o texto pendente da nota e a deixa como o banco a tem (<see cref="EstadoDeGravacaoDaNota.Salvo"/>, sem erro, sem nova tentativa).
    /// Espera uma gravacao em andamento terminar (nunca descarta por baixo de uma escrita). Devolve o texto que o banco confirmou (<see cref="UltimoGravadoDe"/>), para a tela
    /// repor o campo; nulo se o gravador nao conhece a nota.
    /// </summary>
    public async Task<string?> DescartarPendenteAsync(Guid notaId, CancellationToken ct = default)
    {
        await _escrita.WaitAsync(ct).ConfigureAwait(false);
        string? gravado;
        try
        {
            lock (_trava)
            {
                if (!_itens.TryGetValue(notaId, out var item))
                {
                    return null;
                }

                item.Pendente = null;
                item.Vence = null;
                item.Tentativas = 0;
                item.Tentado = false;
                item.UltimoErro = null;
                item.Estado = EstadoDeGravacaoDaNota.Salvo;
                gravado = item.UltimoGravado;
                Rearmar();
            }
        }
        finally
        {
            _escrita.Release();
        }

        AvisarDepois(notaId);
        return gravado;
    }

    /// <summary>O texto que o banco confirmou para a nota (nulo se nada foi gravado nem informado por <see cref="Acompanhar"/>).</summary>
    public string? UltimoGravadoDe(Guid notaId)
    {
        lock (_trava)
        {
            return _itens.TryGetValue(notaId, out var item) ? item.UltimoGravado : null;
        }
    }

    /// <summary>Informa o texto que o banco ja tem (nota recem-lida ou criada), para nao regravar o mesmo texto.</summary>
    public void Acompanhar(Guid notaId, string corpoGravado)
    {
        ArgumentNullException.ThrowIfNull(corpoGravado);
        lock (_trava)
        {
            var item = Obter(notaId);
            item.UltimoGravado ??= corpoGravado;
        }
    }

    /// <summary>Guarda o texto como o mais recente da nota e (re)arma o debounce. Depois de <see cref="DisposeAsync"/> nao faz nada.</summary>
    public void Registrar(Guid notaId, string corpo)
    {
        ArgumentNullException.ThrowIfNull(corpo);
        lock (_trava)
        {
            if (_encerrado)
            {
                return;
            }

            var item = Obter(notaId);
            if (!item.Gravando && item.Pendente is null && corpo == item.UltimoGravado)
            {
                return; // o banco ja tem exatamente isto
            }

            var agora = _tempo.GetUtcNow();
            if (item.Pendente is null)
            {
                item.PendenteDesde = agora;
                item.Ordem = ++_sequencia;
            }

            item.Pendente = corpo;
            item.Estado = EstadoDeGravacaoDaNota.Salvando;
            item.UltimoErro = null;
            item.Tentativas = 0;
            var restante = _opcoes.EsperaMaxima - (agora - item.PendenteDesde);
            var espera = restante < _opcoes.Atraso ? (restante < TimeSpan.Zero ? TimeSpan.Zero : restante) : _opcoes.Atraso;
            item.Vence = agora + espera;
            Rearmar();
        }

        AoMudarEstado?.Invoke(notaId);
    }

    /// <summary>Esquece a nota (foi excluida): o texto pendente dela nao sera mais gravado.</summary>
    public void Esquecer(Guid notaId)
    {
        lock (_trava)
        {
            _itens.Remove(notaId);
            Rearmar();
        }
    }

    /// <summary>
    /// Grava agora o que esta pendente (so da nota dada, ou de todas), depois de qualquer gravacao em andamento e na ordem em que os textos
    /// foram digitados. Devolve a primeira falha (o texto continua pendente); excecao so por defeito ou cancelamento.
    /// </summary>
    public async Task<Resultado> DescarregarAsync(Guid? notaId = null, CancellationToken ct = default)
    {
        await _escrita.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await GravarAsync(i => notaId is null || i.Id == notaId, ignorarVencimento: true, ct).ConfigureAwait(false);
        }
        finally
        {
            _escrita.Release();
        }
    }

    /// <summary>Para o debounce e grava o que sobrou (melhor esforco: a falha vai para o log). Quem precisa do resultado chama antes <see cref="DescarregarAsync"/>.</summary>
    public async ValueTask DisposeAsync()
    {
        lock (_trava)
        {
            if (_encerrado)
            {
                return;
            }

            _temporizador?.Dispose();
            _temporizador = null;
        }

        try
        {
            var gravou = await DescarregarAsync(null, CancellationToken.None).ConfigureAwait(false);
            if (gravou.Falhou)
            {
                _log.LogWarning("Leitura: o texto de uma nota do livro {LivroId} nao foi gravado ao encerrar ({Codigo}).", _livro, gravou.Erro.Codigo);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitura: erro ao gravar notas do livro {LivroId} ao encerrar.", _livro);
        }
        finally
        {
            lock (_trava)
            {
                _encerrado = true;
            }
        }
    }

    // ---------- interno ----------

    private Item Obter(Guid notaId)
    {
        if (!_itens.TryGetValue(notaId, out var item))
        {
            item = new Item(notaId);
            _itens[notaId] = item;
        }

        return item;
    }

    // Chamado dentro da trava: aponta o temporizador para o vencimento mais proximo.
    private void Rearmar()
    {
        DateTimeOffset? proximo = null;
        foreach (var item in _itens.Values)
        {
            if (item.Pendente is not null && item.Vence is { } vence && (proximo is null || vence < proximo))
            {
                proximo = vence;
            }
        }

        if (proximo is null)
        {
            _temporizador?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        var espera = proximo.Value - _tempo.GetUtcNow();
        if (espera < TimeSpan.Zero)
        {
            espera = TimeSpan.Zero;
        }

        if (_temporizador is null)
        {
            _temporizador = _tempo.CreateTimer(AoVencer, null, espera, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _temporizador.Change(espera, Timeout.InfiniteTimeSpan);
        }
    }

    private void AoVencer(object? estado) => _ = GravarVencidosAsync();

    private async Task GravarVencidosAsync()
    {
        try
        {
            await _escrita.WaitAsync().ConfigureAwait(false);
            try
            {
                var gravou = await GravarAsync(_ => true, ignorarVencimento: false, CancellationToken.None).ConfigureAwait(false);
                if (gravou.Falhou)
                {
                    _log.LogWarning("Leitura: o texto de uma nota do livro {LivroId} nao foi gravado ({Codigo}); sera tentado de novo.", _livro, gravou.Erro.Codigo);
                }
            }
            finally
            {
                _escrita.Release();
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Defeito: nao pode derrubar o processo a partir de um callback de temporizador.
            _log.LogError(e, "Leitura: erro inesperado ao gravar notas do livro {LivroId}.", _livro);
        }
    }

    /// <summary>Dentro de <see cref="_escrita"/>. Grava as notas que atendem ao filtro (e, sem <paramref name="ignorarVencimento"/>, ja venceram), na ordem de digitacao.</summary>
    private async Task<Resultado> GravarAsync(Func<Item, bool> filtro, bool ignorarVencimento, CancellationToken ct)
    {
        Resultado primeiraFalha = Resultado.Ok();
        while (true)
        {
            Item? escolhido;
            lock (_trava)
            {
                var agora = _tempo.GetUtcNow();
                escolhido = _itens.Values
                    .Where(i => i.Pendente is not null && filtro(i) && (ignorarVencimento || (i.Vence is { } v && v <= agora)) && !i.Tentado)
                    .OrderBy(i => i.Ordem)
                    .FirstOrDefault();
                if (escolhido is null)
                {
                    foreach (var i in _itens.Values)
                    {
                        i.Tentado = false;
                    }

                    Rearmar();
                    return primeiraFalha;
                }

                escolhido.Tentado = true; // cada nota e tentada uma vez por rodada: uma falha nao prende o laco
            }

            var resultado = await GravarUmaAsync(escolhido, ct).ConfigureAwait(false);
            if (resultado.Falhou && primeiraFalha.Sucesso)
            {
                primeiraFalha = resultado;
            }

            if (resultado.Sucesso)
            {
                lock (_trava)
                {
                    escolhido.Tentado = false; // gravou: se chegou texto novo no meio, ele tambem entra nesta rodada
                }
            }
        }
    }

    private async Task<Resultado> GravarUmaAsync(Item item, CancellationToken ct)
    {
        string texto;
        var jaEstavaSalvo = false;
        lock (_trava)
        {
            if (item.Pendente is not { } pendente)
            {
                return Resultado.Ok();
            }

            texto = pendente;
            item.Pendente = null;
            item.Vence = null;
            if (texto == item.UltimoGravado)
            {
                item.Estado = EstadoDeGravacaoDaNota.Salvo;
                item.UltimoErro = null;
                item.Tentativas = 0;
                jaEstavaSalvo = true;
            }
            else
            {
                item.Gravando = true;
            }
        }

        if (jaEstavaSalvo)
        {
            AvisarDepois(item.Id); // o texto voltou ao que o banco ja tem: nada a gravar
            return Resultado.Ok();
        }

        Resultado<NotaDoLivro> resultado;
        try
        {
            resultado = await _atualizar.ExecutarAsync(_livro, item.Id, texto, ct).ConfigureAwait(false);
        }
        catch
        {
            lock (_trava)
            {
                item.Gravando = false;
                Devolver(item, texto);
            }

            throw;
        }

        lock (_trava)
        {
            item.Gravando = false;
            if (resultado.Sucesso)
            {
                item.UltimoGravado = texto;
                item.Tentativas = 0;
                item.UltimoErro = null;
                item.Estado = item.Pendente is null ? EstadoDeGravacaoDaNota.Salvo : EstadoDeGravacaoDaNota.Salvando;
            }
            else
            {
                Devolver(item, texto);
                item.Estado = EstadoDeGravacaoDaNota.NaoSalvo;
                item.UltimoErro = resultado.Erro;
                item.Tentativas++;
                var vaiRepetir = resultado.Erro.Codigo.Equals(CodigosDeErro.Persistencia.FalhaAoGravar) && item.Tentativas <= _opcoes.TentativasAutomaticas;
                item.Vence = vaiRepetir ? _tempo.GetUtcNow() + _opcoes.AtrasoDaNovaTentativa : null;
            }
        }

        AvisarDepois(item.Id);
        return resultado.Sucesso ? Resultado.Ok() : Resultado.Falha(resultado.Erro);
    }

    // Dentro da trava: o texto volta a ser pendente, a menos que um mais novo tenha chegado no meio.
    private void Devolver(Item item, string texto)
    {
        if (item.Pendente is null)
        {
            item.Pendente = texto;
            item.PendenteDesde = _tempo.GetUtcNow();
            item.Ordem = ++_sequencia;
        }
    }

    private void AvisarDepois(Guid id) => AoMudarEstado?.Invoke(id);

    private sealed class Item(Guid id)
    {
        public Guid Id { get; } = id;
        public string? Pendente { get; set; }
        public string? UltimoGravado { get; set; }
        public DateTimeOffset PendenteDesde { get; set; }
        public DateTimeOffset? Vence { get; set; }
        public long Ordem { get; set; }
        public bool Gravando { get; set; }
        public bool Tentado { get; set; }
        public int Tentativas { get; set; }
        public Erro? UltimoErro { get; set; }
        public EstadoDeGravacaoDaNota Estado { get; set; } = EstadoDeGravacaoDaNota.Salvo;
    }
}
