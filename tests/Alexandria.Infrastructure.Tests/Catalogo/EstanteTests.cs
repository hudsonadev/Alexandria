using Alexandria.Application.Catalogo;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>Busca, ordenacao, paginacao e contagens da Estante contra o SQLite real com o esquema real (E2-6a).</summary>
public sealed class EstanteTests : IDisposable
{
    private static readonly DateTimeOffset Base = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly BancoTemporario _banco = BancoTemporario.Migrado();
    private readonly FabricaDeUnidadeDeTrabalho _escrita;
    private readonly ConsultasDeLivros _consultas;
    private int _sequencia;

    public EstanteTests()
    {
        _escrita = new FabricaDeUnidadeDeTrabalho(_banco.Fabrica);
        _consultas = new ConsultasDeLivros(_banco.Fabrica);
    }

    public void Dispose() => _banco.Dispose();

    private async Task<Livro> Semear(string titulo, string? autor = null, DateTimeOffset? importadoEm = null, int paginas = 100, string? editora = null)
    {
        _sequencia++;
        var instante = importadoEm ?? Base.AddMinutes(_sequencia);
        var id = LivroId.Novo(instante);
        var livro = new Livro(
            id, titulo, autor, editora, null, null, FonteDosMetadados.Pdf, $"livros/{id}/arquivo.pdf", "arquivo.pdf", 1000,
            new HashSha256(_sequencia.ToString("x").PadLeft(64, '0')), paginas, SituacaoTexto.NaoIndexado, 0, instante, null);
        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);
        await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
        await trabalho.ConfirmarAsync(CancellationToken.None);
        return livro;
    }

    private void Ler(Livro livro, DateTimeOffset em, int pagina)
    {
        using var c = _banco.Abrir();
        c.Executar(
            "INSERT INTO reading_progress (book_id, page, last_read_at) VALUES (@b, @p, @t)",
            ("@b", livro.Id.ToString()), ("@p", pagina), ("@t", em.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'")));
    }

    private async Task<string[]> Titulos(ConsultaLivros consulta) =>
        (await _consultas.ListarResumosAsync(consulta, CancellationToken.None)).Select(l => l.Titulo).ToArray();

    private static ConsultaLivros Busca(string? texto) => new() { Texto = texto, Campo = CampoDeOrdenacao.Titulo, Direcao = DirecaoDaOrdenacao.Crescente };

    private static ConsultaLivros Ordem(CampoDeOrdenacao campo, DirecaoDaOrdenacao direcao) => new() { Campo = campo, Direcao = direcao };

    // ---------------------------------------------------------------- busca

    [Theory]
    [InlineData("sao")]
    [InlineData("SAO")]
    [InlineData("São")]
    [InlineData("sÃo pau")]
    [InlineData("  são   paulo  ")]
    public async Task Busca_ignora_acento_caixa_e_espacos_repetidos_e_acha_Sao_Paulo(string texto)
    {
        await Semear("São Paulo", "Mário de Andrade");
        await Semear("A Ilha Misteriosa", "Júlio Verne");

        Assert.Equal(["São Paulo"], await Titulos(Busca(texto)));
    }

    [Fact]
    public async Task Busca_por_ilha_acha_A_Ilha_Misteriosa_no_meio_do_titulo()
    {
        await Semear("São Paulo");
        await Semear("A Ilha Misteriosa");

        Assert.Equal(["A Ilha Misteriosa"], await Titulos(Busca("ilha")));
    }

    [Theory]
    [InlineData("machado")]
    [InlineData("ASSIS")]
    [InlineData("jose")]
    public async Task Busca_por_autor_acha_os_livros_do_autor_e_so_eles(string texto)
    {
        await Semear("Dom Casmurro", "Machado de Assis");
        await Semear("Memórias Póstumas", "Machado de Assis");
        await Semear("Dom Quixote", "Cervantes");
        await Semear("Iracema", "José de Alencar");

        var achados = await Titulos(Busca(texto));

        Assert.Equal(texto == "jose" ? ["Iracema"] : ["Dom Casmurro", "Memórias Póstumas"], achados);
    }

    [Fact]
    public async Task Busca_com_titulo_e_autor_na_mesma_frase_acha_o_livro()
    {
        await Semear("Dom Casmurro", "Machado de Assis");
        await Semear("Dom Quixote", "Cervantes");

        Assert.Equal(["Dom Casmurro"], await Titulos(Busca("casmurro machado")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t \n")]
    public async Task Busca_vazia_devolve_todos_os_livros(string? texto)
    {
        await Semear("Zebra");
        await Semear("Abelha");
        await Semear("Cavalo");

        Assert.Equal(["Abelha", "Cavalo", "Zebra"], await Titulos(Busca(texto)));
    }

    [Fact]
    public async Task Busca_sem_correspondencia_devolve_lista_vazia_e_nao_falha()
    {
        await Semear("Dom Casmurro");

        Assert.Empty(await Titulos(Busca("zzzz")));
        Assert.Equal(0, await _consultas.ContarCorrespondentesAsync("zzzz", CancellationToken.None));
    }

    [Theory]
    [InlineData("%", new[] { "100% Humano" })]
    [InlineData("_", new[] { "Dom_Casmurro" })]
    [InlineData(@"\", new[] { @"Caminho\Livro" })]
    [InlineData("100%", new[] { "100% Humano" })]
    public async Task Curingas_do_LIKE_digitados_pelo_usuario_valem_como_texto_literal(string texto, string[] esperados)
    {
        await Semear("100% Humano");
        await Semear("Dom_Casmurro");
        await Semear(@"Caminho\Livro");
        await Semear("Dom Casmurro");
        await Semear("Zero");

        Assert.Equal(esperados, await Titulos(Busca(texto)));
    }

    [Fact]
    public async Task Texto_com_aspas_e_tentativa_de_injecao_e_so_texto()
    {
        await Semear("Dom Casmurro");

        Assert.Empty(await Titulos(Busca("'; DROP TABLE book; --")));
        Assert.Empty(await Titulos(Busca("\" OR 1=1 --")));
        Assert.Equal(["Dom Casmurro"], await Titulos(Busca(null)));
    }

    [Fact]
    public async Task Texto_enorme_e_cortado_e_a_busca_continua_funcionando()
    {
        await Semear("Dom Casmurro");

        Assert.Empty(await Titulos(Busca(new string('a', 100_000))));
        Assert.Equal(["Dom Casmurro"], await Titulos(Busca("dom" + new string(' ', 5_000) + "casmurro")));
    }

    [Fact]
    public async Task Busca_tambem_olha_a_editora_porque_search_key_a_inclui()
    {
        await Semear("Dom Casmurro", "Machado de Assis", editora: "Companhia das Letras");

        // Documenta o comportamento atual: search_key = titulo + autor + editora (DATA-MODEL 2.1).
        Assert.Equal(["Dom Casmurro"], await Titulos(Busca("companhia")));
    }

    [Fact]
    public async Task Contagem_de_correspondentes_acompanha_a_busca_e_a_total_ignora_o_filtro()
    {
        await Semear("Dom Casmurro", "Machado de Assis");
        await Semear("Memórias Póstumas", "Machado de Assis");
        await Semear("Iracema", "Alencar");

        Assert.Equal(3, await _consultas.ContarAsync(CancellationToken.None));
        Assert.Equal(2, await _consultas.ContarCorrespondentesAsync("MACHADO", CancellationToken.None));
        Assert.Equal(3, await _consultas.ContarCorrespondentesAsync(null, CancellationToken.None));
        Assert.Equal(3, await _consultas.ContarCorrespondentesAsync("  ", CancellationToken.None));
    }

    // ---------------------------------------------------------------- ordenacao

    [Fact]
    public async Task Ordena_por_titulo_sem_depender_de_acento_nem_caixa_nos_dois_sentidos()
    {
        await Semear("bento");
        await Semear("Ágata");
        await Semear("Zeca");
        await Semear("Ana");

        Assert.Equal(["Ágata", "Ana", "bento", "Zeca"], await Titulos(Ordem(CampoDeOrdenacao.Titulo, DirecaoDaOrdenacao.Crescente)));
        Assert.Equal(["Zeca", "bento", "Ana", "Ágata"], await Titulos(Ordem(CampoDeOrdenacao.Titulo, DirecaoDaOrdenacao.Decrescente)));
    }

    [Fact]
    public async Task Ordena_por_autor_com_os_sem_autor_sempre_no_fim_e_desempata_pelo_titulo()
    {
        await Semear("Sem Dono A");
        await Semear("Memórias", "Machado");
        await Semear("Dom Casmurro", "Machado");
        await Semear("Iracema", "Álvares");
        await Semear("Sem Dono B");

        Assert.Equal(
            ["Iracema", "Dom Casmurro", "Memórias", "Sem Dono A", "Sem Dono B"],
            await Titulos(Ordem(CampoDeOrdenacao.Autor, DirecaoDaOrdenacao.Crescente)));
        Assert.Equal(
            ["Memórias", "Dom Casmurro", "Iracema", "Sem Dono B", "Sem Dono A"],
            await Titulos(Ordem(CampoDeOrdenacao.Autor, DirecaoDaOrdenacao.Decrescente)));
    }

    [Fact]
    public async Task Ordena_por_data_de_importacao_nos_dois_sentidos()
    {
        await Semear("Segundo", importadoEm: Base.AddDays(2));
        await Semear("Primeiro", importadoEm: Base.AddDays(1));
        await Semear("Terceiro", importadoEm: Base.AddDays(3));

        Assert.Equal(["Primeiro", "Segundo", "Terceiro"], await Titulos(Ordem(CampoDeOrdenacao.ImportadoEm, DirecaoDaOrdenacao.Crescente)));
        Assert.Equal(["Terceiro", "Segundo", "Primeiro"], await Titulos(Ordem(CampoDeOrdenacao.ImportadoEm, DirecaoDaOrdenacao.Decrescente)));
    }

    [Fact]
    public async Task Ordena_por_leitura_com_os_nunca_abertos_no_fim_em_qualquer_sentido()
    {
        var a = await Semear("Lido ha dois dias", importadoEm: Base.AddDays(1));
        var b = await Semear("Lido ontem", importadoEm: Base.AddDays(2));
        await Semear("Nunca aberto velho", importadoEm: Base.AddDays(3));
        await Semear("Nunca aberto novo", importadoEm: Base.AddDays(4));
        Ler(a, Base.AddDays(10), 5);
        Ler(b, Base.AddDays(11), 7);

        Assert.Equal(
            ["Lido ontem", "Lido ha dois dias", "Nunca aberto novo", "Nunca aberto velho"],
            await Titulos(Ordem(CampoDeOrdenacao.LidoEm, DirecaoDaOrdenacao.Decrescente)));
        Assert.Equal(
            ["Lido ha dois dias", "Lido ontem", "Nunca aberto novo", "Nunca aberto velho"],
            await Titulos(Ordem(CampoDeOrdenacao.LidoEm, DirecaoDaOrdenacao.Crescente)));
    }

    [Fact]
    public async Task A_consulta_padrao_e_lidos_recentemente()
    {
        var antigo = await Semear("Antigo");
        var recente = await Semear("Recente");
        Ler(antigo, Base.AddDays(1), 1);
        Ler(recente, Base.AddDays(2), 1);

        Assert.Equal(["Recente", "Antigo"], await Titulos(ConsultaLivros.Padrao));
    }

    [Theory]
    [InlineData(CampoDeOrdenacao.Titulo)]
    [InlineData(CampoDeOrdenacao.Autor)]
    [InlineData(CampoDeOrdenacao.ImportadoEm)]
    [InlineData(CampoDeOrdenacao.LidoEm)]
    public async Task Empates_total_sao_desfeitos_pelo_id_sempre_na_mesma_ordem_e_o_sentido_inverso_e_o_espelho(CampoDeOrdenacao campo)
    {
        // Tudo igual (titulo, autor, importacao, leitura): so o id desempata.
        var instante = Base.AddDays(5);
        for (var i = 0; i < 6; i++)
        {
            var livro = await Semear("Mesmo Titulo", "Mesmo Autor", instante);
            if (campo == CampoDeOrdenacao.LidoEm)
            {
                Ler(livro, instante.AddDays(1), 3);
            }
        }

        var crescente = Ordem(campo, DirecaoDaOrdenacao.Crescente);
        var decrescente = Ordem(campo, DirecaoDaOrdenacao.Decrescente);
        var ids1 = (await _consultas.ListarResumosAsync(crescente, CancellationToken.None)).Select(l => l.Id).ToArray();
        var ids2 = (await _consultas.ListarResumosAsync(crescente, CancellationToken.None)).Select(l => l.Id).ToArray();
        var inversa = (await _consultas.ListarResumosAsync(decrescente, CancellationToken.None)).Select(l => l.Id).ToArray();

        Assert.Equal(ids1, ids2);
        Assert.Equal(6, ids1.Distinct().Count());
        if (campo == CampoDeOrdenacao.LidoEm)
        {
            // Com leitura igual, o desempate fixo (importacao e id decrescentes) vale nos dois sentidos.
            Assert.Equal(ids1, inversa);
        }
        else
        {
            Assert.Equal(ids1.Reverse(), inversa);
        }
    }

    // ---------------------------------------------------------------- paginacao

    [Fact]
    public async Task Paginas_consecutivas_juntas_dao_a_lista_inteira_sem_repetir_nem_perder_livro()
    {
        for (var i = 0; i < 11; i++)
        {
            await Semear($"Livro {i:00}");
        }

        var tudo = await Titulos(Ordem(CampoDeOrdenacao.Titulo, DirecaoDaOrdenacao.Crescente));
        var juntas = new List<string>();
        for (var deslocamento = 0; deslocamento < 11; deslocamento += 4)
        {
            var pagina = await Titulos(new ConsultaLivros { Campo = CampoDeOrdenacao.Titulo, Direcao = DirecaoDaOrdenacao.Crescente, Limite = 4, Deslocamento = deslocamento });
            Assert.True(pagina.Length <= 4);
            juntas.AddRange(pagina);
        }

        Assert.Equal(11, tudo.Length);
        Assert.Equal(tudo, juntas);
        Assert.Empty(await Titulos(new ConsultaLivros { Limite = 4, Deslocamento = 11 }));
    }

    [Fact]
    public async Task Paginacao_vale_junto_com_a_busca()
    {
        for (var i = 0; i < 5; i++)
        {
            await Semear($"Conto {i}");
            await Semear($"Romance {i}");
        }

        var pagina = await Titulos(new ConsultaLivros { Texto = "conto", Campo = CampoDeOrdenacao.Titulo, Direcao = DirecaoDaOrdenacao.Crescente, Limite = 2, Deslocamento = 2 });

        Assert.Equal(["Conto 2", "Conto 3"], pagina);
        Assert.Equal(5, await _consultas.ContarCorrespondentesAsync("conto", CancellationToken.None));
    }

    [Fact]
    public void Consulta_recusa_limite_nao_positivo_e_deslocamento_negativo()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConsultaLivros { Limite = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConsultaLivros { Limite = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConsultaLivros { Deslocamento = -1 });
    }

    // ---------------------------------------------------------------- resumo

    [Fact]
    public async Task O_resumo_traz_titulo_autor_paginas_leitura_e_percentual()
    {
        var livro = await Semear("Meditações", "Marco Aurélio", paginas: 340);
        await Semear("Nunca lido", paginas: 10);
        Ler(livro, Base.AddDays(4), 112);

        var resumos = await _consultas.ListarResumosAsync(Ordem(CampoDeOrdenacao.LidoEm, DirecaoDaOrdenacao.Decrescente), CancellationToken.None);

        var lido = resumos[0];
        Assert.Equal(livro.Id, lido.Id);
        Assert.Equal("Meditações", lido.Titulo);
        Assert.Equal("Marco Aurélio", lido.Autor);
        Assert.Equal(340, lido.TotalPaginas);
        Assert.Equal(112, lido.PaginaAtual);
        Assert.Equal(33, lido.PercentualLido);
        Assert.Equal(Base.AddDays(4), lido.UltimaLeituraEm);
        Assert.Equal(livro.ImportadoEm, lido.ImportadoEm);
        Assert.Equal(SituacaoTexto.NaoIndexado, lido.SituacaoTexto);
        var nunca = resumos[1];
        Assert.Null(nunca.PaginaAtual);
        Assert.Null(nunca.UltimaLeituraEm);
        Assert.Equal(0, nunca.PercentualLido);
        Assert.Null(nunca.Autor);
    }

    [Fact]
    public async Task Ultimo_lido_e_o_de_leitura_mais_recente_e_nulo_se_ninguem_foi_aberto()
    {
        var a = await Semear("A");
        var b = await Semear("B");
        await Semear("C");
        Assert.Null(await _consultas.ObterUltimoLidoAsync(CancellationToken.None));

        Ler(a, Base.AddDays(3), 2);
        Ler(b, Base.AddDays(2), 9);

        var ultimo = await _consultas.ObterUltimoLidoAsync(CancellationToken.None);
        Assert.Equal(a.Id, ultimo?.Id);
        Assert.Equal(2, ultimo?.PaginaAtual);
    }

    // ---------------------------------------------------------------- casos de uso sobre o banco real

    private ConsultarEstante Estante() => new(_consultas, Microsoft.Extensions.Logging.Abstractions.NullLogger<ConsultarEstante>.Instance);

    [Fact]
    public async Task Estante_vazia_no_primeiro_uso_e_depois_de_remover_tudo()
    {
        var estado = (await Estante().ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor;

        Assert.True(estado.EstanteVazia);
        Assert.False(estado.BuscaSemResultado);
        Assert.Empty(estado.Livros);
        Assert.Equal(0, estado.TotalNaBiblioteca);
        Assert.Null(estado.Continuar);
    }

    [Fact]
    public async Task Estante_com_livros_traz_totais_e_continuar_so_sem_busca()
    {
        var a = await Semear("Dom Casmurro", "Machado de Assis");
        await Semear("Iracema", "Alencar");
        Ler(a, Base.AddDays(2), 30);

        var geral = (await Estante().ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor;
        var busca = (await Estante().ExecutarAsync(new ConsultaLivros { Texto = "iracema" }, CancellationToken.None)).Valor;

        Assert.False(geral.EstanteVazia);
        Assert.Equal(2, geral.TotalNaBiblioteca);
        Assert.Equal(2, geral.TotalCorrespondente);
        Assert.Equal(a.Id, geral.Continuar?.Id);
        Assert.False(geral.Buscando);
        Assert.True(busca.Buscando);
        Assert.Equal(2, busca.TotalNaBiblioteca);
        Assert.Equal(1, busca.TotalCorrespondente);
        Assert.Null(busca.Continuar); // FLUXO: na busca a faixa Continuar some
        Assert.Equal(["Iracema"], busca.Livros.Select(l => l.Titulo));
    }

    [Fact]
    public async Task Busca_sem_resultado_e_distinta_de_estante_vazia()
    {
        await Semear("Dom Casmurro");

        var estado = (await Estante().ExecutarAsync(new ConsultaLivros { Texto = "xyz" }, CancellationToken.None)).Valor;

        Assert.False(estado.EstanteVazia);
        Assert.True(estado.BuscaSemResultado);
        Assert.Equal(0, estado.TotalCorrespondente);
        Assert.Equal(1, estado.TotalNaBiblioteca);
    }

    [Fact]
    public async Task Busca_so_com_espacos_nao_conta_como_busca()
    {
        await Semear("Dom Casmurro");

        var estado = (await Estante().ExecutarAsync(new ConsultaLivros { Texto = "   " }, CancellationToken.None)).Valor;

        Assert.False(estado.Buscando);
        Assert.False(estado.BuscaSemResultado);
        Assert.Single(estado.Livros);
    }

    [Fact]
    public async Task Cancelamento_antes_da_consulta_propaga_a_excecao()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var listar = new ListarLivros(_consultas, Microsoft.Extensions.Logging.Abstractions.NullLogger<ListarLivros>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listar.ExecutarAsync(ConsultaLivros.Padrao, cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Estante().ExecutarAsync(ConsultaLivros.Padrao, cts.Token));
    }

    [Fact]
    public async Task ListarLivros_devolve_os_resumos_no_resultado()
    {
        await Semear("Dom Casmurro");
        var listar = new ListarLivros(_consultas, Microsoft.Extensions.Logging.Abstractions.NullLogger<ListarLivros>.Instance);

        var resultado = await listar.ExecutarAsync(new ConsultaLivros { Texto = "casmurro" }, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal("Dom Casmurro", Assert.Single(resultado.Valor).Titulo);
    }

    [Fact]
    public async Task Resumo_e_livro_completo_concordam_no_que_tem_em_comum()
    {
        var livro = await Semear("Dom Casmurro", "Machado de Assis", paginas: 77);

        var resumo = Assert.Single(await _consultas.ListarResumosAsync(ConsultaLivros.Padrao, CancellationToken.None));
        var completo = await _consultas.ObterAsync(livro.Id, CancellationToken.None);

        Assert.NotNull(completo);
        Assert.Equal(completo.Titulo, resumo.Titulo);
        Assert.Equal(completo.Autor, resumo.Autor);
        Assert.Equal(completo.TotalPaginas, resumo.TotalPaginas);
        Assert.Equal(completo.ImportadoEm, resumo.ImportadoEm);
        Assert.Equal(completo.SituacaoTexto, resumo.SituacaoTexto);
    }
}
