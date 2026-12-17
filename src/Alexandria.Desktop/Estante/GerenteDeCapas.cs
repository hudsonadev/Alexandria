using System.Windows;
using System.Windows.Media;
using Alexandria.Application.Capas;
using Alexandria.Desktop.Servicos;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Estante;

/// <summary>
/// Liga o <see cref="IServicoDeCapas"/> as capas da tela (CAPA-DO-LIVRO 3): para cada <see cref="CapaVisivel"/> pede a capa do livro, poe a imagem quando ha, e recebe
/// <see cref="IServicoDeCapas.CapaPronta"/> (thread de segundo plano) para trocar a capa desenhada pela imagem gerada agora, com o fade de 200 ms (sem fade com movimento
/// reduzido). Do cache a troca e sem animacao. Pedidos vao UM POR VEZ (a Estante nao dispara centenas de consultas juntas). Nunca lanca: o pior caso e a capa desenhada.
/// Metodos publicos so na thread da interface.
/// </summary>
internal sealed class GerenteDeCapas : IDisposable
{
    private enum Fase
    {
        Carregando,
        Gerando,
        ComImagem,
        Desenhada,
    }

    private sealed class Registro(LivroId id, bool podeTerImagem)
    {
        public LivroId Id { get; set; } = id;

        public bool PodeTerImagem { get; set; } = podeTerImagem;

        public int Versao { get; set; }

        public Fase Fase { get; set; } = Fase.Carregando;
    }

    private readonly IServicoDeCapas _servico;
    private readonly IDespachanteDaUi _ui;
    private readonly ILogger _log;
    private readonly Func<bool> _movimentoPermitido;
    private readonly Func<double> _escala;
    private readonly Dictionary<CapaVisivel, Registro> _alvos = [];
    private readonly SemaphoreSlim _vez = new(1, 1);
    private readonly CancellationTokenSource _encerramento = new();
    private readonly List<Task> _tarefas = [];
    private double _escalaAtual = 1.0;
    private bool _liberado;

    public GerenteDeCapas(IServicoDeCapas servico, IDespachanteDaUi ui, ILogger log, Func<bool>? movimentoPermitido = null, Func<double>? escala = null)
    {
        _servico = servico ?? throw new ArgumentNullException(nameof(servico));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _movimentoPermitido = movimentoPermitido ?? (() => SystemParameters.ClientAreaAnimation);
        _escala = escala ?? ImagensDeCapa.EscalaDoMonitor;
        _servico.CapaPronta += AoCapaPronta;
    }

    /// <summary>Quantas capas estao esperando a geracao (Gerando). Para os testes e para a nova varredura.</summary>
    internal int EmGeracao => _alvos.Values.Count(r => r.Fase == Fase.Gerando);

    /// <summary>Termina quando os pedidos feitos ate agora acabaram (os testes esperam por aqui; a tela nao).</summary>
    internal Task AguardarAsync()
    {
        Task[] tarefas;
        lock (_tarefas)
        {
            tarefas = [.. _tarefas];
        }

        return Task.WhenAll(tarefas);
    }

    /// <summary>
    /// Pede a capa do livro para este lugar. Pode ser chamado de novo (escolha mudou, PDF voltou): o pedido mais novo vence e o anterior e descartado.
    /// <paramref name="podeTerImagem"/> falso (escolha "capa desenhada") nem consulta o servico.
    /// </summary>
    public void Pedir(LivroId id, CapaVisivel alvo, bool podeTerImagem = true)
    {
        ArgumentNullException.ThrowIfNull(alvo);
        if (_liberado)
        {
            return;
        }

        if (!_alvos.TryGetValue(alvo, out var registro))
        {
            _alvos[alvo] = registro = new Registro(id, podeTerImagem);
        }

        registro.Id = id;
        registro.PodeTerImagem = podeTerImagem;
        registro.Versao++;
        registro.Fase = Fase.Carregando;
        var versao = registro.Versao;
        _escalaAtual = _escala();
        var escala = _escalaAtual;
        if (!podeTerImagem)
        {
            alvo.Limpar();
            registro.Fase = Fase.Desenhada;
            return;
        }

        Registrar(Task.Run(() => ConsultarAsync(id, alvo, versao, escala)));
    }

    /// <summary>A capa saiu da tela (livro removido da lista): nao recebe mais nada.</summary>
    public void Esquecer(CapaVisivel alvo) => _alvos.Remove(alvo);

    public void Dispose()
    {
        if (_liberado)
        {
            return;
        }

        _liberado = true;
        _servico.CapaPronta -= AoCapaPronta;
        _encerramento.Cancel();
        _alvos.Clear();
    }

    private void Registrar(Task tarefa)
    {
        lock (_tarefas)
        {
            _tarefas.RemoveAll(t => t.IsCompleted);
            _tarefas.Add(tarefa);
        }
    }

    private async Task ConsultarAsync(LivroId id, CapaVisivel alvo, int versao, double escala)
    {
        try
        {
            await _vez.WaitAsync(_encerramento.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            var capa = await _servico.ObterAsync(id, _encerramento.Token).ConfigureAwait(false);
            var imagem = capa.Estado == EstadoDaCapa.Pronta ? ImagensDeCapa.Carregar(capa, alvo.Medidas.Altura, escala) : null;
            _ui.Postar(() => AplicarDaConsulta(alvo, versao, capa, imagem));
        }
        catch (OperationCanceledException)
        {
            // Encerrando.
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogWarning(e, "Capa: a consulta da capa do livro {LivroId} falhou; fica a capa desenhada.", id);
            _ui.Postar(() => AplicarDaConsulta(alvo, versao, CapaDoCache.Desenhada, null));
        }
        finally
        {
            _vez.Release();
        }
    }

    private void AplicarDaConsulta(CapaVisivel alvo, int versao, CapaDoCache capa, ImageSource? imagem)
    {
        if (_liberado || !_alvos.TryGetValue(alvo, out var registro) || registro.Versao != versao)
        {
            return;
        }

        switch (capa.Estado)
        {
            case EstadoDaCapa.Pronta when imagem is not null:
                alvo.Definir(imagem, capa.Largura, capa.Altura, animar: false);
                registro.Fase = Fase.ComImagem;
                break;
            case EstadoDaCapa.Gerando:
                alvo.Limpar();
                registro.Fase = Fase.Gerando;
                break;
            default:
                alvo.Limpar();
                registro.Fase = Fase.Desenhada;
                break;
        }
    }

    // Termino de uma geracao (thread de segundo plano) -----------------------------------------------------------------------

    private void AoCapaPronta(object? remetente, CapaProntaEventArgs e)
    {
        if (_liberado)
        {
            return;
        }

        try
        {
            // Uma imagem por lugar (alturas diferentes), decodificada aqui, fora da thread da interface.
            var imagens = new Dictionary<LugarDaCapa, ImageSource?>();
            if (e.Capa.Estado == EstadoDaCapa.Pronta)
            {
                var escala = _escalaAtual;
                foreach (var lugar in Enum.GetValues<LugarDaCapa>())
                {
                    imagens[lugar] = ImagensDeCapa.Carregar(e.Capa, MedidasDaCapa.Do(lugar).Altura, escala);
                }
            }

            _ui.Postar(() => AplicarDoEvento(e.Livro, e.Capa, imagens));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log.LogWarning(ex, "Capa: nao deu para mostrar a capa pronta do livro {LivroId}.", e.Livro);
        }
    }

    private void AplicarDoEvento(LivroId livro, CapaDoCache capa, Dictionary<LugarDaCapa, ImageSource?> imagens)
    {
        if (_liberado)
        {
            return;
        }

        var animar = _movimentoPermitido();
        foreach (var (alvo, registro) in _alvos.ToArray())
        {
            if (registro.Id != livro || registro.Fase is not (Fase.Gerando or Fase.Carregando))
            {
                continue;
            }

            registro.Versao++; // uma resposta atrasada da consulta nao desfaz o que o evento trouxe
            if (capa.Estado == EstadoDaCapa.Pronta && imagens.TryGetValue(alvo.Lugar, out var imagem) && imagem is not null)
            {
                alvo.Definir(imagem, capa.Largura, capa.Altura, animar);
                registro.Fase = Fase.ComImagem;
            }
            else
            {
                alvo.Limpar();
                registro.Fase = Fase.Desenhada;
            }
        }

        if (capa.Estado == EstadoDaCapa.Pronta && EmGeracao == 0)
        {
            PedirDeNovoAsDesenhadas();
        }
    }

    /// <summary>
    /// A fila de geracao tem limite: livros alem dele ficaram com a capa desenhada "ate a proxima consulta" (IServicoDeCapas). Quando a fila esvazia, a Estante pergunta de novo por
    /// esses livros. Falha ao gerar e lembrada pelo servico (responde Desenhada sem gerar), entao a nova rodada termina sozinha.
    /// </summary>
    private void PedirDeNovoAsDesenhadas()
    {
        foreach (var (alvo, registro) in _alvos.ToArray())
        {
            if (registro.Fase == Fase.Desenhada && registro.PodeTerImagem && alvo.Lugar == LugarDaCapa.Grade)
            {
                Pedir(registro.Id, alvo, podeTerImagem: true);
            }
        }
    }
}
