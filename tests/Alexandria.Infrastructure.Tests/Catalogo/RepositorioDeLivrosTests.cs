using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>Repositorio de livros contra o SQLite real com o esquema real (arquivo temporario).</summary>
public sealed class RepositorioDeLivrosTests : IDisposable
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 12, 0, 0, 250, TimeSpan.Zero);

    private readonly BancoTemporario _banco = BancoTemporario.Migrado();
    private readonly FabricaDeUnidadeDeTrabalho _escrita;
    private readonly ConsultasDeLivros _consultas;

    public RepositorioDeLivrosTests()
    {
        _escrita = new FabricaDeUnidadeDeTrabalho(_banco.Fabrica);
        _consultas = new ConsultasDeLivros(_banco.Fabrica);
    }

    public void Dispose() => _banco.Dispose();

    private static Livro NovoLivro(
        string titulo = "Meditações", char hash = 'a', DateTimeOffset? em = null, string? autor = "Marco Aurélio",
        SituacaoTexto situacao = SituacaoTexto.NaoIndexado, int versao = 0, string? rel = null,
        FonteDosMetadados fonte = FonteDosMetadados.NomeDoArquivo)
    {
        var instante = em ?? Agora;
        var id = LivroId.Novo(instante);
        return new Livro(
            id, titulo, autor, "Editora Ç", 2020, "Descrição", fonte, rel ?? $"livros/{id}/meditacoes.pdf", "meditacoes.pdf", 1234,
            new HashSha256(new string(hash, 64)), 340, situacao, versao, instante, null);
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

    [Fact]
    public async Task Adiciona_livro_e_arquivo_na_mesma_transacao_e_devolve_igual_ao_gravado()
    {
        var livro = NovoLivro();

        await Gravar(livro);

        var lido = await _consultas.ObterAsync(livro.Id, CancellationToken.None);
        Assert.NotNull(lido);
        Assert.Equal(livro.Id, lido.Id);
        Assert.Equal(livro.Titulo, lido.Titulo);
        Assert.Equal(livro.Autor, lido.Autor);
        Assert.Equal(livro.Editora, lido.Editora);
        Assert.Equal(livro.Ano, lido.Ano);
        Assert.Equal(livro.Descricao, lido.Descricao);
        Assert.Equal(livro.ArquivoRelativo, lido.ArquivoRelativo);
        Assert.Equal(livro.NomeOriginal, lido.NomeOriginal);
        Assert.Equal(livro.TamanhoBytes, lido.TamanhoBytes);
        Assert.Equal(livro.Hash, lido.Hash);
        Assert.Equal(livro.TotalPaginas, lido.TotalPaginas);
        Assert.Equal(SituacaoTexto.NaoIndexado, lido.SituacaoTexto);
        Assert.Equal(0, lido.VersaoIndice);
        Assert.Equal(livro.ImportadoEm, lido.ImportadoEm);
        Assert.Null(lido.UltimaLeituraEm);
    }

    [Fact]
    public async Task Grava_as_colunas_do_modelo_de_dados_nas_duas_tabelas()
    {
        var livro = NovoLivro(titulo: "Ângulo do Ção");

        await Gravar(livro);

        using var c = _banco.Abrir();
        var id = livro.Id.ToString();
        Assert.Equal("Ângulo do Ção", c.Escalar<string>("SELECT title FROM book WHERE id = @i", ("@i", id)));
        Assert.Equal("angulo do cao", c.Escalar<string>("SELECT title_sort FROM book WHERE id = @i", ("@i", id)));
        Assert.Equal("marco aurelio", c.Escalar<string>("SELECT author_sort FROM book WHERE id = @i", ("@i", id)));
        Assert.Equal("angulo do cao marco aurelio editora c", c.Escalar<string>("SELECT search_key FROM book WHERE id = @i", ("@i", id)));
        Assert.Equal("filename", c.Escalar<string>("SELECT meta_source FROM book WHERE id = @i", ("@i", id)));
        Assert.Equal("2026-12-08T12:00:00.250Z", c.Escalar<string>("SELECT created_at FROM book WHERE id = @i", ("@i", id)));
        Assert.Equal(1, c.Escalar<int>("SELECT count(*) FROM book_file WHERE book_id = @i", ("@i", id)));
        Assert.Equal("not_started", c.Escalar<string>("SELECT index_state FROM book_file WHERE book_id = @i", ("@i", id)));
        Assert.Equal("pdf", c.Escalar<string>("SELECT format FROM book_file WHERE book_id = @i", ("@i", id)));
        Assert.Equal(new string('a', 64), c.Escalar<string>("SELECT sha256 FROM book_file WHERE book_id = @i", ("@i", id)));
        Assert.Equal(340, c.Escalar<int>("SELECT page_count FROM book_file WHERE book_id = @i", ("@i", id)));
        Assert.Null(c.Escalar<string>("SELECT normalizer_version FROM book_file WHERE book_id = @i", ("@i", id)));
    }

    [Fact]
    public async Task Sem_confirmar_nada_e_gravado()
    {
        var livro = NovoLivro();

        await using (var trabalho = await _escrita.CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
        }

        Assert.Equal(0, await _consultas.ContarAsync(CancellationToken.None));
        using var c = _banco.Abrir();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM book_file"));
    }

    [Fact]
    public async Task Falha_no_segundo_livro_desfaz_o_primeiro_da_mesma_transacao()
    {
        var primeiro = NovoLivro(titulo: "Primeiro");
        var comCaminhoRepetido = NovoLivro(titulo: "Segundo", hash: 'b', rel: primeiro.ArquivoRelativo);

        await using (var trabalho = await _escrita.CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.AdicionarAsync(primeiro, CancellationToken.None);
            var falha = await Assert.ThrowsAsync<FalhaDePersistenciaException>(
                () => trabalho.Livros.AdicionarAsync(comCaminhoRepetido, CancellationToken.None));
            Assert.IsType<SqliteException>(falha.InnerException);
            Assert.Equal(19, ((SqliteException)falha.InnerException!).SqliteErrorCode); // UNIQUE em rel_path
        }

        Assert.Equal(0, await _consultas.ContarAsync(CancellationToken.None));
        using var c = _banco.Abrir();
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
    }

    [Fact]
    public async Task Falha_do_sqlite_vira_excecao_tipada_sem_o_texto_do_sqlite_na_mensagem()
    {
        var livro = NovoLivro();
        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);
        await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);

        var falha = await Assert.ThrowsAsync<FalhaDePersistenciaException>(() => trabalho.Livros.AdicionarAsync(livro, CancellationToken.None));

        Assert.DoesNotContain("book", falha.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("INSERT", falha.Message);
        Assert.Contains("SQLite", falha.Message);
    }

    [Fact]
    public async Task Livro_com_leitura_registrada_nao_e_um_livro_novo()
    {
        var instante = Agora;
        var id = LivroId.Novo(instante);
        var lido = new Livro(id, "x", null, null, null, null, FonteDosMetadados.NomeDoArquivo, $"livros/{id}/x.pdf", "x.pdf", 1, new HashSha256(new string('c', 64)), 1,
            SituacaoTexto.NaoIndexado, 0, instante, instante.AddHours(1));
        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(() => trabalho.Livros.AdicionarAsync(lido, CancellationToken.None));
    }

    [Fact]
    public async Task Busca_por_hash_acha_o_livro_e_com_copias_devolve_a_mais_antiga()
    {
        var antigo = NovoLivro(titulo: "Antigo", hash: 'd', em: Agora);
        var novo = NovoLivro(titulo: "Novo", hash: 'd', em: Agora.AddMinutes(5));
        var outro = NovoLivro(titulo: "Outro", hash: 'e', em: Agora.AddMinutes(9));
        await Gravar(novo, outro, antigo);

        var achado = await _consultas.ObterPorHashAsync(antigo.Hash, CancellationToken.None);

        Assert.Equal(antigo.Id, achado?.Id);
        Assert.Null(await _consultas.ObterPorHashAsync(new HashSha256(new string('f', 64)), CancellationToken.None));
    }

    [Fact]
    public async Task Lista_do_mais_recente_para_o_mais_antigo_e_conta()
    {
        var a = NovoLivro(titulo: "A", hash: 'a', em: Agora);
        var b = NovoLivro(titulo: "B", hash: 'b', em: Agora.AddMinutes(1));
        var c = NovoLivro(titulo: "C", hash: 'c', em: Agora.AddMinutes(2));
        await Gravar(b, a, c);

        var lista = await _consultas.ListarAsync(CancellationToken.None);

        Assert.Equal(["C", "B", "A"], lista.Select(l => l.Titulo));
        Assert.Equal(3, await _consultas.ContarAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Obter_de_id_inexistente_devolve_nulo()
    {
        Assert.Null(await _consultas.ObterAsync(LivroId.Novo(), CancellationToken.None));
    }

    [Theory]
    [InlineData(SituacaoTexto.NaoIndexado, "not_started")]
    [InlineData(SituacaoTexto.Ok, "completed")]
    [InlineData(SituacaoTexto.Parcial, "partial")]
    [InlineData(SituacaoTexto.SemCamadaDeTexto, "no_text")]
    [InlineData(SituacaoTexto.ExtracaoFalhou, "error")]
    public async Task Situacao_do_texto_vai_e_volta_pelo_estado_do_indice(SituacaoTexto situacao, string estado)
    {
        var livro = NovoLivro(situacao: situacao, versao: situacao == SituacaoTexto.NaoIndexado ? 0 : 3);

        await Gravar(livro);

        using (var c = _banco.Abrir())
        {
            Assert.Equal(estado, c.Escalar<string>("SELECT index_state FROM book_file WHERE book_id = @i", ("@i", livro.Id.ToString())));
        }

        var lido = await _consultas.ObterAsync(livro.Id, CancellationToken.None);
        Assert.Equal(situacao, lido!.SituacaoTexto);
        Assert.Equal(livro.VersaoIndice, lido.VersaoIndice);
    }

    [Fact]
    public async Task Le_a_ultima_leitura_do_progresso_quando_existe()
    {
        var livro = NovoLivro();
        await Gravar(livro);
        using (var c = _banco.Abrir())
        {
            c.Executar(
                "INSERT INTO reading_progress (book_id, page, last_read_at) VALUES (@b, 5, '2026-12-09T08:00:00.000Z')",
                ("@b", livro.Id.ToString()));
        }

        var lido = await _consultas.ObterAsync(livro.Id, CancellationToken.None);

        Assert.Equal(new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero), lido!.UltimaLeituraEm);
    }

    [Fact]
    public async Task Leitura_nao_espera_a_escrita_em_andamento()
    {
        var existente = NovoLivro(titulo: "Ja estava", hash: 'a');
        await Gravar(existente);

        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);
        await trabalho.Livros.AdicionarAsync(NovoLivro(titulo: "Em andamento", hash: 'b'), CancellationToken.None);
        var leitura = await _consultas.ListarAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(["Ja estava"], leitura.Select(l => l.Titulo)); // o WAL mostra so o que foi confirmado
    }

    [Fact]
    public async Task Escrita_e_serializada_a_segunda_espera_a_primeira_terminar()
    {
        var primeira = await _escrita.CriarAsync(CancellationToken.None);
        var segunda = _escrita.CriarAsync(CancellationToken.None);

        await Task.Delay(150);
        Assert.False(segunda.IsCompleted);

        await primeira.DisposeAsync();
        await using var obtida = await segunda.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(obtida);
    }

    [Fact]
    public async Task Esperar_a_vez_pode_ser_cancelado()
    {
        await using var primeira = await _escrita.CriarAsync(CancellationToken.None);
        using var cancelamento = new CancellationTokenSource(100);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _escrita.CriarAsync(cancelamento.Token));
    }

    [Fact]
    public async Task Cancelar_antes_do_commit_nao_grava()
    {
        using var cancelamento = new CancellationTokenSource();
        await using (var trabalho = await _escrita.CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.AdicionarAsync(NovoLivro(), CancellationToken.None);
            await cancelamento.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => trabalho.ConfirmarAsync(cancelamento.Token));
        }

        Assert.Equal(0, await _consultas.ContarAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Banco_ocupado_por_outro_escritor_falha_com_excecao_tipada_e_libera_a_vez()
    {
        using (var externo = _banco.Abrir())
        {
            externo.Executar("BEGIN IMMEDIATE");

            var falha = await Assert.ThrowsAsync<FalhaDePersistenciaException>(() => _escrita.CriarAsync(CancellationToken.None));

            Assert.Equal(5, ((SqliteException)falha.InnerException!).SqliteErrorCode); // SQLITE_BUSY depois do busy_timeout
            externo.Executar("ROLLBACK");
        }

        await using var depois = await _escrita.CriarAsync(CancellationToken.None); // o semaforo nao ficou preso
        Assert.NotNull(depois);
    }

    [Fact]
    public async Task Banco_sem_esquema_vira_falha_de_persistencia()
    {
        using var vazio = new BancoTemporario();
        var consultas = new ConsultasDeLivros(vazio.Fabrica);

        await Assert.ThrowsAsync<FalhaDePersistenciaException>(() => consultas.ContarAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Confirmar_duas_vezes_e_defeito()
    {
        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);
        await trabalho.ConfirmarAsync(CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => trabalho.ConfirmarAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Banco_fica_integro_depois_de_gravar_varios_livros()
    {
        await Gravar(NovoLivro(titulo: "A", hash: 'a'), NovoLivro(titulo: "B", hash: 'b'));

        using var c = _banco.Abrir();
        Assert.Empty(VerificadorDeBanco.QuickCheck(c));
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
        Assert.Empty(VerificadorDeBanco.IndiceFts(c));
    }
}
