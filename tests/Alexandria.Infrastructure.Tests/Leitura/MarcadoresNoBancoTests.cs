using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Leitura;

/// <summary>
/// Marcadores (E3-3) no SQLite real, com o esquema real, numa raiz temporaria: alternar, unicidade, ordenacao, contagens do painel,
/// corrida, cascata na remocao, persistencia entre conexoes e copia do banco. Nada toca o LocalAppData nem a Lixeira real.
/// </summary>
public sealed class MarcadoresNoBancoTests : IDisposable
{
    private readonly AmbienteDeImportacao _amb = new();
    private readonly RelogioDeTeste _relogio = new();

    public void Dispose() => _amb.Dispose();

    private ConsultasDeMarcadores Consultas => new(_amb.Fabrica);

    private AlternarMarcador Alternar() => new(_amb.Escrita, _relogio, NullLogger<AlternarMarcador>.Instance);

    private ExcluirMarcador Excluir() => new(_amb.Escrita, NullLogger<ExcluirMarcador>.Instance);

    private ListarMarcadores Listar() => new(_amb.Consultas, Consultas, NullLogger<ListarMarcadores>.Instance);

    private static NumeroPagina P(int n) => new(n);

    private int Linhas(Livro livro) => _amb.Linhas("bookmark", livro);

    [Fact]
    public async Task Marcar_grava_uma_linha_com_uuid_v7_minusculo_e_data_no_formato_do_banco()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");

        var r = await Alternar().ExecutarAsync(livro.Id, P(62), CancellationToken.None);

        Assert.True(r.Valor.Marcada);
        var marcador = r.Valor.Marcas.Marcadores.Single();
        using var c = _amb.AbrirBanco();
        Assert.Equal(1, Linhas(livro));
        var id = c.Escalar<string>("SELECT id FROM bookmark")!;
        Assert.Equal(marcador.Id.ToString("D"), id);
        Assert.Equal(id, id.ToLowerInvariant());
        Assert.True(IdentificadoresV7.EhVersao7(Guid.Parse(id)));
        Assert.Equal("2026-12-12T15:12:00.000Z", c.Escalar<string>("SELECT created_at FROM bookmark"));
        Assert.Equal(62, c.Escalar<int>("SELECT page FROM bookmark"));
    }

    [Fact]
    public async Task O_marcador_devolvido_ao_criar_e_igual_ao_lido_depois_mesmo_com_instante_com_fracao_de_milissegundo()
    {
        var livro = await _amb.SemearLivroAsync("Fracao");
        _relogio.Definir(new DateTimeOffset(2026, 12, 12, 15, 12, 0, 123, TimeSpan.Zero).AddTicks(4567));

        var criado = (await Alternar().ExecutarAsync(livro.Id, P(7), CancellationToken.None)).Valor.Marcas.Marcadores.Single();

        var lido = (await Consultas.ListarAsync(livro.Id, CancellationToken.None)).Single();
        Assert.Equal(criado.Id, lido.Id);
        Assert.Equal(criado.CriadoEm, lido.CriadoEm);
        Assert.Equal(criado.Pagina, lido.Pagina);
    }

    [Fact]
    public async Task Marcar_de_novo_a_mesma_pagina_desmarca_e_a_linha_some()
    {
        var livro = await _amb.SemearLivroAsync("Liga e desliga");
        await Alternar().ExecutarAsync(livro.Id, P(5), CancellationToken.None);

        var r = await Alternar().ExecutarAsync(livro.Id, P(5), CancellationToken.None);

        Assert.False(r.Valor.Marcada);
        Assert.Equal(0, Linhas(livro));
        Assert.Empty(r.Valor.Marcas.Marcadores);
    }

    [Fact]
    public async Task Lista_vem_ordenada_por_pagina_qualquer_que_seja_a_ordem_de_criacao()
    {
        var livro = await _amb.SemearLivroAsync("Ordem");
        foreach (var p in new[] { 90, 2, 100, 45, 17 })
        {
            await Alternar().ExecutarAsync(livro.Id, P(p), CancellationToken.None);
            _relogio.Avancar(TimeSpan.FromSeconds(1));
        }

        var lista = await Consultas.ListarAsync(livro.Id, CancellationToken.None);

        Assert.Equal([2, 17, 45, 90, 100], lista.Select(m => m.Pagina.Valor));
    }

    [Fact]
    public async Task O_banco_recusa_duas_linhas_para_o_mesmo_livro_e_pagina_e_a_aplicacao_nunca_chega_la()
    {
        var livro = await _amb.SemearLivroAsync("Unico");
        await Alternar().ExecutarAsync(livro.Id, P(9), CancellationToken.None);

        // O esquema e a rede de seguranca: inserir direto a segunda linha viola o UNIQUE (book_id, page).
        using (var c = _amb.AbrirBanco())
        {
            SqlAuxiliar.AssertViolacao(() => Semente.Marcador(c, livro.Id.ToString(), pagina: 9));
        }

        // E o caso de uso, mesmo repetido muitas vezes, nunca produz duplicata nem erro.
        for (var i = 0; i < 20; i++)
        {
            Assert.True((await Alternar().ExecutarAsync(livro.Id, P(9), CancellationToken.None)).Sucesso);
            Assert.InRange(Linhas(livro), 0, 1);
        }
    }

    [Fact]
    public async Task Alternancias_simultaneas_na_mesma_pagina_sao_serializadas_sem_erro_e_terminam_conforme_a_paridade()
    {
        var livro = await _amb.SemearLivroAsync("Corrida");
        const int vezes = 25;

        var resultados = await Task.WhenAll(Enumerable.Range(0, vezes).Select(_ => Task.Run(() => Alternar().ExecutarAsync(livro.Id, P(33), CancellationToken.None))));

        Assert.All(resultados, r => Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem));
        Assert.Equal((vezes + 1) / 2, resultados.Count(r => r.Valor.Marcada)); // marca, desmarca, ...: 13 criacoes em 25 chamadas
        Assert.Equal(vezes % 2, Linhas(livro)); // impar: termina marcada
    }

    [Fact]
    public async Task Alternancias_simultaneas_em_paginas_diferentes_gravam_todas()
    {
        var livro = await _amb.SemearLivroAsync("Paralelo");

        var resultados = await Task.WhenAll(Enumerable.Range(1, 40).Select(p => Task.Run(() => Alternar().ExecutarAsync(livro.Id, P(p), CancellationToken.None))));

        Assert.All(resultados, r => Assert.True(r.Sucesso));
        Assert.Equal(Enumerable.Range(1, 40), (await Consultas.ListarAsync(livro.Id, CancellationToken.None)).Select(m => m.Pagina.Valor));
    }

    [Theory]
    [InlineData(101)]
    [InlineData(5000)]
    public async Task Pagina_alem_do_total_do_livro_e_recusada_sem_gravar(int pagina)
    {
        var livro = await _amb.SemearLivroAsync("Cem paginas"); // a semente tem 100 paginas

        var r = await Alternar().ExecutarAsync(livro.Id, P(pagina), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Marcadores.PaginaInvalida, r.Erro.Codigo);
        Assert.Equal(0, Linhas(livro));
    }

    [Fact]
    public async Task Ultima_pagina_vale_e_livro_inexistente_e_falha_tipada()
    {
        var livro = await _amb.SemearLivroAsync("Limite");

        Assert.True((await Alternar().ExecutarAsync(livro.Id, P(100), CancellationToken.None)).Valor.Marcada);
        var sem = await Alternar().ExecutarAsync(LivroId.Novo(), P(1), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, sem.Erro.Codigo);
    }

    [Fact]
    public async Task Contagens_do_painel_vem_de_uma_consulta_so_e_contam_destaques_e_notas_ja_existentes()
    {
        var livro = await _amb.SemearLivroAsync("Painel");
        _amb.SemearDependentes(livro, destaques: 3, notasSoltas: 1, marcadores: 0, paginas: 0); // 3 destaques, 2 notas (1 ligada + 1 solta)
        await Alternar().ExecutarAsync(livro.Id, P(97), CancellationToken.None);
        await Alternar().ExecutarAsync(livro.Id, P(62), CancellationToken.None);

        var contagens = await Consultas.ContarAsync(livro.Id, CancellationToken.None);

        Assert.Equal(new ContagensDoLivro(2, 3, 2), contagens);
        Assert.Equal(contagens, (await Listar().ExecutarAsync(livro.Id, CancellationToken.None)).Valor.Contagens);
        Assert.Equal(ContagensDoLivro.Zero, await Consultas.ContarAsync(LivroId.Novo(), CancellationToken.None));
    }

    [Fact]
    public async Task Cada_livro_so_ve_os_proprios_marcadores()
    {
        var a = await _amb.SemearLivroAsync("A");
        var b = await _amb.SemearLivroAsync("B");
        await Alternar().ExecutarAsync(a.Id, P(10), CancellationToken.None);
        await Alternar().ExecutarAsync(b.Id, P(10), CancellationToken.None); // mesma pagina em outro livro: permitido
        await Alternar().ExecutarAsync(b.Id, P(20), CancellationToken.None);

        Assert.Single(await Consultas.ListarAsync(a.Id, CancellationToken.None));
        Assert.Equal(2, (await Consultas.ListarAsync(b.Id, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task Excluir_por_id_remove_so_aquele_marcador_e_e_idempotente()
    {
        var livro = await _amb.SemearLivroAsync("Excluir");
        await Alternar().ExecutarAsync(livro.Id, P(10), CancellationToken.None);
        var alvo = (await Alternar().ExecutarAsync(livro.Id, P(20), CancellationToken.None)).Valor.Marcas.Marcadores.Single(m => m.Pagina.Valor == 20);

        var primeira = await Excluir().ExecutarAsync(livro.Id, alvo.Id, CancellationToken.None);
        var segunda = await Excluir().ExecutarAsync(livro.Id, alvo.Id, CancellationToken.None);

        Assert.Equal([10], primeira.Valor.Marcadores.Select(m => m.Pagina.Valor));
        Assert.True(segunda.Sucesso);
        Assert.Equal([10], segunda.Valor.Marcadores.Select(m => m.Pagina.Valor));
    }

    [Fact]
    public async Task Excluir_com_o_id_de_outro_livro_nao_apaga_nada()
    {
        var a = await _amb.SemearLivroAsync("A");
        var b = await _amb.SemearLivroAsync("B");
        var doB = (await Alternar().ExecutarAsync(b.Id, P(3), CancellationToken.None)).Valor.Marcas.Marcadores.Single();

        var r = await Excluir().ExecutarAsync(a.Id, doB.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(1, Linhas(b));
    }

    [Fact]
    public async Task Remover_o_livro_apaga_os_marcadores_por_cascata_e_deixa_o_banco_integro()
    {
        var alvo = await _amb.SemearLivroAsync("Sai");
        var fica = await _amb.SemearLivroAsync("Fica");
        foreach (var p in new[] { 1, 50, 99 })
        {
            await Alternar().ExecutarAsync(alvo.Id, P(p), CancellationToken.None);
        }

        await Alternar().ExecutarAsync(fica.Id, P(7), CancellationToken.None);

        var removido = await _amb.Remover().ExecutarAsync(alvo.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        Assert.True(removido.Sucesso);
        Assert.Equal(3, removido.Valor.Contagem.Marcadores);
        Assert.Equal(0, Linhas(alvo));
        Assert.Equal(1, Linhas(fica));
        using var c = _amb.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM bookmark WHERE book_id NOT IN (SELECT id FROM book)"));
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
        Assert.Empty(VerificadorDeBanco.QuickCheck(c));
    }

    [Fact]
    public async Task Reimportar_o_mesmo_arquivo_depois_de_remover_cria_um_livro_novo_sem_os_marcadores_antigos()
    {
        var antigo = await _amb.SemearLivroAsync("Volta");
        await Alternar().ExecutarAsync(antigo.Id, P(10), CancellationToken.None);
        await _amb.Remover().ExecutarAsync(antigo.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        var novo = await _amb.SemearLivroAsync("Volta");

        Assert.NotEqual(antigo.Id, novo.Id);
        Assert.Empty(await Consultas.ListarAsync(novo.Id, CancellationToken.None));
        Assert.Empty(await Consultas.ListarAsync(antigo.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Marcadores_sobrevivem_a_fechar_e_reabrir_com_outras_instancias_dos_servicos()
    {
        var livro = await _amb.SemearLivroAsync("Persiste");
        foreach (var p in new[] { 97, 100, 3 })
        {
            await Alternar().ExecutarAsync(livro.Id, P(p), CancellationToken.None);
        }

        // Tudo novo sobre o mesmo arquivo do banco, como depois de fechar e abrir o app.
        var fabrica = new FabricaDeConexaoSqlite(_amb.Disco.Pastas.ArquivoDoBanco);
        var sessao = (await new AbrirLivroParaLeitura(
            new ConsultasDeLivros(fabrica), new ConsultasDePosicoes(fabrica), new ConsultasDeMarcadores(fabrica), _amb.Armazenamento,
            NullLogger<AbrirLivroParaLeitura>.Instance).ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.Equal([3, 97, 100], sessao.Marcas.Marcadores.Select(m => m.Pagina.Valor));
        Assert.Equal(3, sessao.Marcas.Contagens.Marcadores);
        Assert.Equal(sessao.Marcas.Marcadores.Select(m => m.Id), (await Consultas.ListarAsync(livro.Id, CancellationToken.None)).Select(m => m.Id));
    }

    [Fact]
    public async Task Marcadores_voltam_na_copia_do_banco_restaurada_como_o_backup_do_E6_fara()
    {
        var livro = await _amb.SemearLivroAsync("Backup");
        await Alternar().ExecutarAsync(livro.Id, P(10), CancellationToken.None);
        await Alternar().ExecutarAsync(livro.Id, P(20), CancellationToken.None);
        var copia = Path.Combine(_amb.Disco.Pastas.Raiz, "copia-do-banco.db");
        using (var c = _amb.AbrirBanco())
        {
            c.Executar("VACUUM INTO @destino", ("@destino", copia)); // o mesmo comando do backup (ARCHITECTURE 5.4)
        }

        var restaurado = new ConsultasDeMarcadores(new FabricaDeConexaoSqlite(copia));

        Assert.Equal([10, 20], (await restaurado.ListarAsync(livro.Id, CancellationToken.None)).Select(m => m.Pagina.Valor));
    }

    [Fact]
    public async Task Transacao_nao_confirmada_nao_deixa_marcador()
    {
        var livro = await _amb.SemearLivroAsync("Rollback");

        await using (var trabalho = await _amb.Escrita.CriarAsync(CancellationToken.None))
        {
            await trabalho.Marcadores.AlternarAsync(livro.Id, P(4), _relogio.GetUtcNow(), CancellationToken.None);
            Assert.Single(await trabalho.Marcadores.ListarAsync(livro.Id, CancellationToken.None)); // visivel so dentro da unidade
        } // sem Confirmar: desfaz

        Assert.Empty(await Consultas.ListarAsync(livro.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Leitura_em_outra_conexao_durante_uma_escrita_em_andamento_nao_espera_nem_ve_o_que_nao_foi_confirmado()
    {
        var livro = await _amb.SemearLivroAsync("WAL");
        await Alternar().ExecutarAsync(livro.Id, P(1), CancellationToken.None);

        await using var trabalho = await _amb.Escrita.CriarAsync(CancellationToken.None);
        await trabalho.Marcadores.AlternarAsync(livro.Id, P(2), _relogio.GetUtcNow(), CancellationToken.None);
        var durante = await Consultas.ListarAsync(livro.Id, CancellationToken.None);

        Assert.Equal([1], durante.Select(m => m.Pagina.Valor));
    }

    [Fact]
    public async Task Falha_do_banco_vira_falha_tipada_sem_vazar_sql_nem_caminho()
    {
        var livro = await _amb.SemearLivroAsync("Falha");
        using (var c = _amb.AbrirBanco())
        {
            c.Executar("DROP TABLE bookmark"); // banco quebrado de proposito (raiz temporaria)
        }

        var r = await Alternar().ExecutarAsync(livro.Id, P(1), CancellationToken.None);
        var lista = await Listar().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoLer, lista.Erro.Codigo);
        Assert.DoesNotContain("bookmark", r.Erro.Mensagem);
        Assert.DoesNotContain(_amb.Disco.Pastas.Raiz, lista.Erro.Mensagem);
    }

    [Fact]
    public async Task Cancelamento_antes_de_comecar_lanca_e_nao_grava()
    {
        var livro = await _amb.SemearLivroAsync("Cancela");
        using var cancelado = new CancellationTokenSource();
        await cancelado.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Alternar().ExecutarAsync(livro.Id, P(1), cancelado.Token));

        Assert.Equal(0, Linhas(livro));
    }

    private sealed class RelogioDeTeste : TimeProvider
    {
        private DateTimeOffset _agora = new(2026, 12, 12, 15, 12, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _agora;

        public void Avancar(TimeSpan tempo) => _agora += tempo;

        public void Definir(DateTimeOffset instante) => _agora = instante;
    }
}
