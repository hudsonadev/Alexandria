using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Leitura;

/// <summary>
/// Desfazer a exclusao de destaque (E7-5, A-05) no SQLite real: a linha inteira volta identica (mesmo id, retangulos, citacao, prefixo e sufixo, cor, hash de
/// ancora, estado da ancora, dimensoes da pagina e datas), numa transacao so, sem reabrir o PDF.
/// </summary>
public sealed class DesfazerExclusaoDeDestaqueNoBancoTests : IDisposable
{
    private const string HashAntigo = "9999999999999999999999999999999999999999999999999999999999999999";
    private readonly AmbienteDeImportacao _amb = new();

    public void Dispose() => _amb.Dispose();

    private ExcluirDestaque Excluir() => new(_amb.Escrita, NullLogger<ExcluirDestaque>.Instance);

    private DesfazerExclusaoDeDestaque Desfazer() => new(_amb.Escrita, NullLogger<DesfazerExclusaoDeDestaque>.Instance);

    private async Task<Guid> SemearDestaqueCompleto(Livro livro, int pagina = 12, string? id = null)
    {
        var destaque = id ?? Semente.NovoId();
        using var c = _amb.AbrirBanco();
        c.Executar(
            "INSERT INTO highlight (id, book_id, page, rects, geom_version, page_width_pt, page_height_pt, page_rotate, quote, quote_prefix, quote_suffix, " +
            "color, anchor_file_hash, anchor_status, created_at, updated_at) " +
            "VALUES (@id, @b, @p, '[[0.1,0.2,0.5,0.25],[0.1,0.26,0.4,0.31]]', 1, 595.5, 842.25, 90, 'Vivemos o que escolhemos', 'prefixo antes ', ' sufixo depois', " +
            "'verde', @h, 'needs_review', '2026-12-10T08:15:30.123Z', '2026-12-11T09:45:10.456Z')",
            ("@id", destaque), ("@b", livro.Id.ToString()), ("@p", pagina), ("@h", HashAntigo));
        return Guid.Parse(destaque);
    }

    private string Linha(Guid id)
    {
        using var c = _amb.AbrirBanco();
        return string.Join("\n", c.Colunas(
            "SELECT json_array(id, book_id, page, rects, geom_version, page_width_pt, page_height_pt, page_rotate, quote, quote_prefix, quote_suffix, color, " +
            "anchor_file_hash, anchor_status, created_at, updated_at) FROM highlight WHERE id = @id", ("@id", id.ToString())));
    }

    private int Contar(Livro livro) => _amb.Linhas("highlight", livro);

    private async Task<InstantaneoDeDestaque> ExcluirECapturar(Livro livro, Guid id)
    {
        var r = await ((IExcluirDestaqueComDesfazer)Excluir()).ExecutarAsync(livro.Id, id, CancellationToken.None);
        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor);
        return r.Valor.Instantaneo!;
    }

    [Fact]
    public async Task Excluir_devolve_a_linha_inteira_lida_antes_de_apagar_e_a_lista_sem_o_destaque()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var id = await SemearDestaqueCompleto(livro);

        var r = await ((IExcluirDestaqueComDesfazer)Excluir()).ExecutarAsync(livro.Id, id, CancellationToken.None);

        var i = r.Valor.Instantaneo!;
        Assert.True(r.Valor.PodeDesfazer);
        Assert.Empty(r.Valor.Restantes.Itens);
        Assert.Equal(0, Contar(livro));
        Assert.Equal(id, i.Id);
        Assert.Equal(12, i.Destaque.Pagina.Valor);
        Assert.Equal(2, i.Destaque.Retangulos.Count);
        Assert.Equal("Vivemos o que escolhemos", i.Destaque.Citacao);
        Assert.Equal("prefixo antes ", i.Prefixo);
        Assert.Equal(" sufixo depois", i.Sufixo);
        Assert.Equal("verde", i.Cor);
        Assert.Equal(HashAntigo, i.HashDoArquivo.Hex);
        Assert.NotEqual(livro.Hash, i.HashDoArquivo); // o hash de ancora e o da criacao, nao o do arquivo de agora
        Assert.Equal(EstadosDaAncora.PrecisaDeRevisao, i.EstadoDaAncora);
        Assert.Equal((595.5, 842.25, 90), (i.LarguraDaPaginaPt, i.AlturaDaPaginaPt, i.RotacaoDaPagina));
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 8, 15, 30, 123, TimeSpan.Zero), i.Destaque.CriadoEm);
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 9, 45, 10, 456, TimeSpan.Zero), i.AtualizadoEm);
        Assert.False(i.TinhaNota);
    }

    [Fact]
    public async Task Desfazer_regrava_a_mesma_linha_identica_em_todas_as_colunas_e_devolve_a_lista_nova()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var id = await SemearDestaqueCompleto(livro);
        var outro = await SemearDestaqueCompleto(livro, pagina: 40);
        var antes = Linha(id);
        var instantaneo = await ExcluirECapturar(livro, id);

        var r = await Desfazer().ExecutarAsync(instantaneo, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor);
        Assert.Equal(antes, Linha(id)); // id, rects, citacao, prefixo, sufixo, cor, hash de ancora, estado, dimensoes, created_at e updated_at
        Assert.Equal([id, outro], r.Valor.Itens.Select(d => d.Id)); // volta ao mesmo lugar da lista (pagina, criacao, id)
        Assert.Equal(2, Contar(livro));
    }

    [Fact]
    public async Task Desfazer_de_novo_e_idempotente_sucesso_e_uma_linha_so()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var id = await SemearDestaqueCompleto(livro);
        var instantaneo = await ExcluirECapturar(livro, id);

        var primeira = await Desfazer().ExecutarAsync(instantaneo, CancellationToken.None);
        var segunda = await Desfazer().ExecutarAsync(instantaneo, CancellationToken.None);

        Assert.True(primeira.Sucesso);
        Assert.True(segunda.Sucesso);
        Assert.Single(segunda.Valor.Itens);
        Assert.Equal(1, Contar(livro));
    }

    [Fact]
    public async Task Ciclo_excluir_desfazer_excluir_desfazer_termina_com_a_linha_original()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var id = await SemearDestaqueCompleto(livro);
        var original = Linha(id);

        for (var volta = 0; volta < 3; volta++)
        {
            var i = await ExcluirECapturar(livro, id);
            Assert.True((await Desfazer().ExecutarAsync(i, CancellationToken.None)).Sucesso);
        }

        Assert.Equal(original, Linha(id));
    }

    [Fact]
    public async Task Excluir_destaque_que_ja_nao_existe_continua_sucesso_sem_instantaneo()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");

        var r = await ((IExcluirDestaqueComDesfazer)Excluir()).ExecutarAsync(livro.Id, Guid.NewGuid(), CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Null(r.Valor.Instantaneo);
        Assert.False(r.Valor.PodeDesfazer);
    }

    [Fact]
    public async Task Destaque_com_nota_nao_oferece_desfazer_a_nota_continua_como_de_pagina_e_o_desfazer_e_recusado()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var id = await SemearDestaqueCompleto(livro);
        using (var c = _amb.AbrirBanco())
        {
            Semente.Nota(c, livro.Id.ToString(), pagina: 12, destaqueId: id.ToString());
        }

        var r = await ((IExcluirDestaqueComDesfazer)Excluir()).ExecutarAsync(livro.Id, id, CancellationToken.None);
        var recusado = await Desfazer().ExecutarAsync(r.Valor.Instantaneo!, CancellationToken.None);

        Assert.True(r.Valor.Instantaneo!.TinhaNota);
        Assert.False(r.Valor.PodeDesfazer);
        Assert.Equal(CodigosDeErro.Destaques.DesfazerIndisponivel, recusado.Erro.Codigo);
        Assert.Equal(0, Contar(livro));
        using var banco = _amb.AbrirBanco();
        Assert.Equal(1, banco.Escalar<int>("SELECT count(*) FROM note WHERE highlight_id IS NULL AND page = 12")); // a nota virou nota de pagina
    }

    [Fact]
    public async Task Id_ocupado_por_outro_destaque_diferente_falha_com_destaque_ja_existe_e_nada_muda()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var id = await SemearDestaqueCompleto(livro);
        var instantaneo = await ExcluirECapturar(livro, id);
        await SemearDestaqueCompleto(livro, pagina: 77, id: id.ToString()); // outro destaque ocupa o id
        var ocupante = Linha(id);

        var r = await Desfazer().ExecutarAsync(instantaneo, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Destaques.JaExiste, r.Erro.Codigo);
        Assert.Equal(ocupante, Linha(id));
        Assert.Equal(1, Contar(livro));
    }

    [Fact]
    public async Task Id_ocupado_por_destaque_de_outro_livro_tambem_e_ja_existe()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var outroLivro = await _amb.SemearLivroAsync("Outro");
        var id = await SemearDestaqueCompleto(livro);
        var instantaneo = await ExcluirECapturar(livro, id);
        await SemearDestaqueCompleto(outroLivro, id: id.ToString());

        var r = await Desfazer().ExecutarAsync(instantaneo, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Destaques.JaExiste, r.Erro.Codigo);
        Assert.Equal(0, Contar(livro));
    }

    [Fact]
    public async Task Livro_removido_depois_da_exclusao_falha_com_livro_nao_encontrado_sem_gravar()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var id = await SemearDestaqueCompleto(livro);
        var instantaneo = await ExcluirECapturar(livro, id);
        await _amb.Remover().ExecutarAsync(livro.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        var r = await Desfazer().ExecutarAsync(instantaneo, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
        using var c = _amb.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM highlight"));
    }

    [Fact]
    public async Task Pagina_fora_do_livro_e_recusada()
    {
        var livro = await _amb.SemearLivroAsync("Meditações"); // 100 paginas
        var d = new Destaque(Guid.NewGuid(), livro.Id, new NumeroPagina(101), [new RetanguloNormalizado(0.1, 0.1, 0.2, 0.2)], "trecho", 1, DateTimeOffset.UtcNow);
        var i = new InstantaneoDeDestaque(d, livro.Hash, "gold", "", "", EstadosDaAncora.Ok, null, null, null, DateTimeOffset.UtcNow, false);

        var r = await Desfazer().ExecutarAsync(i, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Destaques.PaginaInvalida, r.Erro.Codigo);
        Assert.Equal(0, Contar(livro));
    }

    [Fact]
    public async Task Livro_no_limite_de_destaques_recusa_o_desfazer()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var id = await SemearDestaqueCompleto(livro);
        var instantaneo = await ExcluirECapturar(livro, id);
        using (var c = _amb.AbrirBanco())
        {
            c.Executar(
                "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < @max) " +
                "INSERT INTO highlight (id, book_id, page, rects, quote, anchor_file_hash) " +
                "SELECT lower(hex(randomblob(4))) || '-' || lower(hex(randomblob(2))) || '-7' || substr(lower(hex(randomblob(2))), 2) || '-8' || substr(lower(hex(randomblob(2))), 2) || '-' || lower(hex(randomblob(6))), " +
                "@b, 1 + (i % 50), '[[0.1,0.1,0.5,0.2]]', 'x', @h FROM n",
                ("@max", LimitesDeDestaque.PorLivro), ("@b", livro.Id.ToString()), ("@h", HashAntigo));
        }

        var r = await Desfazer().ExecutarAsync(instantaneo, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Destaques.LimiteDoLivro, r.Erro.Codigo);
        Assert.Equal(LimitesDeDestaque.PorLivro, Contar(livro));
    }

    [Fact]
    public async Task Falha_do_banco_no_meio_desfaz_tudo_nada_e_gravado_e_o_erro_e_falha_ao_gravar()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var retangulos = Enumerable.Range(0, 501).Select(_ => new RetanguloNormalizado(0.1, 0.1, 0.2, 0.2)).ToList(); // o CHECK do banco aceita ate 500
        var d = new Destaque(Guid.NewGuid(), livro.Id, new NumeroPagina(5), retangulos, "trecho", 1, DateTimeOffset.UtcNow);
        var i = new InstantaneoDeDestaque(d, livro.Hash, "gold", "", "", EstadosDaAncora.Ok, null, null, null, DateTimeOffset.UtcNow, false);

        var r = await Desfazer().ExecutarAsync(i, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
        Assert.Equal(0, Contar(livro));
    }

    [Fact]
    public async Task Cancelar_antes_de_comecar_lanca_e_nada_e_gravado()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var id = await SemearDestaqueCompleto(livro);
        var instantaneo = await ExcluirECapturar(livro, id);
        using var cancelar = new CancellationTokenSource();
        await cancelar.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Desfazer().ExecutarAsync(instantaneo, cancelar.Token));

        Assert.Equal(0, Contar(livro));
    }

    [Fact]
    public void O_instantaneo_recusa_valores_que_o_banco_recusaria()
    {
        var d = new Destaque(Guid.NewGuid(), LivroId.Novo(DateTimeOffset.UtcNow), new NumeroPagina(1), [new RetanguloNormalizado(0.1, 0.1, 0.2, 0.2)], "t", 1, DateTimeOffset.UtcNow);
        var h = new HashSha256(new string('a', 64));

        Assert.Throws<ArgumentException>(() => new InstantaneoDeDestaque(d, h, "", "", "", EstadosDaAncora.Ok, null, null, null, DateTimeOffset.UtcNow, false));
        Assert.Throws<ArgumentException>(() => new InstantaneoDeDestaque(d, h, new string('x', 33), "", "", EstadosDaAncora.Ok, null, null, null, DateTimeOffset.UtcNow, false));
        Assert.Throws<ArgumentException>(() => new InstantaneoDeDestaque(d, h, "gold", "", "", "outro", null, null, null, DateTimeOffset.UtcNow, false));
        Assert.Throws<ArgumentException>(() => new InstantaneoDeDestaque(d, h, "gold", "", "", EstadosDaAncora.Ok, null, null, 45, DateTimeOffset.UtcNow, false));
        Assert.Throws<ArgumentException>(() => new InstantaneoDeDestaque(d, h, "gold", "", "", EstadosDaAncora.Ok, -1, null, null, DateTimeOffset.UtcNow, false));
    }
}
