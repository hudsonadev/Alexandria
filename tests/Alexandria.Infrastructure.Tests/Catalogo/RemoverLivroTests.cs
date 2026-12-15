using System.Security.Cryptography;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>
/// Remocao de livro nos dois modos com banco, arquivos e armazenamento de verdade numa raiz temporaria. A Lixeira e a falsa
/// (uma pasta dentro da raiz): nunca a Lixeira real.
/// </summary>
public sealed class RemoverLivroTests : IDisposable
{
    private readonly AmbienteDeImportacao _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    public static TheoryData<ModoRemocao> Modos() => new(ModoRemocao.SoDaBiblioteca, ModoRemocao.ApagarTambemOPdf);

    /// <summary>Cada passo antes do commit, em cada modo (nenhum passo muda nada se falhar).</summary>
    public static TheoryData<string, ModoRemocao> PassosAntesDoCommitEmCadaModo()
    {
        var dados = new TheoryData<string, ModoRemocao>();
        foreach (var passo in Passo.DaRemocao.Where(p => p != Passo.Lixeira))
        {
            dados.Add(passo, ModoRemocao.SoDaBiblioteca);
            dados.Add(passo, ModoRemocao.ApagarTambemOPdf);
        }

        return dados;
    }

    private static readonly DateTimeOffset Instante = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private string Pdf(Livro livro) => _ambiente.Armazenamento.ResolverCaminho(livro.ArquivoRelativo).Valor;

    /// <summary>Banco integro e nenhuma linha orfa nas tabelas que dependem do livro, do arquivo ou do texto.</summary>
    private void AssertBancoIntegro()
    {
        using var c = _ambiente.AbrirBanco();
        Assert.Empty(VerificadorDeBanco.QuickCheck(c));
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
        Assert.Empty(VerificadorDeBanco.IndiceFts(c));
        foreach (var tabela in new[] { "book_file", "reading_progress", "bookmark", "highlight", "note" })
        {
            Assert.Equal(0, c.Escalar<int>($"SELECT count(*) FROM {tabela} WHERE book_id NOT IN (SELECT id FROM book)"));
        }

        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM document_page WHERE book_file_id NOT IN (SELECT id FROM book_file)"));
    }

    private void AssertNadaDoLivroNoBanco(Livro livro)
    {
        foreach (var tabela in SementeDeBiblioteca.TabelasDoLivro)
        {
            Assert.Equal(0, _ambiente.Linhas(tabela, livro));
        }
    }

    private void AssertLivroIntactoNoBanco(Livro livro, DependentesSemeados dependentes)
    {
        Assert.Equal(1, _ambiente.Linhas("book", livro));
        Assert.Equal(1, _ambiente.Linhas("book_file", livro));
        Assert.Equal(1, _ambiente.Linhas("reading_progress", livro));
        Assert.Equal(dependentes.Destaques, _ambiente.Linhas("highlight", livro));
        Assert.Equal(dependentes.Notas, _ambiente.Linhas("note", livro));
        Assert.Equal(dependentes.Marcadores, _ambiente.Linhas("bookmark", livro));
        Assert.Equal(dependentes.Paginas, _ambiente.Linhas("document_page", livro));
    }

    // ---------------------------------------------------------------- so da biblioteca

    [Fact]
    public async Task So_da_biblioteca_tira_livro_e_dependentes_do_banco_e_o_pdf_continua_na_pasta_sem_tocar_na_Lixeira()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var outro = await _ambiente.SemearLivroAsync("Iracema", "Alencar", Instante.AddMinutes(1));
        var dependentes = _ambiente.SemearDependentes(livro);
        var bytes = await File.ReadAllBytesAsync(Pdf(livro));

        var resultado = await _ambiente.Remover().ExecutarAsync(livro.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor);
        var relatorio = resultado.Valor;
        Assert.Equal("Dom Casmurro", relatorio.Titulo);
        Assert.Equal(ModoRemocao.SoDaBiblioteca, relatorio.Modo);
        Assert.Equal(DestinoDoPdf.ContinuaNaPasta, relatorio.Pdf);
        Assert.Null(relatorio.AvisoDoPdf);
        Assert.Null(relatorio.CausaDoAviso);
        Assert.Equal(dependentes.Contagem, relatorio.Contagem);
        AssertNadaDoLivroNoBanco(livro);
        Assert.Null(await _ambiente.Consultas.ObterAsync(livro.Id, CancellationToken.None));
        Assert.NotNull(await _ambiente.Consultas.ObterAsync(outro.Id, CancellationToken.None)); // o outro livro nao e tocado
        Assert.Equal(1, await _ambiente.Consultas.ContarAsync(CancellationToken.None));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Pdf(livro))); // DEC-018 D2: o PDF permanece, intacto
        Assert.Empty(_ambiente.Disco.Lixeira.Chamadas);
        Assert.Empty(_ambiente.Disco.Lixeira.Itens);
        Assert.Empty(_ambiente.Disco.ArquivosDeStaging());
        AssertBancoIntegro();
    }

    // ---------------------------------------------------------------- apagar tambem

    [Fact]
    public async Task Apagar_tambem_tira_do_banco_e_so_entao_envia_o_pdf_para_a_lixeira_sem_apagar_em_definitivo()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var dependentes = _ambiente.SemearDependentes(livro);
        var caminho = Pdf(livro);
        var hashOriginal = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(caminho)));
        var ganchos = new Ganchos();
        var livroNoBancoQuandoALixeiraFoiChamada = true;
        ganchos.AoChegarEm = Ganchos.Em(Passo.Lixeira, () =>
        {
            livroNoBancoQuandoALixeiraFoiChamada = _ambiente.Linhas("book", livro) == 1;
            return Task.CompletedTask;
        });

        var resultado = await _ambiente.Remover(ganchos).ExecutarAsync(livro.Id, ModoRemocao.ApagarTambemOPdf, CancellationToken.None);

        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor);
        Assert.Equal(DestinoDoPdf.EnviadoParaLixeira, resultado.Valor.Pdf);
        Assert.Null(resultado.Valor.AvisoDoPdf);
        Assert.Equal(dependentes.Contagem, resultado.Valor.Contagem);
        Assert.False(livroNoBancoQuandoALixeiraFoiChamada); // ordem segura: banco primeiro, arquivo depois
        AssertNadaDoLivroNoBanco(livro);
        Assert.False(File.Exists(caminho));
        Assert.False(Directory.Exists(Path.GetDirectoryName(caminho)!)); // nem pasta vazia sobra
        var naLixeira = Assert.Single(_ambiente.Disco.Lixeira.Itens);
        Assert.Equal(hashOriginal, Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(naLixeira)))); // foi movido, nao apagado
        AssertBancoIntegro();
    }

    [Fact]
    public async Task Apagar_tambem_com_pdf_ja_removido_por_fora_conclui_sem_aviso_e_sem_chamar_a_lixeira()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        File.Delete(Pdf(livro));

        var resultado = await _ambiente.Remover().ExecutarAsync(livro.Id, ModoRemocao.ApagarTambemOPdf, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(DestinoDoPdf.JaNaoEstavaNaPasta, resultado.Valor.Pdf);
        Assert.Null(resultado.Valor.AvisoDoPdf);
        Assert.Empty(_ambiente.Disco.Lixeira.Chamadas);
        AssertNadaDoLivroNoBanco(livro);
        AssertBancoIntegro();
    }

    // ---------------------------------------------------------------- Lixeira falha depois do commit

    public static TheoryData<string> CausasDeFalhaDaLixeira() => new("lixeira_indisponivel", "falha_de_arquivo", "caminho_invalido");

    [Theory]
    [MemberData(nameof(CausasDeFalhaDaLixeira))]
    public async Task Se_a_lixeira_falhar_o_livro_ja_saiu_o_resultado_traz_aviso_tipado_e_o_pdf_continua_na_pasta(string causa)
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var dependentes = _ambiente.SemearDependentes(livro);
        _ambiente.Disco.Lixeira.Comportamento = _ => Resultado.Falha(new Erro(new CodigoErro(causa), "falha"));
        var bytes = await File.ReadAllBytesAsync(Pdf(livro));

        var resultado = await _ambiente.Remover().ExecutarAsync(livro.Id, ModoRemocao.ApagarTambemOPdf, CancellationToken.None);

        Assert.True(resultado.Sucesso); // a remocao do livro aconteceu
        Assert.Equal(DestinoDoPdf.NaoFoiParaALixeira, resultado.Valor.Pdf);
        Assert.Equal(CodigosDeErro.Remocao.PdfNaoFoiParaALixeira, resultado.Valor.AvisoDoPdf?.Codigo);
        Assert.Equal(new CodigoErro(causa), resultado.Valor.CausaDoAviso);
        OrganizadorDeMensagens.SemCaminho(resultado.Valor.AvisoDoPdf!.Value.Mensagem);
        Assert.Equal(dependentes.Contagem, resultado.Valor.Contagem);
        AssertNadaDoLivroNoBanco(livro);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Pdf(livro))); // nunca apagado em definitivo
        AssertBancoIntegro();
    }

    [Fact]
    public async Task Se_a_lixeira_lancar_excecao_vira_aviso_sem_causa_e_nada_e_apagado()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Lancar(Passo.Lixeira, new IOException("disco sumiu")) };

        var resultado = await _ambiente.Remover(ganchos).ExecutarAsync(livro.Id, ModoRemocao.ApagarTambemOPdf, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(DestinoDoPdf.NaoFoiParaALixeira, resultado.Valor.Pdf);
        Assert.Equal(CodigosDeErro.Remocao.PdfNaoFoiParaALixeira, resultado.Valor.AvisoDoPdf?.Codigo);
        Assert.Null(resultado.Valor.CausaDoAviso);
        Assert.DoesNotContain("disco sumiu", resultado.Valor.AvisoDoPdf!.Value.Mensagem);
        AssertNadaDoLivroNoBanco(livro);
        Assert.True(File.Exists(Pdf(livro)));
    }

    [Fact]
    public async Task A_lixeira_que_diz_ok_mas_deixa_o_arquivo_tambem_vira_aviso()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        _ambiente.Disco.Lixeira.Comportamento = _ => Resultado.Ok(); // mente: nao moveu nada

        var resultado = await _ambiente.Remover().ExecutarAsync(livro.Id, ModoRemocao.ApagarTambemOPdf, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(DestinoDoPdf.NaoFoiParaALixeira, resultado.Valor.Pdf);
        Assert.True(File.Exists(Pdf(livro)));
    }

    // ---------------------------------------------------------------- banco falha: nada muda

    [Theory]
    [MemberData(nameof(PassosAntesDoCommitEmCadaModo))]
    public async Task Falha_do_banco_em_qualquer_passo_deixa_livro_dependentes_e_arquivo_como_estavam(string passo, ModoRemocao modo)
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var dependentes = _ambiente.SemearDependentes(livro);
        var bytes = await File.ReadAllBytesAsync(Pdf(livro));
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Lancar(passo, new FalhaDePersistenciaException("disco cheio")) };

        var resultado = await _ambiente.Remover(ganchos).ExecutarAsync(livro.Id, modo, CancellationToken.None);

        Assert.True(resultado.Falhou, $"passo {passo}");
        Assert.Equal(CodigosDeErro.Remocao.FalhaAoRemover, resultado.Erro.Codigo);
        AssertLivroIntactoNoBanco(livro, dependentes);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Pdf(livro)));
        Assert.Empty(_ambiente.Disco.Lixeira.Chamadas); // o arquivo so e tocado depois do commit
        Assert.Empty(_ambiente.Disco.Lixeira.Itens);
        AssertBancoIntegro();

        // Depois da falha a escrita nao ficou presa: a mesma remocao, agora sem falha, funciona.
        var de_novo = await _ambiente.Remover().ExecutarAsync(livro.Id, modo, CancellationToken.None);
        Assert.True(de_novo.Sucesso);
        AssertNadaDoLivroNoBanco(livro);
    }

    [Fact]
    public async Task Falha_real_do_banco_na_remocao_vira_falha_ao_remover_e_o_livro_fica()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var dependentes = _ambiente.SemearDependentes(livro);
        using var banco = _ambiente.AbrirBanco(); // um gatilho faz o DELETE falhar de verdade (SQLITE_CONSTRAINT), como um banco que recusa
        banco.Executar("CREATE TRIGGER trg_teste_bloqueia BEFORE DELETE ON book BEGIN SELECT RAISE(ABORT, 'bloqueado pelo teste'); END;");

        var resultado = await _ambiente.Remover().ExecutarAsync(livro.Id, ModoRemocao.ApagarTambemOPdf, CancellationToken.None);

        Assert.True(resultado.Falhou);
        Assert.Equal(CodigosDeErro.Remocao.FalhaAoRemover, resultado.Erro.Codigo);
        Assert.DoesNotContain("bloqueado pelo teste", resultado.Erro.Mensagem);
        AssertLivroIntactoNoBanco(livro, dependentes);
        Assert.True(File.Exists(Pdf(livro)));
        Assert.Empty(_ambiente.Disco.Lixeira.Chamadas);
    }

    // ---------------------------------------------------------------- inexistente e idempotencia

    [Theory]
    [MemberData(nameof(Modos))]
    public async Task Livro_inexistente_falha_com_livro_nao_encontrado_sem_tocar_em_nada(ModoRemocao modo)
    {
        var existente = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var dependentes = _ambiente.SemearDependentes(existente);

        var resultado = await _ambiente.Remover().ExecutarAsync(LivroId.Novo(Instante), modo, CancellationToken.None);

        Assert.True(resultado.Falhou);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, resultado.Erro.Codigo);
        AssertLivroIntactoNoBanco(existente, dependentes);
        Assert.True(File.Exists(Pdf(existente)));
        Assert.Empty(_ambiente.Disco.Lixeira.Chamadas);
        AssertBancoIntegro();
    }

    [Theory]
    [MemberData(nameof(Modos))]
    public async Task Remover_duas_vezes_a_segunda_diz_que_nao_existe_e_nao_faz_mais_nada(ModoRemocao modo)
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var remocao = _ambiente.Remover();
        Assert.True((await remocao.ExecutarAsync(livro.Id, modo, CancellationToken.None)).Sucesso);
        var chamadas = _ambiente.Disco.Lixeira.Chamadas.Count;
        var itens = _ambiente.Disco.Lixeira.Itens.Count;

        var segunda = await remocao.ExecutarAsync(livro.Id, modo, CancellationToken.None);

        Assert.True(segunda.Falhou);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, segunda.Erro.Codigo);
        Assert.Equal(chamadas, _ambiente.Disco.Lixeira.Chamadas.Count);
        Assert.Equal(itens, _ambiente.Disco.Lixeira.Itens.Count);
    }

    [Fact]
    public async Task Duas_remocoes_ao_mesmo_tempo_do_mesmo_livro_dao_um_sucesso_e_um_nao_encontrado()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var remocao = _ambiente.Remover();

        var resultados = await Task.WhenAll(
            remocao.ExecutarAsync(livro.Id, ModoRemocao.ApagarTambemOPdf, CancellationToken.None),
            remocao.ExecutarAsync(livro.Id, ModoRemocao.ApagarTambemOPdf, CancellationToken.None));

        Assert.Equal(1, resultados.Count(r => r.Sucesso));
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, resultados.Single(r => r.Falhou).Erro.Codigo);
        Assert.Single(_ambiente.Disco.Lixeira.Itens);
    }

    // ---------------------------------------------------------------- cascata

    [Theory]
    [MemberData(nameof(Modos))]
    public async Task Livro_com_destaques_notas_marcadores_posicao_e_texto_indexado_perde_tudo_e_os_outros_livros_ficam(ModoRemocao modo)
    {
        var alvo = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var vizinho = await _ambiente.SemearLivroAsync("Iracema", "Alencar", Instante.AddMinutes(1));
        var doAlvo = _ambiente.SemearDependentes(alvo, destaques: 4, notasSoltas: 2, marcadores: 3, paginas: 5);
        var doVizinho = _ambiente.SemearDependentes(vizinho, destaques: 1, notasSoltas: 0, marcadores: 1, paginas: 2);

        var resultado = await _ambiente.Remover().ExecutarAsync(alvo.Id, modo, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(new ContagemRemocao(Destaques: 4, Notas: 3, Marcadores: 3), resultado.Valor.Contagem); // 2 soltas + 1 ligada
        AssertNadaDoLivroNoBanco(alvo);
        AssertLivroIntactoNoBanco(vizinho, doVizinho);
        using (var c = _ambiente.AbrirBanco())
        {
            // O indice FTS do livro removido tambem se foi: a busca so acha as 2 paginas do vizinho.
            Assert.Equal(2, c.Escalar<int>("SELECT count(*) FROM document_page_fts WHERE document_page_fts MATCH 'capitu'"));
        }

        AssertBancoIntegro();
        Assert.NotEqual(doAlvo.Contagem, doVizinho.Contagem);
    }

    [Fact]
    public async Task Nota_ligada_a_destaque_some_junto_sem_deixar_nota_orfa()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        using (var c = _ambiente.AbrirBanco())
        {
            var destaque = Semente.Destaque(c, livro.Id.ToString(), pagina: 12);
            Semente.Nota(c, livro.Id.ToString(), pagina: 12, destaqueId: destaque);
        }

        var resultado = await _ambiente.Remover().ExecutarAsync(livro.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(new ContagemRemocao(1, 1, 0), resultado.Valor.Contagem);
        using var banco = _ambiente.AbrirBanco();
        Assert.Equal(0, banco.Escalar<int>("SELECT count(*) FROM note"));
        Assert.Equal(0, banco.Escalar<int>("SELECT count(*) FROM highlight"));
        AssertBancoIntegro();
    }

    [Fact]
    public async Task Livro_com_leitura_anterior_a_importacao_por_relogio_atrasado_ainda_pode_ser_listado_e_removido()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        using (var c = _ambiente.AbrirBanco())
        {
            c.Executar(
                "INSERT INTO reading_progress (book_id, page, last_read_at) VALUES (@b, 3, '2020-01-01T00:00:00.000Z')", ("@b", livro.Id.ToString()));
        }

        var completo = await _ambiente.Consultas.ObterAsync(livro.Id, CancellationToken.None);
        Assert.Equal(livro.ImportadoEm, completo?.UltimaLeituraEm);
        var resultado = await _ambiente.Remover().ExecutarAsync(livro.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        AssertNadaDoLivroNoBanco(livro);
    }

    // ---------------------------------------------------------------- cancelamento

    [Theory]
    [MemberData(nameof(Modos))]
    public async Task Token_ja_cancelado_lanca_e_nao_muda_nada(ModoRemocao modo)
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var dependentes = _ambiente.SemearDependentes(livro);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _ambiente.Remover().ExecutarAsync(livro.Id, modo, cts.Token));

        AssertLivroIntactoNoBanco(livro, dependentes);
        Assert.True(File.Exists(Pdf(livro)));
        Assert.Empty(_ambiente.Disco.Lixeira.Chamadas);
        AssertBancoIntegro();
    }

    [Theory]
    [MemberData(nameof(PassosAntesDoCommitEmCadaModo))]
    public async Task Cancelar_em_qualquer_passo_antes_do_commit_desfaz_tudo_e_nao_toca_no_arquivo(string passo, ModoRemocao modo)
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var dependentes = _ambiente.SemearDependentes(livro);
        using var cts = new CancellationTokenSource();
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Em(passo, () => cts.CancelAsync()) };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _ambiente.Remover(ganchos).ExecutarAsync(livro.Id, modo, cts.Token));

        AssertLivroIntactoNoBanco(livro, dependentes);
        Assert.True(File.Exists(Pdf(livro)));
        Assert.Empty(_ambiente.Disco.Lixeira.Chamadas);
        AssertBancoIntegro();
    }

    [Fact]
    public async Task Cancelar_depois_do_commit_nao_deixa_o_resultado_mentir_o_pdf_ainda_vai_para_a_lixeira()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        using var cts = new CancellationTokenSource();
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Em(Passo.Lixeira, () => cts.CancelAsync()) };

        var resultado = await _ambiente.Remover(ganchos).ExecutarAsync(livro.Id, ModoRemocao.ApagarTambemOPdf, cts.Token);

        Assert.True(resultado.Sucesso);
        Assert.Equal(DestinoDoPdf.EnviadoParaLixeira, resultado.Valor.Pdf);
        AssertNadaDoLivroNoBanco(livro);
        Assert.Single(_ambiente.Disco.Lixeira.Itens);
    }

    // ---------------------------------------------------------------- previa

    [Fact]
    public async Task Previa_mostra_titulo_e_contagens_sem_alterar_nada()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        var dependentes = _ambiente.SemearDependentes(livro, destaques: 3, notasSoltas: 0, marcadores: 0, paginas: 1);

        var previa = await _ambiente.Previsao().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(previa.Sucesso);
        Assert.Equal("Dom Casmurro", previa.Valor.Titulo);
        Assert.Equal(new ContagemRemocao(3, 1, 0), previa.Valor.Contagem); // "3 destaques e 1 nota"
        Assert.True(previa.Valor.Contagem.TemAnotacoes);
        AssertLivroIntactoNoBanco(livro, dependentes);
    }

    [Fact]
    public async Task Previa_de_livro_sem_anotacoes_diz_que_nao_ha_o_que_perder_e_de_inexistente_falha()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);

        var previa = await _ambiente.Previsao().ExecutarAsync(livro.Id, CancellationToken.None);
        var inexistente = await _ambiente.Previsao().ExecutarAsync(LivroId.Novo(Instante), CancellationToken.None);

        Assert.Equal(new ContagemRemocao(0, 0, 0), previa.Valor.Contagem);
        Assert.False(previa.Valor.Contagem.TemAnotacoes);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, inexistente.Erro.Codigo);
    }

    [Fact]
    public async Task Remover_o_ultimo_livro_deixa_a_estante_vazia()
    {
        var livro = await _ambiente.SemearLivroAsync("Dom Casmurro", "Machado de Assis", Instante);
        Assert.False((await _ambiente.Estante().ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor.EstanteVazia);

        await _ambiente.Remover().ExecutarAsync(livro.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        var estado = (await _ambiente.Estante().ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor;
        Assert.True(estado.EstanteVazia);
        Assert.Null(estado.Continuar);
    }

    // ---------------------------------------------------------------- argumentos

    [Fact]
    public async Task Modo_invalido_e_defeito_de_quem_chama()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _ambiente.Remover().ExecutarAsync(LivroId.Novo(Instante), (ModoRemocao)99, CancellationToken.None));
    }
}

internal static class OrganizadorDeMensagens
{
    public static void SemCaminho(string mensagem)
    {
        Assert.DoesNotContain(@":\", mensagem);
        Assert.DoesNotContain("alexandria-tests", mensagem, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("livros/", mensagem, StringComparison.OrdinalIgnoreCase);
    }
}
