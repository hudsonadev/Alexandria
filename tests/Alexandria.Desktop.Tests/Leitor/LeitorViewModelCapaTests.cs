using Alexandria.Application.Capas;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>"Usar esta pagina como capa" no LeitorViewModel (1.1.0, CAPA-DO-LIVRO 5): menu da pagina, aviso depois da escolha, falha e ponte com a Estante. Sem janela nem WebView2.</summary>
public sealed class LeitorViewModelCapaTests
{
    private readonly Registro _registro = new();
    private readonly RelogioManual _relogio = new();
    private readonly AbrirEmMemoria _abrir;
    private readonly ViewerFalso _viewer;
    private readonly CapaFalsa _capa = new();
    private readonly PonteFalsaDaCapa _ponte = new();
    private readonly LeitorViewModel _vm;
    private readonly List<PedidoDeMenuDaPagina> _menus = [];

    public LeitorViewModelCapaTests()
    {
        var salvar = new SalvarEmMemoria(_registro);
        var marcadores = new MarcadoresEmMemoria(_registro);
        _abrir = new AbrirEmMemoria(salvar, marcadores);
        _viewer = new ViewerFalso(_registro);
        var colaboradores = new ColaboradoresDoLeitor { ObterCapa = _capa, DefinirCapa = _capa, Estante = _ponte };
        _vm = new LeitorViewModel(_abrir, salvar, marcadores, marcadores, new JanelaFalsa(_registro, _viewer), new ShellFalso(_registro), _relogio, NullLoggerFactory.Instance, null, colaboradores);
        _vm.MenuDaPaginaSolicitado += (_, pedido) => _menus.Add(pedido);
    }

    private async Task<Livro> AbrirAsync()
    {
        var livro = _abrir.Semear(340);
        _capa.Atual = new CapaDoLivro(livro.Id, EscolhaDaCapa.Primeira, 340);
        await _vm.AbrirAsync(livro.Id);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        return livro;
    }

    [Fact]
    public void Os_textos_do_menu_e_do_aviso_sao_os_do_desenho()
    {
        Assert.Equal("Usar esta página como capa", LeitorViewModel.TextoDoItemUsarComoCapa);
        Assert.Equal("Esta página é a capa", LeitorViewModel.TextoDoItemJaEhACapa);
        Assert.Equal("Para voltar à página 1: Editar informações, na Estante.", LeitorViewModel.TextoDaOrientacaoDoAvisoDaCapa);
        Assert.Equal(TimeSpan.FromSeconds(6), LeitorViewModel.TempoDoAvisoDaCapa);
    }

    [Fact]
    public async Task O_botao_direito_pede_o_menu_com_a_pagina_e_o_ponto_do_viewer()
    {
        await AbrirAsync();

        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(37, 412.5, 280));

        var pedido = Assert.Single(_menus);
        Assert.Equal(37, pedido.Pagina);
        Assert.Equal(412.5, pedido.X);
        Assert.Equal(280, pedido.Y);
        Assert.False(pedido.PaginaJaEhACapa);
        Assert.Equal("Usar esta página como capa", _vm.TextoDoItemDoMenuDaCapa);
    }

    [Fact]
    public async Task Na_pagina_que_ja_e_a_capa_o_item_diz_isso_e_fica_sem_efeito()
    {
        var livro = await AbrirAsync();
        _capa.Atual = new CapaDoLivro(livro.Id, new EscolhaDaCapa(ModoDaCapa.Pagina, 37), 340);

        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(37, 10, 10));

        Assert.True(Assert.Single(_menus).PaginaJaEhACapa);
        Assert.Equal("Esta página é a capa", _vm.TextoDoItemDoMenuDaCapa);
        await _vm.UsarPaginaComoCapaAsync();
        Assert.Empty(_capa.Escolhidas);
        Assert.False(_vm.AvisoDaCapaVisivel);
    }

    [Fact]
    public async Task Capa_na_pagina_1_por_padrao_deixa_a_pagina_1_como_a_capa()
    {
        await AbrirAsync();

        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(1, 10, 10));
        Assert.True(Assert.Single(_menus).PaginaJaEhACapa);

        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(2, 10, 10));
        Assert.False(_menus[^1].PaginaJaEhACapa);
    }

    [Fact]
    public async Task Escolher_grava_a_pagina_mostra_o_aviso_sem_acao_e_avisa_a_Estante()
    {
        var livro = await AbrirAsync();
        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(37, 10, 10));

        await _vm.UsarPaginaComoCapaAsync();

        Assert.Equal([(livro.Id, 37)], _capa.Escolhidas);
        Assert.True(_vm.AvisoDaCapaVisivel);
        Assert.False(_vm.AvisoDaCapaEhErro);
        Assert.Equal("A página 37 agora é a capa deste livro.", _vm.TextoDoAvisoDaCapa);
        Assert.Equal("Para voltar à página 1: Editar informações, na Estante.", _vm.OrientacaoDoAvisoDaCapa);
        Assert.Equal([livro.Id], _ponte.CapasMudadas);
    }

    [Fact]
    public async Task O_aviso_some_sozinho_em_6_segundos_e_nao_antes()
    {
        await AbrirAsync();
        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(5, 10, 10));
        await _vm.UsarPaginaComoCapaAsync();

        _relogio.Avancar(TimeSpan.FromMilliseconds(5900));
        Assert.True(_vm.AvisoDaCapaVisivel);

        _relogio.Avancar(TimeSpan.FromMilliseconds(100));
        Assert.False(_vm.AvisoDaCapaVisivel);
        Assert.Null(_vm.TextoDoAvisoDaCapa);
    }

    [Fact]
    public async Task Uma_segunda_escolha_reinicia_os_6_segundos()
    {
        await AbrirAsync();
        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(5, 10, 10));
        await _vm.UsarPaginaComoCapaAsync();
        _relogio.Avancar(TimeSpan.FromSeconds(4));
        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(9, 10, 10));
        await _vm.UsarPaginaComoCapaAsync();

        _relogio.Avancar(TimeSpan.FromSeconds(4));

        Assert.True(_vm.AvisoDaCapaVisivel);
        Assert.Equal("A página 9 agora é a capa deste livro.", _vm.TextoDoAvisoDaCapa);
    }

    [Fact]
    public async Task Falha_ao_gravar_mostra_a_frase_do_app_em_terracota_sem_avisar_a_Estante()
    {
        await AbrirAsync();
        _capa.Falhar = true;
        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(5, 10, 10));

        await _vm.UsarPaginaComoCapaAsync();

        Assert.True(_vm.AvisoDaCapaEhErro);
        Assert.Equal("Não deu para salvar. Nada foi alterado. Tente de novo.", _vm.TextoDoAvisoDaCapa);
        Assert.Null(_vm.OrientacaoDoAvisoDaCapa);
        Assert.Empty(_ponte.CapasMudadas);
    }

    [Fact]
    public async Task Sem_documento_aberto_o_pedido_do_viewer_e_ignorado()
    {
        var livro = _abrir.Semear(340);
        _capa.Atual = new CapaDoLivro(livro.Id, EscolhaDaCapa.Primeira, 340);

        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(5, 10, 10));

        Assert.Empty(_menus);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Voltar_para_a_Estante_fecha_o_aviso()
    {
        await AbrirAsync();
        _viewer.DispararMenuDaPagina(new MenuDaPaginaPedido(5, 10, 10));
        await _vm.UsarPaginaComoCapaAsync();

        await _vm.VoltarAsync();
        var outro = _abrir.Semear(10);
        _capa.Atual = new CapaDoLivro(outro.Id, EscolhaDaCapa.Primeira, 10);
        await _vm.AbrirAsync(outro.Id);

        Assert.False(_vm.AvisoDaCapaVisivel);
    }
}

internal sealed class CapaFalsa : IObterCapaDoLivro, IDefinirCapaDoLivro
{
    public CapaDoLivro? Atual { get; set; }

    public bool Falhar { get; set; }

    public List<(LivroId Livro, int Pagina)> Escolhidas { get; } = [];

    public Task<Resultado<CapaDoLivro>> ExecutarAsync(LivroId id, CancellationToken ct) =>
        Task.FromResult(Atual is { } atual ? Resultado<CapaDoLivro>.Ok(atual) : Resultado<CapaDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Capa.PaginaForaDoLivro)));

    public Task<Resultado<CapaDoLivro>> ExecutarAsync(LivroId id, EscolhaDaCapa escolha, CancellationToken ct)
    {
        Atual = new CapaDoLivro(id, escolha, Atual?.TotalPaginas ?? 1);
        return Task.FromResult(Resultado<CapaDoLivro>.Ok(Atual));
    }

    public Task<Resultado<CapaDoLivro>> EscolherPaginaAsync(LivroId id, int pagina, CancellationToken ct)
    {
        if (Falhar)
        {
            return Task.FromResult(Resultado<CapaDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Capa.PaginaForaDoLivro)));
        }

        Escolhidas.Add((id, pagina));
        var escolha = pagina == 1 ? EscolhaDaCapa.Primeira : new EscolhaDaCapa(ModoDaCapa.Pagina, pagina);
        Atual = new CapaDoLivro(id, escolha, Atual?.TotalPaginas ?? 1);
        return Task.FromResult(Resultado<CapaDoLivro>.Ok(Atual));
    }
}

internal sealed class PonteFalsaDaCapa : IPonteDaEstante
{
    public List<LivroId> CapasMudadas { get; } = [];

    public bool ImportacaoEmAndamento => false;

    public Task ImportarAsync(IReadOnlyList<string> caminhos) => Task.CompletedTask;

    public Task<bool> RemoverLivroAsync(LivroId id, string? titulo) => Task.FromResult(false);

    public void AoMudarACapa(LivroId id) => CapasMudadas.Add(id);
}
