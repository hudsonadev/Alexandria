using System.Collections.ObjectModel;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Leitor.Regua;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Marcadores, contagens do painel e régua do Leitor (E3-3), com marcadores "fora do livro" e desfazer da exclusão (E3-5).
/// <para>
/// Contrato para a tela (Demeter): o botão de marcador da barra liga a <see cref="AlternarMarcadorCommand"/> (Ctrl+D também) e mostra
/// <see cref="PaginaAtualMarcada"/> (ícone ouro cheio, estado alternado para o leitor de tela). O painel lista <see cref="Marcadores"/>
/// (já por página crescente; <see cref="MarcadorDoPainel.EhPaginaAtual"/> dá o "ESTA PÁGINA"; <see cref="MarcadorDoPainel.ExclusaoRecente"/>
/// troca a linha por "Marcador excluído · Desfazer"), depois, se <see cref="TemMarcadoresForaDoLivro"/>, a seção FORA DO LIVRO com
/// <see cref="MarcadoresForaDoLivro"/> e <see cref="TextoDoForaDoLivro"/> (sem ir à página), e as contagens
/// (<see cref="ContagemDeMarcadores"/>, <see cref="ContagemDeDestaques"/>, <see cref="ContagemDeNotas"/>; <see cref="ResumoDasContagens"/>).
/// Cada item chama <see cref="IrParaMarcadorCommand"/>, <see cref="ExcluirMarcadorCommand"/> e <see cref="DesfazerExclusaoCommand"/> com o
/// próprio item como parâmetro. A tela avisa <see cref="PausarDesfazer"/> / <see cref="RetomarDesfazer"/> (mouse na linha, foco em Desfazer),
/// chama <see cref="DispensarDesfazeres"/> ao fechar o painel e lê <see cref="AnuncioDoPainel"/> (região viva Polite) e
/// <see cref="AvisoDeMarcador"/> (faixa de erro). A régua desenha <see cref="Regua"/> (marcas, posição atual) e chama
/// <see cref="IrParaPosicaoDaReguaAsync"/> ao clicar no trilho ou <see cref="IrParaMarcaDaReguaAsync"/> numa marca. Tudo muda só na thread
/// da interface.
/// </para>
/// <para>
/// Ctrl+D vindo do viewer é tratado aqui (não chega a <see cref="AtalhoPressionado"/>). Quando a tela captura Ctrl+D fora do viewer,
/// executa o mesmo comando. Alternar, excluir e desfazer correm em fila, uma por vez e na ordem em que foram pedidas; duas teclas seguidas
/// ligam e desligam. Falha do banco não derruba nada: <see cref="ErroDeMarcador"/> traz o erro (e some na próxima operação que der certo).
/// </para>
/// </summary>
public sealed partial class LeitorViewModel
{
    /// <summary>Tempo para desfazer a exclusão de um marcador (LEITOR-ERROS 13.2). Pausa enquanto a tela sinalizar mouse ou foco na linha.</summary>
    public static readonly TimeSpan TempoParaDesfazer = TimeSpan.FromSeconds(5);

    private readonly ObservableCollection<MarcadorDoPainel> _marcadores = [];
    private readonly ObservableCollection<MarcadorDoPainel> _foraDoLivro = [];
    private readonly Dictionary<Guid, ExclusaoPendente> _exclusoes = [];
    private readonly HashSet<Guid> _idsNoBanco = [];
    private readonly SemaphoreSlim _filaDeMarcadores = new(1, 1);
    private List<MarcadorDoPainel> _todosOsMarcadores = [];
    private string? _anuncioDoPainel;

    /// <summary>
    /// Os marcadores que existem neste PDF (página de 1 ao total), por página crescente (uma linha por página no máximo). Uma linha com
    /// <see cref="MarcadorDoPainel.ExclusaoRecente"/> é a linha de desfazer: o marcador já saiu do banco, da régua e do ícone da barra.
    /// </summary>
    public ReadOnlyObservableCollection<MarcadorDoPainel> Marcadores { get; }

    /// <summary>
    /// Marcadores com página além do fim do PDF (DATA-MODEL 7.5: arquivo trocado ou dado ruim), em lista separada "FORA DO LIVRO": sem ir à
    /// página, só excluir. A contagem "Marcadores N" os inclui; a régua os ignora.
    /// </summary>
    public ReadOnlyObservableCollection<MarcadorDoPainel> MarcadoresForaDoLivro { get; }

    /// <summary>Há marcadores em <see cref="MarcadoresForaDoLivro"/> (a tela mostra a seção).</summary>
    [ObservableProperty]
    private bool _temMarcadoresForaDoLivro;

    /// <summary>"O PDF atual tem 340 páginas. Estes marcadores apontam para páginas que ele não tem."</summary>
    public string TextoDoForaDoLivro => TextosDoPainel.ExplicacaoDoForaDoLivro(TotalPaginas);

    /// <summary>A página em leitura tem marcador (ícone ouro cheio; estado alternado do botão).</summary>
    [ObservableProperty]
    private bool _paginaAtualMarcada;

    /// <summary>"Marcadores N" do painel (inclui os fora do livro; não inclui o que está na janela de desfazer).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResumoDasContagens))]
    private int _contagemDeMarcadores;

    /// <summary>"Destaques N" do painel. Zero até o E4.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResumoDasContagens))]
    private int _contagemDeDestaques;

    /// <summary>"Notas N" do painel. Zero até o E4.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResumoDasContagens))]
    private int _contagemDeNotas;

    /// <summary>A régua do livro: posição, marcas e hit-test (sem tipos WPF).</summary>
    [ObservableProperty]
    private ModeloDaRegua _regua = ModeloDaRegua.Vazia;

    /// <summary>
    /// Última falha ao alternar, excluir ou desfazer marcador (nada foi gravado); nulo quando a última operação deu certo. Atribuir nulo
    /// (o X do aviso) também limpa <see cref="AvisoDeMarcador"/>. O texto a mostrar é o de <see cref="AvisoDeMarcador"/>.
    /// </summary>
    [ObservableProperty]
    private Erro? _erroDeMarcador;

    /// <summary>
    /// O aviso de marcador (LEITOR-ERROS 4.2): "Não deu para marcar a p. 112." (mármore) + "Nada foi alterado; tente de novo." (tinta2).
    /// Nulo quando <see cref="ErroDeMarcador"/> é nulo. Substitui o texto genérico anterior.
    /// </summary>
    [ObservableProperty]
    private TextoDoAvisoDeMarcador? _avisoDeMarcador;

    /// <summary>
    /// Anúncio para leitor de tela (Polite): "Marcador da página 97 excluído." / "Marcador da página 97 de volta.". Cada atribuição
    /// notifica, mesmo com o mesmo texto (excluir, desfazer e excluir de novo anuncia as três vezes).
    /// </summary>
    public string? AnuncioDoPainel
    {
        get => _anuncioDoPainel;
        private set
        {
            _anuncioDoPainel = value;
            OnPropertyChanged();
        }
    }

    /// <summary>"Marcadores 1 · Destaques 3 · Notas 2" (FLUXO, estado leitor).</summary>
    public string ResumoDasContagens => $"Marcadores {ContagemDeMarcadores} · Destaques {ContagemDeDestaques} · Notas {ContagemDeNotas}";

    private bool PodeUsarMarcadores => Estado == EstadoDoLeitor.Lendo;

    // ---------- comandos ----------

    /// <summary>
    /// Liga/desliga o marcador da página que está em leitura (Ctrl+D). Só no estado Lendo. A página é a de quando o comando foi pedido.
    /// Marcar a página de um marcador que está na janela de desfazer encerra a janela (não há mais o que desfazer).
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeUsarMarcadores))]
    public async Task AlternarMarcadorAsync()
    {
        if (!PodeUsarMarcadores || LivroAtual is not { } livro || PaginaAtual < 1)
        {
            return;
        }

        var pagina = new NumeroPagina(PaginaAtual);
        var desmarcando = PaginaAtualMarcada;
        await _filaDeMarcadores.WaitAsync(CancellationToken.None).ConfigureAwait(true);
        try
        {
            if (!DaMesmaLeitura(livro))
            {
                return; // voltou para a Estante ou abriu outro livro enquanto esperava a vez
            }

            var resultado = await _alternar.ExecutarAsync(livro, pagina, CancellationToken.None).ConfigureAwait(true);
            if (resultado.Falhou)
            {
                RegistrarErroDeMarcador(resultado.Erro, desmarcando ? OperacaoDeMarcador.Desmarcar : OperacaoDeMarcador.Marcar, pagina.Valor);
                _log.LogWarning("Leitor: o marcador da p. {Pagina} nao foi alterado ({Codigo}).", pagina, resultado.Erro.Codigo);
                return;
            }

            ErroDeMarcador = null;
            if (DaMesmaLeitura(livro))
            {
                AplicarMarcas(resultado.Valor.Marcas);
            }
        }
        finally
        {
            _filaDeMarcadores.Release();
        }
    }

    /// <summary>Rola o viewer até a página do marcador (clique no item do painel). Itens fora do livro e linhas de desfazer não vão a lugar nenhum.</summary>
    [RelayCommand(CanExecute = nameof(PodeUsarMarcadores))]
    public async Task IrParaMarcadorAsync(MarcadorDoPainel? marcador)
    {
        if (marcador is { PodeIrParaAPagina: true })
        {
            await IrParaPaginaAsync(marcador.Pagina).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Exclui o marcador do item do painel (a exclusão é gravada na hora) e abre a janela de <see cref="TempoParaDesfazer"/> para desfazer: o
    /// item continua em <see cref="Marcadores"/> (ou em <see cref="MarcadoresForaDoLivro"/>) como linha de desfazer. Idempotente: item que já
    /// não existe só atualiza a lista; item que já está na janela de desfazer não faz nada.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeUsarMarcadores))]
    public async Task ExcluirMarcadorAsync(MarcadorDoPainel? marcador)
    {
        if (marcador is null || marcador.ExclusaoRecente || !PodeUsarMarcadores || LivroAtual is not { } livro)
        {
            return;
        }

        await _filaDeMarcadores.WaitAsync(CancellationToken.None).ConfigureAwait(true);
        try
        {
            if (!DaMesmaLeitura(livro))
            {
                return;
            }

            var resultado = await _excluir.ExecutarAsync(livro, marcador.Id, CancellationToken.None).ConfigureAwait(true);
            if (resultado.Falhou)
            {
                RegistrarErroDeMarcador(resultado.Erro, OperacaoDeMarcador.Excluir, marcador.Pagina);
                _log.LogWarning("Leitor: o marcador da p. {Pagina} nao foi excluido ({Codigo}).", marcador.Pagina, resultado.Erro.Codigo);
                return;
            }

            ErroDeMarcador = null;
            if (DaMesmaLeitura(livro))
            {
                IniciarJanelaDeDesfazer(marcador); // antes de aplicar: a fotografia nova nao tem o marcador e a linha de desfazer fica no lugar dele
                AplicarMarcas(resultado.Valor);
                AnuncioDoPainel = TextosDoPainel.AnuncioDeExclusao(marcador.Pagina);
            }
        }
        finally
        {
            _filaDeMarcadores.Release();
        }
    }

    /// <summary>
    /// Desfazer a exclusão (botão "Desfazer" da linha): grava de volta o mesmo marcador (mesmo id e página; <see cref="IReinserirMarcador"/>).
    /// Idempotente: sem janela aberta para o item não faz nada. Falha: <see cref="AvisoDeMarcador"/> "Não deu para desfazer. O marcador da p. N
    /// continua excluído." e a janela recomeça (uma nova tentativa é possível enquanto durar).
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeUsarMarcadores))]
    public async Task DesfazerExclusaoAsync(MarcadorDoPainel? marcador)
    {
        if (marcador is null || !PodeUsarMarcadores || LivroAtual is not { } livro || !_exclusoes.TryGetValue(marcador.Id, out var exclusao))
        {
            return;
        }

        exclusao.Desfazendo = true;
        exclusao.Parar(); // enquanto grava, o tempo nao pode apagar a linha por baixo
        await _filaDeMarcadores.WaitAsync(CancellationToken.None).ConfigureAwait(true);
        try
        {
            if (!DaMesmaLeitura(livro) || !_exclusoes.TryGetValue(marcador.Id, out var atual) || !ReferenceEquals(atual, exclusao))
            {
                return; // a leitura acabou, o marcador foi recriado (Ctrl+D) ou a janela ja se encerrou
            }

            var resultado = _colaboradores.Reinserir is { } reinserir
                ? await reinserir.ExecutarAsync(livro, marcador.Id, new NumeroPagina(marcador.Pagina), marcador.CriadoEm, CancellationToken.None).ConfigureAwait(true)
                : Resultado<MarcasDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar));
            if (!DaMesmaLeitura(livro))
            {
                return;
            }

            if (resultado.Falhou)
            {
                RegistrarErroDeMarcador(resultado.Erro, OperacaoDeMarcador.Desfazer, marcador.Pagina);
                _log.LogWarning("Leitor: o marcador da p. {Pagina} nao foi desfeito ({Codigo}).", marcador.Pagina, resultado.Erro.Codigo);
                exclusao.Desfazendo = false;
                if (!exclusao.Pausada)
                {
                    exclusao.Armar(); // nova tentativa possivel enquanto a janela durar
                }

                return;
            }

            ErroDeMarcador = null;
            AplicarMarcas(resultado.Valor); // o marcador esta no banco de novo: a janela se encerra la dentro
            AnuncioDoPainel = TextosDoPainel.AnuncioDeVolta(marcador.Pagina);
        }
        finally
        {
            exclusao.Desfazendo = false;
            _filaDeMarcadores.Release();
        }
    }

    /// <summary>
    /// O mouse entrou na linha de desfazer ou o foco foi para "Desfazer": o tempo pausa (WCAG 2.2.1). Sem janela aberta para o item, não faz nada.
    /// </summary>
    public void PausarDesfazer(MarcadorDoPainel? marcador)
    {
        if (marcador is not null && _exclusoes.TryGetValue(marcador.Id, out var exclusao) && !exclusao.Pausada)
        {
            exclusao.Pausada = true;
            exclusao.Parar();
        }
    }

    /// <summary>O mouse saiu da linha e o foco saiu de "Desfazer": o tempo recomeça com <see cref="TempoParaDesfazer"/> inteiros.</summary>
    public void RetomarDesfazer(MarcadorDoPainel? marcador)
    {
        if (marcador is not null && _exclusoes.TryGetValue(marcador.Id, out var exclusao) && exclusao.Pausada)
        {
            exclusao.Pausada = false;
            if (!exclusao.Desfazendo)
            {
                exclusao.Armar();
            }
        }
    }

    /// <summary>
    /// Encerra todas as janelas de desfazer sem desfazer nada (fechar o painel com F9 ou X): as exclusões já estavam gravadas e valem; as
    /// linhas somem. Voltar à Estante, abrir outro livro e fechar o app fazem o mesmo sozinhos.
    /// </summary>
    public void DispensarDesfazeres()
    {
        if (_desfazeresDeDestaque.Count > 0)
        {
            EncerrarTodosOsDesfazeresDeDestaque(); // E7-5: as linhas "Destaque excluido · Desfazer" tambem somem; as exclusoes valem
            AtualizarDestaquesDoPainel();
        }

        if (_exclusoes.Count == 0)
        {
            return;
        }

        foreach (var id in _exclusoes.Keys.ToArray())
        {
            EncerrarJanelaDeDesfazer(id);
        }

        AtualizarDerivadosDaPagina();
    }

    private void RegistrarErroDeMarcador(Erro erro, OperacaoDeMarcador operacao, int pagina)
    {
        AvisoDeMarcador = TextosDoPainel.AvisoDeMarcador(erro, operacao, pagina);
        ErroDeMarcador = erro;
    }

    partial void OnErroDeMarcadorChanged(Erro? value)
    {
        if (value is null)
        {
            AvisoDeMarcador = null;
        }
    }

    // ---------- janela de desfazer ----------

    private void IniciarJanelaDeDesfazer(MarcadorDoPainel marcador)
    {
        EncerrarJanelaDeDesfazer(marcador.Id);
        marcador.ExclusaoRecente = true;
        marcador.EhPaginaAtual = false;
        var exclusao = new ExclusaoPendente(this, marcador);
        _exclusoes[marcador.Id] = exclusao;
        exclusao.Armar();
    }

    /// <summary>Encerra a janela do marcador (temporizador e estado), sem mexer nas listas. Sem janela, não faz nada.</summary>
    private void EncerrarJanelaDeDesfazer(Guid id)
    {
        if (_exclusoes.Remove(id, out var exclusao))
        {
            exclusao.Parar();
            exclusao.Item.ExclusaoRecente = false;
        }
    }

    /// <summary>O tempo da janela acabou: a linha e o rótulo do grupo somem; a exclusão já valia.</summary>
    private void ExpirarJanela(ExclusaoPendente exclusao, int geracao)
    {
        if (exclusao.Geracao != geracao || exclusao.Pausada || exclusao.Desfazendo
            || !_exclusoes.TryGetValue(exclusao.Item.Id, out var atual) || !ReferenceEquals(atual, exclusao))
        {
            return;
        }

        EncerrarJanelaDeDesfazer(exclusao.Item.Id);
        AtualizarDerivadosDaPagina();
    }

    private sealed class ExclusaoPendente(LeitorViewModel dono, MarcadorDoPainel item)
    {
        private ITimer? _temporizador;

        public MarcadorDoPainel Item { get; } = item;

        public bool Pausada { get; set; }

        public bool Desfazendo { get; set; }

        /// <summary>Invalida um vencimento que já saiu do temporizador mas ainda não chegou à thread da interface.</summary>
        public int Geracao { get; private set; }

        /// <summary>(Re)inicia a contagem com o tempo inteiro.</summary>
        public void Armar()
        {
            Geracao++;
            var geracao = Geracao;
            _temporizador?.Dispose();
            _temporizador = dono._tempo.CreateTimer(_ => dono.NaUi(() => dono.ExpirarJanela(this, geracao)), null, TempoParaDesfazer, Timeout.InfiniteTimeSpan);
        }

        public void Parar()
        {
            Geracao++;
            _temporizador?.Dispose();
            _temporizador = null;
        }
    }

    // ---------- régua ----------

    /// <summary>
    /// Clique no trilho da régua: vai à página da coordenada normalizada [0,1] (<see cref="ModeloDaRegua.PaginaNaPosicao"/>). Fora do estado
    /// Lendo, ou com coordenada que não é número, não faz nada. O viewer rola e o <c>posicaoMudou</c> atualiza <see cref="PaginaAtual"/>.
    /// </summary>
    public async Task IrParaPosicaoDaReguaAsync(double posicao)
    {
        if (double.IsNaN(posicao))
        {
            return;
        }

        var pagina = Regua.PaginaNaPosicao(posicao); // 0 = sem livro: o IrParaPaginaAsync recusa
        await IrParaPaginaAsync(pagina).ConfigureAwait(true);
    }

    /// <summary>Clique (ou Enter) numa marca da régua: vai à página da marca.</summary>
    public async Task IrParaMarcaDaReguaAsync(MarcaDaRegua marca)
    {
        ArgumentNullException.ThrowIfNull(marca);
        await IrParaPaginaAsync(marca.Pagina).ConfigureAwait(true);
    }

    // ---------- estado ----------

    private bool DaMesmaLeitura(LivroId livro) => Estado == EstadoDoLeitor.Lendo && LivroAtual == livro;

    /// <summary>
    /// Troca lista, contagens, marca da página e régua pela fotografia nova (uma vez só, sem estados intermediários visíveis). Os itens
    /// que já existiam mantêm a instância (a tela não perde foco). Linhas de desfazer sobrevivem, no lugar do marcador excluído, a menos que o
    /// marcador tenha voltado (desfazer) ou a página tenha sido marcada de novo (Ctrl+D): então a janela se encerra.
    /// </summary>
    private void AplicarMarcas(MarcasDoLivro marcas)
    {
        _idsNoBanco.Clear();
        var itens = new List<MarcadorDoPainel>();
        foreach (var marcador in marcas.Marcadores)
        {
            _idsNoBanco.Add(marcador.Id);
            itens.Add(_todosOsMarcadores.FirstOrDefault(m => m.Id == marcador.Id) ?? new MarcadorDoPainel(marcador));
        }

        foreach (var (id, exclusao) in _exclusoes.ToArray())
        {
            if (_idsNoBanco.Contains(id) || itens.Any(m => m.Pagina == exclusao.Item.Pagina))
            {
                EncerrarJanelaDeDesfazer(id);
            }
            else
            {
                itens.Add(exclusao.Item);
            }
        }

        _todosOsMarcadores = [.. itens.OrderBy(m => m.Pagina)];
        ContagemDeMarcadores = marcas.Contagens.Marcadores;
        ContagemDeDestaques = marcas.Contagens.Destaques;
        ContagemDeNotas = marcas.Contagens.Notas;
        AtualizarDerivadosDaPagina();
    }

    /// <summary>
    /// Recalcula o que depende da página atual, do total e da lista: "esta página", "fora do livro", ícone do botão e régua. A régua e o ícone
    /// só enxergam marcadores reais (nem as linhas de desfazer, nem os fora do livro).
    /// </summary>
    private void AtualizarDerivadosDaPagina()
    {
        _todosOsMarcadores.RemoveAll(m => !m.ExclusaoRecente && !_idsNoBanco.Contains(m.Id)); // linha de desfazer que acabou
        var total = TotalPaginas;
        var marcada = false;
        foreach (var item in _todosOsMarcadores)
        {
            item.EhForaDoLivro = total >= 1 && item.Pagina > total;
            var atual = !item.ExclusaoRecente && item.Pagina == PaginaAtual;
            item.EhPaginaAtual = atual;
            marcada |= atual;
        }

        Sincronizar(_marcadores, _todosOsMarcadores.Where(m => !m.EhForaDoLivro));
        Sincronizar(_foraDoLivro, _todosOsMarcadores.Where(m => m.EhForaDoLivro));
        TemMarcadoresForaDoLivro = _foraDoLivro.Count > 0;
        OnPropertyChanged(nameof(TextoDoForaDoLivro));
        PaginaAtualMarcada = marcada;
        Regua = ModeloDaRegua.Criar(
            total, PaginaAtual, _todosOsMarcadores.Where(m => !m.ExclusaoRecente && !m.EhForaDoLivro).Select(m => (m.Pagina, TipoDeMarcaDaRegua.Marcador)),
            _paginasDaBusca);
    }

    /// <summary>
    /// Leva <paramref name="destino"/> a <paramref name="desejados"/> por remoções, inserções e movimentos pontuais (nunca Clear): a tela mantém
    /// os contêineres dos itens que continuam (foco e rolagem) e sabe QUAL item saiu (para mandar o foco ao vizinho).
    /// </summary>
    internal static void Sincronizar<T>(ObservableCollection<T> destino, IEnumerable<T> desejados)
        where T : class
    {
        var lista = desejados.ToList();
        if (destino.SequenceEqual(lista))
        {
            return;
        }

        for (var i = destino.Count - 1; i >= 0; i--)
        {
            if (!lista.Contains(destino[i]))
            {
                destino.RemoveAt(i);
            }
        }

        for (var i = 0; i < lista.Count; i++)
        {
            if (i < destino.Count && ReferenceEquals(destino[i], lista[i]))
            {
                continue;
            }

            var atual = destino.IndexOf(lista[i]);
            if (atual >= 0)
            {
                destino.Move(atual, i);
            }
            else
            {
                destino.Insert(i, lista[i]);
            }
        }
    }

    private void LimparMarcadores()
    {
        foreach (var id in _exclusoes.Keys.ToArray())
        {
            EncerrarJanelaDeDesfazer(id);
        }

        _todosOsMarcadores = [];
        _idsNoBanco.Clear();
        _marcadores.Clear();
        _foraDoLivro.Clear();
        TemMarcadoresForaDoLivro = false;
        ContagemDeMarcadores = 0;
        ContagemDeDestaques = 0;
        ContagemDeNotas = 0;
        PaginaAtualMarcada = false;
        ErroDeMarcador = null;
        Regua = ModeloDaRegua.Vazia;
    }

    partial void OnPaginaAtualChanged(int value) => AtualizarDerivadosDaPagina();

    partial void OnTotalPaginasChanged(int value) => AtualizarDerivadosDaPagina();

    partial void OnEstadoChanged(EstadoDoLeitor value)
    {
        AlternarMarcadorCommand.NotifyCanExecuteChanged();
        IrParaMarcadorCommand.NotifyCanExecuteChanged();
        ExcluirMarcadorCommand.NotifyCanExecuteChanged();
        DesfazerExclusaoCommand.NotifyCanExecuteChanged();
        DesfazerExclusaoDeDestaqueCommand.NotifyCanExecuteChanged();
        RestaurarDeUmBackupCommand.NotifyCanExecuteChanged();
        AbrirSeletorDeImportacaoCommand.NotifyCanExecuteChanged();
        NotificarComandosDeNavegacao();
        NotificarComandosDoErro();
        NotificarComandosDeNotas(); // E4-3 (ligacao minima da tela): sem isto "+ Nota nesta pagina" nascia desabilitado e nunca reabilitava
        if (value is not (EstadoDoLeitor.Lendo or EstadoDoLeitor.Abrindo))
        {
            DescartarABuscaDoLivro(); // a busca so existe com o livro a vista (E5-4)
        }

        if (value != EstadoDoLeitor.Lendo)
        {
            SelecaoAtual = Viewer.Protocolo.SelecaoDoLeitor.Vazia; // a selecao so existe com o documento aberto (E4-1)
        }
    }
}
