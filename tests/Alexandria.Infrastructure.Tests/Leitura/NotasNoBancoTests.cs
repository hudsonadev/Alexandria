using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Leitura;

/// <summary>
/// Notas (E4-3) no SQLite real, com o esquema real: criacao ligada, unicidade por destaque, gatilho de livro/pagina, SET NULL ao excluir o
/// destaque, cascata na remocao do livro, concorrencia, updated_at, ordem, limite do corpo e atomicidade destaque+nota.
/// </summary>
public sealed class NotasNoBancoTests : IDisposable
{
    private readonly AmbienteDeImportacao _amb = new();
    private readonly RelogioFixo _relogio = new();

    public void Dispose() => _amb.Dispose();

    private CriarNota Criar() => new(_amb.Escrita, _relogio, NullLogger<CriarNota>.Instance);

    private AtualizarNota Atualizar() => new(_amb.Escrita, _relogio, NullLogger<AtualizarNota>.Instance);

    private ExcluirNota Excluir() => new(_amb.Escrita, NullLogger<ExcluirNota>.Instance);

    private ListarNotasDoLivro Listar() => new(_amb.Consultas, new ConsultasDeNotas(_amb.Fabrica), NullLogger<ListarNotasDoLivro>.Instance);

    private CriarDestaque CriarDest() => new(_amb.Escrita, _relogio, NullLogger<CriarDestaque>.Instance);

    private ExcluirDestaque ExcluirDest() => new(_amb.Escrita, NullLogger<ExcluirDestaque>.Instance);

    private static RetanguloNormalizado R(double x0, double y0, double x1, double y1) => new(x0, y0, x1, y1);

    private static TrechoParaDestacar T(int pagina, params RetanguloNormalizado[] rects) =>
        new(new NumeroPagina(pagina), rects.Length == 0 ? [R(0.1, 0.2, 0.5, 0.25)] : rects, "Trecho da p. " + pagina);

    private int Notas(Livro livro) => _amb.Linhas("note", livro);

    [Fact]
    public async Task Anotar_a_selecao_cria_destaque_e_nota_ligada_na_mesma_transacao_com_corpo_vazio()
    {
        var livro = await _amb.SemearLivroAsync("Anotar");

        var r = await Criar().DeSelecaoAsync(livro.Id, [T(7)], CancellationToken.None);

        Assert.True(r.Sucesso);
        var criado = Assert.Single(r.Valor.DestaquesCriados);
        Assert.True(r.Valor.Nova);
        Assert.Equal(criado.Id, r.Valor.Nota.DestaqueId);
        Assert.Equal(7, r.Valor.Nota.Pagina.Valor);
        Assert.Equal("", r.Valor.Nota.Corpo);
        Assert.Equal("Trecho da p. 7", r.Valor.Nota.CitacaoDoDestaque);
        Assert.Equal(1, r.Valor.TotalDeDestaques);
        Assert.Equal(1, r.Valor.TotalDeNotas);
        using var c = _amb.AbrirBanco();
        Assert.True(IdentificadoresV7.EhVersao7(r.Valor.Nota.Id));
        Assert.Equal(criado.Id.ToString("D"), c.Escalar<string>("SELECT highlight_id FROM note"));
    }

    [Fact]
    public async Task Selecao_de_duas_paginas_cria_dois_destaques_e_uma_nota_na_pagina_da_primeira()
    {
        var livro = await _amb.SemearLivroAsync("Duas");

        var r = await Criar().DeSelecaoAsync(livro.Id, [T(5), T(6)], CancellationToken.None);

        Assert.Equal(2, r.Valor.DestaquesCriados.Count);
        Assert.Equal(5, r.Valor.Nota.Pagina.Valor);
        Assert.Equal(r.Valor.DestaquesCriados.Single(d => d.Pagina.Valor == 5).Id, r.Valor.Nota.DestaqueId);
        Assert.Equal(1, Notas(livro));
        Assert.Equal(2, _amb.Linhas("highlight", livro));
    }

    [Fact]
    public async Task Anotar_trecho_ja_destacado_liga_a_nota_ao_destaque_existente_e_repetir_devolve_a_mesma_nota()
    {
        var livro = await _amb.SemearLivroAsync("Repetido");
        var existente = (await CriarDest().ExecutarAsync(livro.Id, [T(3)], CancellationToken.None)).Valor.Criados.Single();

        var primeira = await Criar().DeSelecaoAsync(livro.Id, [T(3)], CancellationToken.None);
        var segunda = await Criar().DeSelecaoAsync(livro.Id, [T(3)], CancellationToken.None);

        Assert.Empty(primeira.Valor.DestaquesCriados);
        Assert.True(primeira.Valor.Nova);
        Assert.Equal(existente.Id, primeira.Valor.Nota.DestaqueId);
        Assert.False(segunda.Valor.Nova);
        Assert.Equal(primeira.Valor.Nota.Id, segunda.Valor.Nota.Id);
        Assert.Equal(1, Notas(livro));
    }

    [Fact]
    public async Task Nota_de_pagina_nao_precisa_de_destaque_aceita_varias_na_mesma_pagina_e_recusa_pagina_fora_do_livro()
    {
        var livro = await _amb.SemearLivroAsync("Pagina");

        var a = await Criar().DePaginaAsync(livro.Id, new NumeroPagina(9), CancellationToken.None);
        var b = await Criar().DePaginaAsync(livro.Id, new NumeroPagina(9), CancellationToken.None);
        var fora = await Criar().DePaginaAsync(livro.Id, new NumeroPagina(101), CancellationToken.None);

        Assert.Null(a.Valor.Nota.DestaqueId);
        Assert.NotEqual(a.Valor.Nota.Id, b.Valor.Nota.Id);
        Assert.Equal(CodigosDeErro.Notas.PaginaInvalida, fora.Erro.Codigo);
        Assert.Equal(2, Notas(livro));
    }

    [Fact]
    public async Task Nota_para_destaque_e_idempotente_e_destaque_inexistente_ou_de_outro_livro_falha()
    {
        var livro = await _amb.SemearLivroAsync("Do destaque");
        var d = (await CriarDest().ExecutarAsync(livro.Id, [T(4)], CancellationToken.None)).Valor.Criados.Single();

        var a = await Criar().DoDestaqueAsync(livro.Id, d.Id, CancellationToken.None);
        var b = await Criar().DoDestaqueAsync(livro.Id, d.Id, CancellationToken.None);
        var nenhum = await Criar().DoDestaqueAsync(livro.Id, Guid.NewGuid(), CancellationToken.None);

        Assert.True(a.Valor.Nova);
        Assert.False(b.Valor.Nova);
        Assert.Equal(a.Valor.Nota.Nota.Id, b.Valor.Nota.Nota.Id);
        Assert.Equal(CodigosDeErro.Notas.DestaqueNaoEncontrado, nenhum.Erro.Codigo);
        Assert.Equal(1, Notas(livro));
    }

    [Fact]
    public async Task O_banco_recusa_duas_notas_no_mesmo_destaque_e_nota_com_pagina_diferente_da_do_destaque()
    {
        var livro = await _amb.SemearLivroAsync("Regras");
        var d = (await CriarDest().ExecutarAsync(livro.Id, [T(4)], CancellationToken.None)).Valor.Criados.Single();
        (await Criar().DoDestaqueAsync(livro.Id, d.Id, CancellationToken.None)).Valor.ToString();
        using var c = _amb.AbrirBanco();

        var duplicada = Assert.Throws<SqliteException>(() => c.Executar(
            "INSERT INTO note (id, book_id, page, highlight_id, body, created_at, updated_at) VALUES (@i, @b, 4, @h, '', '2026-01-01T00:00:00.000Z', '2026-01-01T00:00:00.000Z')",
            ("@i", Guid.CreateVersion7().ToString("D")), ("@b", livro.Id.ToString()), ("@h", d.Id.ToString("D"))));
        var outraPagina = Assert.Throws<SqliteException>(() => c.Executar(
            "INSERT INTO note (id, book_id, page, highlight_id, body, created_at, updated_at) VALUES (@i, @b, 5, @h, '', '2026-01-01T00:00:00.000Z', '2026-01-01T00:00:00.000Z')",
            ("@i", Guid.CreateVersion7().ToString("D")), ("@b", livro.Id.ToString()), ("@h", d.Id.ToString("D"))));

        Assert.NotNull(duplicada);
        Assert.NotNull(outraPagina);
        Assert.Equal(1, Notas(livro));
    }

    [Fact]
    public async Task Excluir_o_destaque_mantem_a_nota_como_nota_de_pagina_e_excluir_a_nota_mantem_o_destaque()
    {
        var livro = await _amb.SemearLivroAsync("SetNull");
        var a = (await Criar().DeSelecaoAsync(livro.Id, [T(3)], CancellationToken.None)).Valor;
        var b = (await Criar().DeSelecaoAsync(livro.Id, [T(8)], CancellationToken.None)).Valor;

        await ExcluirDest().ExecutarAsync(livro.Id, a.Nota.DestaqueId!.Value, CancellationToken.None);
        var depois = await Listar().ExecutarAsync(livro.Id, CancellationToken.None);
        await Excluir().ExecutarAsync(livro.Id, b.Nota.Id, CancellationToken.None);

        var daA = depois.Valor.Itens.Single(n => n.Id == a.Nota.Id);
        Assert.Null(daA.DestaqueId);
        Assert.Null(daA.CitacaoDoDestaque);
        Assert.Equal(1, Notas(livro));
        Assert.Equal(1, _amb.Linhas("highlight", livro)); // o destaque da nota excluida continua (Q-07)
    }

    [Fact]
    public async Task Remover_o_livro_apaga_as_notas_em_cascata()
    {
        var livro = await _amb.SemearLivroAsync("Cascata");
        await Criar().DePaginaAsync(livro.Id, new NumeroPagina(2), CancellationToken.None);
        await Criar().DeSelecaoAsync(livro.Id, [T(3)], CancellationToken.None);

        var removido = await _amb.Remover().ExecutarAsync(livro.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        Assert.True(removido.Sucesso);
        using var c = _amb.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT COUNT(*) FROM note"));
    }

    [Fact]
    public async Task Atualizar_grava_o_corpo_sem_trim_atualiza_updated_at_e_nao_mexe_em_created_at()
    {
        var livro = await _amb.SemearLivroAsync("Atualizar");
        var nota = (await Criar().DePaginaAsync(livro.Id, new NumeroPagina(2), CancellationToken.None)).Valor.Nota;
        _relogio.Definir(new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero));

        var r = await Atualizar().ExecutarAsync(livro.Id, nota.Id, "  linha 1\nlinha 2  ", CancellationToken.None);

        Assert.Equal("  linha 1\nlinha 2  ", r.Valor.Corpo);
        using var c = _amb.AbrirBanco();
        Assert.Equal("  linha 1\nlinha 2  ", c.Escalar<string>("SELECT body FROM note"));
        Assert.Equal("2026-12-13T08:00:00.000Z", c.Escalar<string>("SELECT updated_at FROM note"));
        Assert.Equal("2026-12-12T15:12:00.000Z", c.Escalar<string>("SELECT created_at FROM note"));
    }

    [Fact]
    public async Task Corpo_no_limite_grava_e_acima_do_limite_ou_com_controle_e_recusado_sem_alterar_o_que_havia()
    {
        var livro = await _amb.SemearLivroAsync("Limite");
        var nota = (await Criar().DePaginaAsync(livro.Id, new NumeroPagina(2), CancellationToken.None)).Valor.Nota;
        var noLimite = new string('x', LimitesDeNota.CaracteresDoCorpo);

        var ok = await Atualizar().ExecutarAsync(livro.Id, nota.Id, noLimite, CancellationToken.None);
        var longo = await Atualizar().ExecutarAsync(livro.Id, nota.Id, noLimite + "y", CancellationToken.None);
        var controle = await Atualizar().ExecutarAsync(livro.Id, nota.Id, "a\u0000b", CancellationToken.None);
        var nulo = await Atualizar().ExecutarAsync(livro.Id, nota.Id, null!, CancellationToken.None);

        Assert.True(ok.Sucesso);
        Assert.Equal(CodigosDeErro.Notas.CorpoLongoDemais, longo.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Notas.CorpoInvalido, controle.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Notas.CorpoInvalido, nulo.Erro.Codigo);
        using var c = _amb.AbrirBanco();
        Assert.Equal(LimitesDeNota.CaracteresDoCorpo, c.Escalar<int>("SELECT length(body) FROM note"));
    }

    [Fact]
    public async Task Atualizar_nota_inexistente_ou_de_outro_livro_falha_e_excluir_e_idempotente()
    {
        var livro = await _amb.SemearLivroAsync("A");
        var outro = await _amb.SemearLivroAsync("B");
        var nota = (await Criar().DePaginaAsync(livro.Id, new NumeroPagina(2), CancellationToken.None)).Valor.Nota;

        var inexistente = await Atualizar().ExecutarAsync(livro.Id, Guid.NewGuid(), "x", CancellationToken.None);
        var deOutro = await Atualizar().ExecutarAsync(outro.Id, nota.Id, "x", CancellationToken.None);
        var excluirDeOutro = await Excluir().ExecutarAsync(outro.Id, nota.Id, CancellationToken.None);
        var primeira = await Excluir().ExecutarAsync(livro.Id, nota.Id, CancellationToken.None);
        var segunda = await Excluir().ExecutarAsync(livro.Id, nota.Id, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Notas.NaoEncontrada, inexistente.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Notas.NaoEncontrada, deOutro.Erro.Codigo);
        Assert.True(excluirDeOutro.Sucesso);
        Assert.Equal(0, primeira.Valor.Contagem);
        Assert.True(segunda.Sucesso);
    }

    [Fact]
    public async Task Listar_devolve_na_ordem_pagina_criacao_id_com_a_citacao_do_destaque()
    {
        var livro = await _amb.SemearLivroAsync("Ordem");
        _relogio.Definir(new DateTimeOffset(2026, 12, 12, 10, 0, 2, TimeSpan.Zero));
        var p9 = (await Criar().DePaginaAsync(livro.Id, new NumeroPagina(9), CancellationToken.None)).Valor.Nota.Id;
        _relogio.Definir(new DateTimeOffset(2026, 12, 12, 10, 0, 3, TimeSpan.Zero));
        var p2b = (await Criar().DePaginaAsync(livro.Id, new NumeroPagina(2), CancellationToken.None)).Valor.Nota.Id;
        _relogio.Definir(new DateTimeOffset(2026, 12, 12, 10, 0, 1, TimeSpan.Zero));
        var p2a = (await Criar().DeSelecaoAsync(livro.Id, [T(2)], CancellationToken.None)).Valor.Nota;

        var lista = await Listar().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.Equal([p2a.Id, p2b, p9], lista.Valor.Itens.Select(n => n.Id));
        Assert.Equal("Trecho da p. 2", lista.Valor.Itens[0].CitacaoDoDestaque);
    }

    [Fact]
    public async Task Livro_inexistente_e_recusado_em_todos_os_casos_de_uso()
    {
        var fantasma = LivroId.Novo(DateTimeOffset.UnixEpoch);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, (await Criar().DePaginaAsync(fantasma, new NumeroPagina(1), CancellationToken.None)).Erro.Codigo);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, (await Criar().DeSelecaoAsync(fantasma, [T(1)], CancellationToken.None)).Erro.Codigo);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, (await Listar().ExecutarAsync(fantasma, CancellationToken.None)).Erro.Codigo);
    }

    [Fact]
    public async Task Criacoes_concorrentes_de_nota_de_pagina_gravam_todas_sem_travar()
    {
        var livro = await _amb.SemearLivroAsync("Concorrencia");

        var r = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Criar().DePaginaAsync(livro.Id, new NumeroPagina(1 + i), CancellationToken.None)));

        Assert.All(r, x => Assert.True(x.Sucesso));
        Assert.Equal(8, Notas(livro));
    }

    [Fact]
    public async Task Anotar_a_mesma_selecao_em_paralelo_cria_uma_unica_nota()
    {
        var livro = await _amb.SemearLivroAsync("Corrida");

        var r = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Criar().DeSelecaoAsync(livro.Id, [T(9)], CancellationToken.None)));

        Assert.All(r, x => Assert.True(x.Sucesso));
        Assert.Equal(1, r.Count(x => x.Valor.Nova));
        Assert.Equal(1, Notas(livro));
        Assert.Equal(1, _amb.Linhas("highlight", livro));
    }

    [Fact]
    public async Task Falha_do_banco_ao_gravar_a_nota_desfaz_tambem_os_destaques_da_mesma_transacao()
    {
        var livro = await _amb.SemearLivroAsync("Atomico");
        using (var c = _amb.AbrirBanco())
        {
            c.Executar("CREATE TRIGGER barra_nota BEFORE INSERT ON note BEGIN SELECT RAISE(ABORT, 'falha de teste'); END");
        }

        var r = await Criar().DeSelecaoAsync(livro.Id, [T(10), T(11)], CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
        Assert.Equal(0, _amb.Linhas("highlight", livro));
        Assert.Equal(0, Notas(livro));
    }

    [Fact]
    public async Task Limite_de_notas_por_livro_recusa_a_proxima_sem_gravar()
    {
        var livro = await _amb.SemearLivroAsync("Cheio");
        using (var c = _amb.AbrirBanco())
        {
            for (var i = 0; i < LimitesDeNota.PorLivro; i++)
            {
                c.Executar(
                    "INSERT INTO note (id, book_id, page, highlight_id, body, created_at, updated_at) VALUES (@i, @b, 1, NULL, '', '2026-01-01T00:00:00.000Z', '2026-01-01T00:00:00.000Z')",
                    ("@i", Guid.CreateVersion7().ToString("D")), ("@b", livro.Id.ToString()));
            }
        }

        var r = await Criar().DePaginaAsync(livro.Id, new NumeroPagina(1), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Notas.LimiteDoLivro, r.Erro.Codigo);
        Assert.Equal(LimitesDeNota.PorLivro, Notas(livro));
    }

    [Fact]
    public async Task Notas_persistem_entre_conexoes_com_o_texto_exato()
    {
        var livro = await _amb.SemearLivroAsync("Persistir");
        var nota = (await Criar().DePaginaAsync(livro.Id, new NumeroPagina(6), CancellationToken.None)).Valor.Nota;
        await Atualizar().ExecutarAsync(livro.Id, nota.Id, "Ação — texto com acentos\ttab", CancellationToken.None);

        var lista = await Listar().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.Equal("Ação — texto com acentos\ttab", Assert.Single(lista.Valor.Itens).Corpo);
    }

    private sealed class RelogioFixo : TimeProvider
    {
        private DateTimeOffset _agora = new(2026, 12, 12, 15, 12, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _agora;

        public void Definir(DateTimeOffset instante) => _agora = instante;
    }
}
