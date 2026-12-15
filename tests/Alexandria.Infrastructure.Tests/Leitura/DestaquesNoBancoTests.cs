using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Leitura;

/// <summary>
/// Destaques (E4-2) no SQLite real, com o esquema real, numa raiz temporaria: um destaque por pagina, repeticao e sobreposicao, validacao,
/// limite, ordem, exclusao, atomicidade, cascata na remocao do livro e persistencia entre conexoes.
/// </summary>
public sealed class DestaquesNoBancoTests : IDisposable
{
    private readonly AmbienteDeImportacao _amb = new();
    private readonly RelogioFixo _relogio = new();

    public void Dispose() => _amb.Dispose();

    private ConsultasDeDestaques Consultas => new(_amb.Fabrica);

    private CriarDestaque Criar() => new(_amb.Escrita, _relogio, NullLogger<CriarDestaque>.Instance);

    private ExcluirDestaque Excluir() => new(_amb.Escrita, NullLogger<ExcluirDestaque>.Instance);

    private ListarDestaquesDoLivro Listar() => new(_amb.Consultas, Consultas, NullLogger<ListarDestaquesDoLivro>.Instance);

    private int Linhas(Livro livro) => _amb.Linhas("highlight", livro);

    private static RetanguloNormalizado R(double x0, double y0, double x1, double y1) => new(x0, y0, x1, y1);

    private static TrechoParaDestacar T(int pagina, params RetanguloNormalizado[] rects) =>
        new(new NumeroPagina(pagina), rects.Length == 0 ? [R(0.1, 0.2, 0.5, 0.25)] : rects, "Trecho da p. " + pagina);

    private async Task<Resultado<ResultadoDoDestaque>> Destacar(Livro livro, params TrechoParaDestacar[] trechos) =>
        await Criar().ExecutarAsync(livro.Id, trechos, CancellationToken.None);

    [Fact]
    public async Task Destacar_grava_uma_linha_com_uuid_v7_cor_gold_hash_do_livro_e_rects_em_json()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");

        var r = await Destacar(livro, T(7, R(0.1, 0.2, 0.5, 0.25), R(0.1, 0.26, 0.4, 0.31)));

        var criado = Assert.Single(r.Valor.Criados);
        Assert.Equal(0, r.Valor.Repetidos);
        Assert.Equal(1, r.Valor.TotalNoLivro);
        using var c = _amb.AbrirBanco();
        Assert.Equal(1, Linhas(livro));
        Assert.Equal(criado.Id.ToString("D"), c.Escalar<string>("SELECT id FROM highlight"));
        Assert.True(IdentificadoresV7.EhVersao7(criado.Id));
        Assert.Equal("[[0.1,0.2,0.5,0.25],[0.1,0.26,0.4,0.31]]", c.Escalar<string>("SELECT rects FROM highlight"));
        Assert.Equal("gold", c.Escalar<string>("SELECT color FROM highlight"));
        Assert.Equal(1, c.Escalar<int>("SELECT geom_version FROM highlight"));
        Assert.Equal(livro.Hash.Hex, c.Escalar<string>("SELECT anchor_file_hash FROM highlight"));
        Assert.Equal("Trecho da p. 7", c.Escalar<string>("SELECT quote FROM highlight"));
        Assert.Equal("2026-12-12T15:12:00.000Z", c.Escalar<string>("SELECT created_at FROM highlight"));
        Assert.Equal(7, c.Escalar<int>("SELECT page FROM highlight"));
    }

    [Fact]
    public async Task O_destaque_devolvido_e_igual_ao_lido_depois_inclusive_retangulos_e_instante_com_fracao_de_milissegundo()
    {
        var livro = await _amb.SemearLivroAsync("Fracao");
        _relogio.Definir(new DateTimeOffset(2026, 12, 12, 15, 12, 0, 123, TimeSpan.Zero).AddTicks(4567));

        var criado = (await Destacar(livro, T(3, R(0.123456789012, 0.2, 0.5, 0.25)))).Valor.Criados.Single();

        var lido = (await Consultas.ListarAsync(livro.Id, CancellationToken.None)).Single();
        Assert.Equal(criado.Id, lido.Id);
        Assert.Equal(criado.CriadoEm, lido.CriadoEm);
        Assert.Equal(criado.Retangulos, lido.Retangulos);
        Assert.Equal(criado.Citacao, lido.Citacao);
        Assert.Equal(0.123456789012, lido.Retangulos[0].X0);
    }

    [Fact]
    public async Task Selecao_de_duas_paginas_grava_um_destaque_por_pagina_na_mesma_transacao()
    {
        var livro = await _amb.SemearLivroAsync("Duas");

        var r = await Destacar(livro, T(10), T(11));

        Assert.Equal([10, 11], r.Valor.Criados.Select(d => d.Pagina.Valor));
        Assert.Equal(2, Linhas(livro));
        Assert.Equal(2, r.Valor.TotalNoLivro);
    }

    [Fact]
    public async Task Destacar_o_mesmo_trecho_duas_vezes_nao_duplica_e_a_segunda_chamada_e_sucesso_sem_criados()
    {
        var livro = await _amb.SemearLivroAsync("Idempotente");
        await Destacar(livro, T(4));

        var de_novo = await Destacar(livro, T(4));

        Assert.True(de_novo.Sucesso);
        Assert.Empty(de_novo.Valor.Criados);
        Assert.Equal(1, de_novo.Valor.Repetidos);
        Assert.Equal(1, de_novo.Valor.TotalNoLivro);
        Assert.Equal(1, Linhas(livro));
    }

    [Fact]
    public async Task Um_pedaco_de_um_trecho_ja_destacado_tambem_e_repeticao_mas_um_trecho_maior_ou_vizinho_nao()
    {
        var livro = await _amb.SemearLivroAsync("Sobreposicao");
        await Destacar(livro, T(4, R(0.1, 0.2, 0.9, 0.25)));

        var pedaco = await Destacar(livro, T(4, R(0.2, 0.2, 0.5, 0.25)));
        var maior = await Destacar(livro, T(4, R(0.1, 0.2, 0.9, 0.4)));
        var vizinho = await Destacar(livro, T(4, R(0.1, 0.5, 0.9, 0.55)));
        var outraPagina = await Destacar(livro, T(5, R(0.1, 0.2, 0.9, 0.25)));

        Assert.Equal(1, pedaco.Valor.Repetidos);
        Assert.Single(maior.Valor.Criados);        // a area nova (y 0,25..0,4) nao estava coberta: coexiste com o primeiro
        Assert.Single(vizinho.Valor.Criados);
        Assert.Single(outraPagina.Valor.Criados);  // repeticao so conta na mesma pagina
        Assert.Equal(4, Linhas(livro));
    }

    [Fact]
    public async Task Selecao_de_duas_paginas_com_uma_ja_destacada_grava_so_a_outra()
    {
        var livro = await _amb.SemearLivroAsync("Metade");
        await Destacar(livro, T(10));

        var r = await Destacar(livro, T(10), T(11));

        Assert.Equal([11], r.Valor.Criados.Select(d => d.Pagina.Valor));
        Assert.Equal(1, r.Valor.Repetidos);
        Assert.Equal(2, Linhas(livro));
    }

    [Fact]
    public async Task Lista_vem_em_ordem_estavel_pagina_instante_id_qualquer_que_seja_a_ordem_de_criacao()
    {
        var livro = await _amb.SemearLivroAsync("Ordem");
        foreach (var p in new[] { 90, 2, 90, 45 })
        {
            await Destacar(livro, T(p, R(0.1 + (p * 0.001), 0.1, 0.3 + (p * 0.001), 0.15)));
            _relogio.Avancar(TimeSpan.FromSeconds(1));
        }

        var primeira = await Consultas.ListarAsync(livro.Id, CancellationToken.None);
        var segunda = (await Listar().ExecutarAsync(livro.Id, CancellationToken.None)).Valor.Itens;

        Assert.Equal([2, 45, 90], primeira.Select(d => d.Pagina.Valor)); // as duas de p. 90 tem o mesmo retangulo: a segunda era repeticao
        Assert.Equal(primeira.Select(d => d.Id), segunda.Select(d => d.Id));
    }

    [Fact]
    public async Task Duas_na_mesma_pagina_ficam_na_ordem_de_criacao()
    {
        var livro = await _amb.SemearLivroAsync("Mesma pagina");
        var a = (await Destacar(livro, T(8, R(0.1, 0.1, 0.4, 0.15)))).Valor.Criados.Single();
        _relogio.Avancar(TimeSpan.FromSeconds(1));
        var b = (await Destacar(livro, T(8, R(0.1, 0.5, 0.4, 0.55)))).Valor.Criados.Single();

        var lista = await Consultas.ListarAsync(livro.Id, CancellationToken.None);

        Assert.Equal([a.Id, b.Id], lista.Select(d => d.Id));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task Pagina_fora_do_livro_e_recusada_e_nada_e_gravado_nem_da_pagina_valida(int invalida)
    {
        var livro = await _amb.SemearLivroAsync("Paginas");
        var trechos = invalida == 0 ? new[] { new TrechoParaDestacar(new NumeroPagina(1), [R(0.1, 0.1, 0.2, 0.2)], "x") } : [T(100), T(invalida)];

        var r = invalida == 0
            ? await Criar().ExecutarAsync(livro.Id, [new TrechoParaDestacar(default, [R(0.1, 0.1, 0.2, 0.2)], "x")], CancellationToken.None)
            : await Destacar(livro, trechos);

        Assert.True(r.Falhou);
        Assert.Equal(0, Linhas(livro));
        Assert.Contains(r.Erro.Codigo, new[] { CodigosDeErro.Destaques.PaginaInvalida, CodigosDeErro.Destaques.SelecaoInvalida });
    }

    [Fact]
    public async Task Selecao_invalida_nao_grava_nada()
    {
        var livro = await _amb.SemearLivroAsync("Invalida");
        var muitosRetangulos = Enumerable.Range(0, 501).Select(i => R(0.1, 0.001 * i, 0.2, (0.001 * i) + 0.0005)).ToArray();
        TrechoParaDestacar Um(IReadOnlyList<RetanguloNormalizado> rects, string citacao) => new(new NumeroPagina(1), rects, citacao);
        TrechoParaDestacar[][] casos =
        [
            [],
            [T(1), T(2), T(3)],
            [T(1), T(3)],
            [T(2), T(1)],
            [T(2), T(2)],
            [Um([], "x")],
            [Um(muitosRetangulos, "x")],
            [Um([R(0.1, 0.1, 0.2, 0.2)], "  ")],
            [Um([R(0.1, 0.1, 0.2, 0.2)], new string('a', 20_001))],
            [Um([R(0.1, 0.1, 0.2, 0.2)], "com\nquebra")],
        ];

        foreach (var caso in casos)
        {
            var r = await Criar().ExecutarAsync(livro.Id, caso, CancellationToken.None);
            Assert.True(r.Falhou);
            Assert.Equal(CodigosDeErro.Destaques.SelecaoInvalida, r.Erro.Codigo);
        }

        Assert.Equal(0, Linhas(livro));
        var nulo = await Criar().ExecutarAsync(livro.Id, null!, CancellationToken.None);
        Assert.Equal(CodigosDeErro.Destaques.SelecaoInvalida, nulo.Erro.Codigo);
    }

    [Fact]
    public async Task Citacao_no_limite_de_20_mil_caracteres_e_500_retangulos_sao_aceitos()
    {
        var livro = await _amb.SemearLivroAsync("Limites");
        var rects = Enumerable.Range(0, 500).Select(i => R(0.1, 0.001 * i, 0.2, (0.001 * i) + 0.0005)).ToArray();

        var r = await Criar().ExecutarAsync(livro.Id, [new TrechoParaDestacar(new NumeroPagina(2), rects, new string('a', 20_000))], CancellationToken.None);

        Assert.True(r.Sucesso);
        var lido = (await Consultas.ListarAsync(livro.Id, CancellationToken.None)).Single();
        Assert.Equal(500, lido.Retangulos.Count);
        Assert.Equal(20_000, lido.Citacao.Length);
    }

    [Fact]
    public async Task Livro_inexistente_devolve_livro_nao_encontrado()
    {
        var r = await Criar().ExecutarAsync(LivroId.Novo(), [T(1)], CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, (await Listar().ExecutarAsync(LivroId.Novo(), CancellationToken.None)).Erro.Codigo);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, (await Excluir().ExecutarAsync(LivroId.Novo(), Guid.NewGuid(), CancellationToken.None)).Erro.Codigo);
    }

    [Fact]
    public async Task Limite_de_2000_destaques_por_livro_recusa_o_seguinte_e_nada_e_gravado()
    {
        var livro = await _amb.SemearLivroAsync("Cheio");
        using (var c = _amb.AbrirBanco())
        {
            using var t = c.BeginTransaction();
            for (var i = 0; i < LimitesDeDestaque.PorLivro; i++)
            {
                Semente.Destaque(c, livro.Id.ToString(), pagina: 1 + (i % 100));
            }

            t.Commit();
        }

        var r = await Destacar(livro, T(50, R(0.7, 0.7, 0.8, 0.8)));

        Assert.Equal(CodigosDeErro.Destaques.LimiteDoLivro, r.Erro.Codigo);
        Assert.Equal(LimitesDeDestaque.PorLivro, Linhas(livro));
        // Repeticao nao conta como novo: com o livro cheio, destacar o que ja existe continua sendo sucesso.
        var repetido = await Destacar(livro, T(1, R(0.1, 0.1, 0.5, 0.2)));
        Assert.True(repetido.Sucesso);
        Assert.Equal(1, repetido.Valor.Repetidos);
    }

    [Fact]
    public async Task Falha_do_banco_na_segunda_pagina_desfaz_a_primeira_e_vira_falha_ao_gravar()
    {
        var livro = await _amb.SemearLivroAsync("Atomico");
        using (var c = _amb.AbrirBanco())
        {
            c.Executar("CREATE TRIGGER barra_pagina_11 BEFORE INSERT ON highlight WHEN NEW.page = 11 BEGIN SELECT RAISE(ABORT, 'falha de teste'); END");
        }

        var r = await Destacar(livro, T(10), T(11));

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
        Assert.Equal(0, Linhas(livro));
        // O banco continua usavel: uma selecao que nao passa pelo gatilho grava.
        Assert.True((await Destacar(livro, T(10))).Sucesso);
    }

    [Fact]
    public async Task Excluir_remove_so_aquele_destaque_e_e_idempotente_e_devolve_a_lista_nova()
    {
        var livro = await _amb.SemearLivroAsync("Excluir");
        var a = (await Destacar(livro, T(3))).Valor.Criados.Single();
        var b = (await Destacar(livro, T(4))).Valor.Criados.Single();

        var r = await Excluir().ExecutarAsync(livro.Id, a.Id, CancellationToken.None);
        var denovo = await Excluir().ExecutarAsync(livro.Id, a.Id, CancellationToken.None);
        var inexistente = await Excluir().ExecutarAsync(livro.Id, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal([b.Id], r.Valor.Itens.Select(d => d.Id));
        Assert.True(denovo.Sucesso);
        Assert.True(inexistente.Sucesso);
        Assert.Equal(1, Linhas(livro));
    }

    [Fact]
    public async Task Excluir_com_id_de_outro_livro_nao_apaga_nada()
    {
        var um = await _amb.SemearLivroAsync("Um");
        var outro = await _amb.SemearLivroAsync("Outro");
        var doOutro = (await Destacar(outro, T(3))).Valor.Criados.Single();

        var r = await Excluir().ExecutarAsync(um.Id, doOutro.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(1, Linhas(outro));
    }

    [Fact]
    public async Task Excluir_o_destaque_com_nota_nao_apaga_a_nota_ela_vira_nota_de_pagina()
    {
        var livro = await _amb.SemearLivroAsync("Nota");
        var destaque = (await Destacar(livro, T(10))).Valor.Criados.Single();
        using (var c = _amb.AbrirBanco())
        {
            Semente.Nota(c, livro.Id.ToString(), pagina: 10, destaqueId: destaque.Id.ToString("D"));
        }

        await Excluir().ExecutarAsync(livro.Id, destaque.Id, CancellationToken.None);

        using var c2 = _amb.AbrirBanco();
        Assert.Equal(1, c2.Escalar<int>("SELECT count(*) FROM note"));
        Assert.Equal(0, c2.Escalar<int>("SELECT count(*) FROM note WHERE highlight_id IS NOT NULL"));
    }

    [Fact]
    public async Task Remover_o_livro_apaga_os_destaques_dele_e_so_deles()
    {
        var alvo = await _amb.SemearLivroAsync("Alvo");
        var fica = await _amb.SemearLivroAsync("Fica");
        await Destacar(alvo, T(1), T(2));
        await Destacar(alvo, T(30));
        await Destacar(fica, T(7));

        var removido = await _amb.Remover().ExecutarAsync(alvo.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        Assert.True(removido.Sucesso);
        Assert.Equal(3, removido.Valor.Contagem.Destaques);
        Assert.Equal(0, Linhas(alvo));
        Assert.Equal(1, Linhas(fica));
        using var c = _amb.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM highlight WHERE book_id NOT IN (SELECT id FROM book)"));
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
    }

    [Fact]
    public async Task Linha_ruim_no_banco_e_ignorada_na_lista_e_as_boas_continuam()
    {
        var livro = await _amb.SemearLivroAsync("Ruim");
        var bom = (await Destacar(livro, T(3))).Valor.Criados.Single();
        using (var c = _amb.AbrirBanco())
        {
            Semente.Destaque(c, livro.Id.ToString(), pagina: 4, rects: "[[0.5,0.5,0.1,0.1]]"); // x0 > x1: o dominio nao aceita
        }

        var lista = (await Listar().ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.Equal([bom.Id], lista.Itens.Select(d => d.Id));
    }

    [Fact]
    public async Task Os_destaques_persistem_entre_conexoes_e_a_contagem_do_painel_os_enxerga()
    {
        var livro = await _amb.SemearLivroAsync("Persiste");
        await Destacar(livro, T(3), T(4));

        var marcas = await new ConsultasDeMarcadores(_amb.Fabrica).ContarAsync(livro.Id, CancellationToken.None);
        var outraLeitura = await new ConsultasDeDestaques(_amb.Fabrica).ListarAsync(livro.Id, CancellationToken.None);

        Assert.Equal(2, marcas.Destaques);
        Assert.Equal(2, outraLeitura.Count);
    }

    [Fact]
    public async Task Duas_gravacoes_simultaneas_do_mesmo_trecho_nao_duplicam()
    {
        var livro = await _amb.SemearLivroAsync("Corrida");

        var resultados = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Destacar(livro, T(9))));

        Assert.All(resultados, r => Assert.True(r.Sucesso));
        Assert.Equal(1, resultados.Sum(r => r.Valor.Criados.Count));
        Assert.Equal(1, Linhas(livro));
    }

    private sealed class RelogioFixo : TimeProvider
    {
        private DateTimeOffset _agora = new(2026, 12, 12, 15, 12, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _agora;

        public void Avancar(TimeSpan tempo) => _agora += tempo;

        public void Definir(DateTimeOffset instante) => _agora = instante;
    }
}
