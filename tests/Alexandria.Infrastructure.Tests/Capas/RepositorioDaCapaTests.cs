using Alexandria.Application.Capas;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Extensions.Logging.Abstractions;
using static Alexandria.Infrastructure.Tests.SqlAuxiliar;

namespace Alexandria.Infrastructure.Tests.Capas;

/// <summary>Repositorio, consultas da estante e casos de uso da capa contra o SQLite real (DEC-055).</summary>
public sealed class RepositorioDaCapaTests : IDisposable
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private readonly BancoTemporario _banco = BancoTemporario.Migrado();
    private readonly FabricaDeUnidadeDeTrabalho _escrita;
    private readonly ConsultasDeLivros _consultas;

    public RepositorioDaCapaTests()
    {
        _escrita = new FabricaDeUnidadeDeTrabalho(_banco.Fabrica);
        _consultas = new ConsultasDeLivros(_banco.Fabrica);
    }

    public void Dispose() => _banco.Dispose();

    private static Livro NovoLivro(string titulo = "Livro", char hash = 'a', int paginas = 100, EscolhaDaCapa capa = default)
    {
        var id = LivroId.Novo(Agora);
        return new Livro(
            id, titulo, "Autor", null, null, null, FonteDosMetadados.NomeDoArquivo, $"livros/{id}/a.pdf", "a.pdf", 1234,
            new HashSha256(new string(hash, 64)), paginas, SituacaoTexto.NaoIndexado, 0, Agora, null, capa);
    }

    private async Task Gravar(params Livro[] livros)
    {
        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);
        foreach (var livro in livros)
        {
            await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
        }

        await trabalho.ConfirmarAsync(CancellationToken.None);
    }

    private async Task<bool> Definir(LivroId id, EscolhaDaCapa capa)
    {
        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);
        var achou = await trabalho.Livros.DefinirCapaAsync(id, capa, CancellationToken.None);
        await trabalho.ConfirmarAsync(CancellationToken.None);
        return achou;
    }

    [Fact]
    public async Task Livro_novo_sem_escolha_grava_e_le_primeira()
    {
        var livro = NovoLivro();

        await Gravar(livro);

        var lido = await _consultas.ObterAsync(livro.Id, CancellationToken.None);
        Assert.Equal(EscolhaDaCapa.Primeira, lido!.Capa);
        using var c = _banco.Abrir();
        Assert.Equal("first", c.Escalar<string>("SELECT cover_mode FROM book"));
    }

    [Theory]
    [InlineData(ModoDaCapa.Primeira, null)]
    [InlineData(ModoDaCapa.Desenhada, null)]
    [InlineData(ModoDaCapa.Pagina, 2)]
    [InlineData(ModoDaCapa.Pagina, 100)]
    public async Task Escolha_gravada_no_livro_volta_igual_por_ObterAsync_Listar_e_Resumos(ModoDaCapa modo, int? pagina)
    {
        var escolha = new EscolhaDaCapa(modo, pagina);
        var livro = NovoLivro(capa: escolha);

        await Gravar(livro);

        Assert.Equal(escolha, (await _consultas.ObterAsync(livro.Id, CancellationToken.None))!.Capa);
        Assert.Equal(escolha, Assert.Single(await _consultas.ListarAsync(CancellationToken.None)).Capa);
        Assert.Equal(escolha, Assert.Single(await _consultas.ListarResumosAsync(ConsultaLivros.Padrao, CancellationToken.None)).Capa);
    }

    [Fact]
    public async Task DefinirCapa_troca_entre_os_tres_modos_e_o_ultimo_vale()
    {
        var livro = NovoLivro();
        await Gravar(livro);

        Assert.True(await Definir(livro.Id, EscolhaDaCapa.DaPagina(40)));
        Assert.Equal(EscolhaDaCapa.DaPagina(40), (await _consultas.ObterAsync(livro.Id, CancellationToken.None))!.Capa);
        Assert.True(await Definir(livro.Id, EscolhaDaCapa.Desenhada));
        Assert.Equal(EscolhaDaCapa.Desenhada, (await _consultas.ObterAsync(livro.Id, CancellationToken.None))!.Capa);
        using (var c = _banco.Abrir())
        {
            Assert.Null(c.Escalar<int?>("SELECT cover_page FROM book")); // sair do modo pagina zera o numero
        }

        Assert.True(await Definir(livro.Id, EscolhaDaCapa.Primeira));
        Assert.Equal(EscolhaDaCapa.Primeira, (await _consultas.ObterAsync(livro.Id, CancellationToken.None))!.Capa);
    }

    [Fact]
    public async Task DefinirCapa_de_livro_inexistente_devolve_falso_e_nao_cria_nada()
    {
        Assert.False(await Definir(LivroId.Novo(Agora), EscolhaDaCapa.Desenhada));

        Assert.Equal(0, await _consultas.ContarAsync(CancellationToken.None));
    }

    [Fact]
    public async Task DefinirCapa_so_afeta_o_livro_pedido()
    {
        var um = NovoLivro("Um", 'a');
        var outro = NovoLivro("Outro", 'b');
        await Gravar(um, outro);

        await Definir(um.Id, EscolhaDaCapa.DaPagina(9));

        Assert.Equal(EscolhaDaCapa.DaPagina(9), (await _consultas.ObterAsync(um.Id, CancellationToken.None))!.Capa);
        Assert.Equal(EscolhaDaCapa.Primeira, (await _consultas.ObterAsync(outro.Id, CancellationToken.None))!.Capa);
    }

    [Fact]
    public async Task Descartar_a_unidade_de_trabalho_nao_grava_a_escolha()
    {
        var livro = NovoLivro();
        await Gravar(livro);

        await using (var trabalho = await _escrita.CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.DefinirCapaAsync(livro.Id, EscolhaDaCapa.Desenhada, CancellationToken.None);
        }

        Assert.Equal(EscolhaDaCapa.Primeira, (await _consultas.ObterAsync(livro.Id, CancellationToken.None))!.Capa);
    }

    [Fact]
    public async Task Metadados_manuais_e_automaticos_nao_apagam_a_escolha()
    {
        var livro = NovoLivro(capa: EscolhaDaCapa.DaPagina(7));
        await Gravar(livro);

        await using (var trabalho = await _escrita.CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.AtualizarMetadadosManuaisAsync(livro.Id, "Titulo novo", "Outro autor", CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }

        Assert.Equal(EscolhaDaCapa.DaPagina(7), (await _consultas.ObterAsync(livro.Id, CancellationToken.None))!.Capa);
    }

    [Fact]
    public async Task Pagina_escolhida_alem_do_total_fica_guardada_e_o_livro_le_pagina_1()
    {
        var livro = NovoLivro(paginas: 100, capa: EscolhaDaCapa.DaPagina(80));
        await Gravar(livro);
        using (var c = _banco.Abrir())
        {
            c.Executar("UPDATE book_file SET page_count = 10 WHERE book_id = @i", ("@i", livro.Id.ToString()));
        }

        var lido = (await _consultas.ObterAsync(livro.Id, CancellationToken.None))!;

        Assert.Equal(EscolhaDaCapa.DaPagina(80), lido.Capa); // nada apagado
        Assert.Equal(10, lido.TotalPaginas);
        Assert.Equal(1, lido.Capa.PaginaDaCapa(lido.TotalPaginas));
        var caso = await new ObterCapaDoLivro(_consultas, NullLogger<ObterCapaDoLivro>.Instance).ExecutarAsync(livro.Id, CancellationToken.None);
        Assert.True(caso.Valor.PaginaEscolhidaAusente);
        Assert.Equal(1, caso.Valor.PaginaDaCapa);
    }

    [Fact]
    public async Task Remover_o_livro_remove_a_escolha_e_o_arquivo_por_cascata()
    {
        var livro = NovoLivro(capa: EscolhaDaCapa.DaPagina(3));
        await Gravar(livro);

        await using (var trabalho = await _escrita.CriarAsync(CancellationToken.None))
        {
            Assert.True(await trabalho.Livros.RemoverAsync(livro.Id, CancellationToken.None));
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }

        Assert.Null(await _consultas.ObterAsync(livro.Id, CancellationToken.None));
        using var c = _banco.Abrir();
        Assert.Equal(0, c.Escalar<long>("SELECT count(*) FROM book"));
    }

    [Fact]
    public async Task Resumos_da_estante_expoem_modo_e_pagina_de_cada_livro_na_ordem_pedida()
    {
        var a = NovoLivro("A", 'a', capa: EscolhaDaCapa.DaPagina(5));
        var b = NovoLivro("B", 'b', capa: EscolhaDaCapa.Desenhada);
        var c3 = NovoLivro("C", 'c');
        await Gravar(a, b, c3);

        var resumos = await _consultas.ListarResumosAsync(
            new ConsultaLivros { Campo = CampoDeOrdenacao.Titulo, Direcao = DirecaoDaOrdenacao.Crescente }, CancellationToken.None);

        Assert.Equal(["A", "B", "C"], resumos.Select(r => r.Titulo));
        Assert.Equal([EscolhaDaCapa.DaPagina(5), EscolhaDaCapa.Desenhada, EscolhaDaCapa.Primeira], resumos.Select(r => r.Capa));
    }

    [Fact]
    public async Task Ultimo_lido_tambem_traz_a_escolha_da_capa()
    {
        var livro = NovoLivro(capa: EscolhaDaCapa.DaPagina(11));
        await Gravar(livro);
        using (var c = _banco.Abrir())
        {
            c.Executar("INSERT INTO reading_progress (book_id, page) VALUES (@b, 4)", ("@b", livro.Id.ToString()));
        }

        var ultimo = await _consultas.ObterUltimoLidoAsync(CancellationToken.None);

        Assert.NotNull(ultimo);
        Assert.Equal(EscolhaDaCapa.DaPagina(11), ultimo.Capa);
    }

    [Fact]
    public async Task Casos_de_uso_reais_aplicam_os_limites_de_pagina_no_banco_de_verdade()
    {
        var livro = NovoLivro(paginas: 50);
        await Gravar(livro);
        var definir = new DefinirCapaDoLivro(_escrita, NullLogger<DefinirCapaDoLivro>.Instance);

        var zero = await definir.EscolherPaginaAsync(livro.Id, 0, CancellationToken.None);
        var alem = await definir.EscolherPaginaAsync(livro.Id, 51, CancellationToken.None);
        var ultima = await definir.EscolherPaginaAsync(livro.Id, 50, CancellationToken.None);
        var primeira = await definir.EscolherPaginaAsync(livro.Id, 1, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Capa.PaginaForaDoLivro, zero.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Capa.PaginaForaDoLivro, alem.Erro.Codigo);
        Assert.True(ultima.Sucesso);
        Assert.Equal(50, ultima.Valor.PaginaDaCapa);
        Assert.True(primeira.Sucesso);
        Assert.Equal(EscolhaDaCapa.Primeira, (await _consultas.ObterAsync(livro.Id, CancellationToken.None))!.Capa);
    }
}
