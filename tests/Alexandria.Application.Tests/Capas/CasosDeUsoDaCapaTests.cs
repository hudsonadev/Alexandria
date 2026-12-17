using Alexandria.Application.Capas;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Capas;

/// <summary>Obter e definir a escolha da capa (DEC-055) sobre o banco falso transacional: limites da pagina, pagina 1 = primeira, escolha mantida.</summary>
public class CasosDeUsoDaCapaTests
{
    private readonly BancoFalso _banco = new(new Trilha());
    private readonly DefinirCapaDoLivro _definir;
    private readonly ObterCapaDoLivro _obter;

    public CasosDeUsoDaCapaTests()
    {
        _definir = new DefinirCapaDoLivro(_banco, new LogEmLista<DefinirCapaDoLivro>());
        _obter = new ObterCapaDoLivro(_banco, new LogEmLista<ObterCapaDoLivro>());
    }

    private Livro Semear(int paginas = 100, EscolhaDaCapa capa = default)
    {
        var id = LivroId.Novo(DateTimeOffset.UnixEpoch);
        var livro = new Livro(
            id, "Titulo", null, null, null, null, FonteDosMetadados.Pdf, $"livros/{id}/a.pdf", "a.pdf", 10,
            new HashSha256(new string('a', 64)), paginas, SituacaoTexto.Ok, 1, DateTimeOffset.UnixEpoch, null, capa);
        _banco.Livros.Add(livro);
        return livro;
    }

    private Livro Atual(Livro livro) => _banco.Livros.Single(l => l.Id == livro.Id);

    [Fact]
    public async Task Livro_sem_escolha_le_como_pagina_1()
    {
        var livro = Semear();

        var r = await _obter.ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(EscolhaDaCapa.Primeira, r.Valor.Escolha);
        Assert.Equal(1, r.Valor.PaginaDaCapa);
        Assert.False(r.Valor.PaginaEscolhidaAusente);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(57)]
    [InlineData(100)] // a ultima pagina: limite de cima, aceito
    public async Task Pagina_dentro_do_livro_e_gravada_como_pagina(int pagina)
    {
        var livro = Semear(100);

        var r = await _definir.EscolherPaginaAsync(livro.Id, pagina, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal(EscolhaDaCapa.DaPagina(pagina), r.Valor.Escolha);
        Assert.Equal(EscolhaDaCapa.DaPagina(pagina), Atual(livro).Capa);
        Assert.Equal(pagina, r.Valor.PaginaDaCapa);
    }

    [Theory]
    [InlineData(101)] // uma alem do total: limite de cima, recusado
    [InlineData(5000)]
    [InlineData(0)] // limite de baixo, recusado
    [InlineData(-3)]
    [InlineData(int.MinValue)]
    public async Task Pagina_fora_do_livro_e_recusada_e_a_escolha_anterior_fica(int pagina)
    {
        var livro = Semear(100, EscolhaDaCapa.DaPagina(7));

        var r = await _definir.EscolherPaginaAsync(livro.Id, pagina, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Capa.PaginaForaDoLivro, r.Erro.Codigo);
        Assert.Equal(EscolhaDaCapa.DaPagina(7), Atual(livro).Capa);
    }

    [Fact]
    public async Task Pagina_1_e_guardada_como_primeira_um_estado_so()
    {
        var livro = Semear(100, EscolhaDaCapa.DaPagina(7));

        var r = await _definir.EscolherPaginaAsync(livro.Id, 1, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(EscolhaDaCapa.Primeira, r.Valor.Escolha);
        Assert.Equal(ModoDaCapa.Primeira, Atual(livro).Capa.Modo);
        Assert.Null(Atual(livro).Capa.Pagina);
    }

    [Fact]
    public async Task Primeira_e_desenhada_zeram_a_pagina()
    {
        var livro = Semear(100, EscolhaDaCapa.DaPagina(30));

        var desenhada = await _definir.ExecutarAsync(livro.Id, EscolhaDaCapa.Desenhada, CancellationToken.None);
        Assert.True(desenhada.Sucesso);
        Assert.Equal(ModoDaCapa.Desenhada, Atual(livro).Capa.Modo);
        Assert.Null(Atual(livro).Capa.Pagina);
        Assert.Null(desenhada.Valor.PaginaDaCapa);

        await _definir.EscolherPaginaAsync(livro.Id, 40, CancellationToken.None);
        var primeira = await _definir.ExecutarAsync(livro.Id, EscolhaDaCapa.Primeira, CancellationToken.None);
        Assert.True(primeira.Sucesso);
        Assert.Equal(EscolhaDaCapa.Primeira, Atual(livro).Capa);
    }

    [Fact]
    public async Task Pagina_escolhida_substitui_a_desenhada()
    {
        var livro = Semear(100, EscolhaDaCapa.Desenhada);

        var r = await _definir.EscolherPaginaAsync(livro.Id, 12, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(EscolhaDaCapa.DaPagina(12), Atual(livro).Capa);
    }

    [Fact]
    public async Task Livro_inexistente_nas_duas_operacoes()
    {
        var fantasma = LivroId.Novo(DateTimeOffset.UnixEpoch);

        var lido = await _obter.ExecutarAsync(fantasma, CancellationToken.None);
        var escolhido = await _definir.EscolherPaginaAsync(fantasma, 3, CancellationToken.None);
        var modo = await _definir.ExecutarAsync(fantasma, EscolhaDaCapa.Desenhada, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, lido.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, escolhido.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, modo.Erro.Codigo);
    }

    [Fact]
    public async Task Escolha_maior_que_o_total_atual_le_pagina_1_sem_apagar_o_valor()
    {
        // O PDF foi trocado por um mais curto (50 paginas): a escolha 80 fica guardada, e a leitura mostra a pagina 1.
        var livro = Semear(50, EscolhaDaCapa.DaPagina(80));

        var r = await _obter.ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(EscolhaDaCapa.DaPagina(80), r.Valor.Escolha);
        Assert.Equal(1, r.Valor.PaginaDaCapa);
        Assert.True(r.Valor.PaginaEscolhidaAusente);
        Assert.Equal(EscolhaDaCapa.DaPagina(80), Atual(livro).Capa);
    }

    [Fact]
    public async Task Escolha_na_ultima_pagina_existente_nao_e_ausente()
    {
        var livro = Semear(50, EscolhaDaCapa.DaPagina(50));

        var r = await _obter.ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.Equal(50, r.Valor.PaginaDaCapa);
        Assert.False(r.Valor.PaginaEscolhidaAusente);
    }

    [Fact]
    public async Task Editar_titulo_e_autor_mantem_a_escolha_da_capa()
    {
        var livro = Semear(100, EscolhaDaCapa.DaPagina(9));
        var editar = new EditarMetadados(_banco, new LogEmLista<EditarMetadados>());

        var r = await editar.ExecutarAsync(livro.Id, new MetadadosEditaveis("Novo titulo", "Autor"), CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(EscolhaDaCapa.DaPagina(9), r.Valor.Capa);
    }

    [Fact]
    public async Task Escolha_nao_gravada_some_no_descarte_da_transacao()
    {
        var livro = Semear(100);
        await using (var trabalho = await _banco.CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.DefinirCapaAsync(livro.Id, EscolhaDaCapa.Desenhada, CancellationToken.None);
        }

        Assert.Equal(EscolhaDaCapa.Primeira, Atual(livro).Capa);
    }

    [Fact]
    public void Construtores_recusam_nulo()
    {
        Assert.Throws<ArgumentNullException>(() => new DefinirCapaDoLivro(null!, new LogEmLista<DefinirCapaDoLivro>()));
        Assert.Throws<ArgumentNullException>(() => new DefinirCapaDoLivro(_banco, null!));
        Assert.Throws<ArgumentNullException>(() => new ObterCapaDoLivro(null!, new LogEmLista<ObterCapaDoLivro>()));
    }
}
