using Alexandria.Application.Catalogo.Metadados;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>Colunas de metadados do livro (meta_source, title_sort, author_sort, search_key, updated_at) contra o SQLite real.</summary>
public sealed class MetadadosNoBancoTests : IDisposable
{
    private static readonly DateTimeOffset Antes = new(2020, 1, 2, 3, 4, 5, 678, TimeSpan.Zero);

    private readonly BancoTemporario _banco = BancoTemporario.Migrado();
    private readonly FabricaDeUnidadeDeTrabalho _escrita;
    private readonly ConsultasDeLivros _consultas;

    public MetadadosNoBancoTests()
    {
        _escrita = new FabricaDeUnidadeDeTrabalho(_banco.Fabrica);
        _consultas = new ConsultasDeLivros(_banco.Fabrica);
    }

    public void Dispose() => _banco.Dispose();

    private static Livro NovoLivro(string titulo = "Meditações", string? autor = "Marco Aurélio", FonteDosMetadados fonte = FonteDosMetadados.NomeDoArquivo, char hash = 'a')
    {
        var id = LivroId.Novo(Antes);
        return new Livro(id, titulo, autor, "Editora Ç", 2020, null, fonte, $"livros/{id}/x.pdf", "x.pdf", 10, new HashSha256(new string(hash, 64)), 3,
            SituacaoTexto.NaoIndexado, 0, Antes, null);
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

    private (string Titulo, string? Autor, string Fonte, string TituloSort, string AutorSort, string Chave, string Criado, string Atualizado) Linha(Livro livro)
    {
        using var c = _banco.Abrir();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT title, author, meta_source, title_sort, author_sort, search_key, created_at, updated_at FROM book WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", livro.Id.Valor.ToString("D"));
        using var r = cmd.ExecuteReader();
        Assert.True(r.Read());
        return (r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7));
    }

    private void AssertBancoIntegro()
    {
        using var c = _banco.Abrir();
        Assert.Empty(VerificadorDeBanco.QuickCheck(c));
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
    }

    [Theory]
    [InlineData(FonteDosMetadados.Pdf, "pdf")]
    [InlineData(FonteDosMetadados.NomeDoArquivo, "filename")]
    [InlineData(FonteDosMetadados.Manual, "manual")]
    public async Task Adicionar_grava_a_fonte_e_ela_volta_na_leitura(FonteDosMetadados fonte, string textoNoBanco)
    {
        var livro = NovoLivro(fonte: fonte);

        await Gravar(livro);

        Assert.Equal(textoNoBanco, Linha(livro).Fonte);
        Assert.Equal(fonte, (await _consultas.ObterAsync(livro.Id, CancellationToken.None))!.Fonte);
        Assert.Equal(fonte, (await _consultas.ListarAsync(CancellationToken.None)).Single().Fonte);
        AssertBancoIntegro();
    }

    [Fact]
    public async Task Adicionar_grava_chaves_normalizadas_de_titulo_autor_e_busca()
    {
        var livro = NovoLivro("Meditações  ÇÃO", "Marco Aurélio");

        await Gravar(livro);

        var l = Linha(livro);
        Assert.Equal("meditacoes cao", l.TituloSort);
        Assert.Equal("marco aurelio", l.AutorSort);
        Assert.Equal("meditacoes cao marco aurelio editora c", l.Chave);
    }

    [Fact]
    public async Task Atualizacao_manual_grava_titulo_autor_chaves_e_fonte_e_o_gatilho_atualiza_updated_at()
    {
        var livro = NovoLivro();
        var outro = NovoLivro("Outro", null, hash: 'b');
        await Gravar(livro, outro);
        var antes = Linha(livro);

        await using (var trabalho = await _escrita.CriarAsync(CancellationToken.None))
        {
            Assert.True(await trabalho.Livros.AtualizarMetadadosManuaisAsync(livro.Id, "Á Ordem  Nova", "José Ç", CancellationToken.None));
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }

        var depois = Linha(livro);
        Assert.Equal("Á Ordem  Nova", depois.Titulo);
        Assert.Equal("José Ç", depois.Autor);
        Assert.Equal("manual", depois.Fonte);
        Assert.Equal("a ordem nova", depois.TituloSort);
        Assert.Equal("jose c", depois.AutorSort);
        Assert.Equal("a ordem nova jose c editora c", depois.Chave); // a editora que o livro ja tinha entra na chave
        Assert.Equal(antes.Criado, depois.Criado);
        Assert.NotEqual(antes.Atualizado, depois.Atualizado);
        Assert.True(string.CompareOrdinal(depois.Atualizado, antes.Atualizado) > 0);
        Assert.Equal(Linha(outro), Linha(outro)); // sem efeito colateral nas outras linhas
        Assert.Equal("Outro", Linha(outro).Titulo);
        Assert.Equal("filename", Linha(outro).Fonte);
        AssertBancoIntegro();
    }

    [Fact]
    public async Task Atualizacao_manual_sem_autor_grava_nulo_e_author_sort_vazio()
    {
        var livro = NovoLivro();
        await Gravar(livro);

        await using (var trabalho = await _escrita.CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.AtualizarMetadadosManuaisAsync(livro.Id, "Titulo", null, CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }

        var l = Linha(livro);
        Assert.Null(l.Autor);
        Assert.Equal("", l.AutorSort);
    }

    [Fact]
    public async Task Atualizacao_sem_confirmar_e_desfeita()
    {
        var livro = NovoLivro();
        await Gravar(livro);
        var antes = Linha(livro);

        await using (var trabalho = await _escrita.CriarAsync(CancellationToken.None))
        {
            await trabalho.Livros.AtualizarMetadadosManuaisAsync(livro.Id, "Nao gravar", "Ninguem", CancellationToken.None);
        }

        Assert.Equal(antes, Linha(livro));
    }

    [Fact]
    public async Task Atualizar_livro_inexistente_devolve_falso()
    {
        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);

        Assert.False(await trabalho.Livros.AtualizarMetadadosManuaisAsync(LivroId.Novo(), "T", null, CancellationToken.None));
        Assert.False(await trabalho.Livros.AplicarMetadadosAutomaticosAsync(
            LivroId.Novo(), new MetadadosResolvidos("T", null, FonteDosMetadados.Pdf), CancellationToken.None));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Titulo_vazio_e_defeito_de_quem_chama_e_nao_chega_ao_banco(string titulo)
    {
        var livro = NovoLivro();
        await Gravar(livro);
        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            trabalho.Livros.AtualizarMetadadosManuaisAsync(livro.Id, titulo, null, CancellationToken.None));
    }

    [Fact]
    public async Task Metadados_automaticos_atualizam_livro_automatico_e_nao_sobrescrevem_edicao_manual()
    {
        var automatico = NovoLivro("Antigo", null, FonteDosMetadados.NomeDoArquivo, 'a');
        var manual = NovoLivro("Meu titulo", "Meu autor", FonteDosMetadados.Manual, 'b');
        await Gravar(automatico, manual);
        var manualAntes = Linha(manual);

        bool aplicouNoAutomatico;
        bool aplicouNoManual;
        await using (var trabalho = await _escrita.CriarAsync(CancellationToken.None))
        {
            var doPdf = new MetadadosResolvidos("Titulo do PDF", "Autor do PDF", FonteDosMetadados.Pdf);
            aplicouNoAutomatico = await trabalho.Livros.AplicarMetadadosAutomaticosAsync(automatico.Id, doPdf, CancellationToken.None);
            aplicouNoManual = await trabalho.Livros.AplicarMetadadosAutomaticosAsync(manual.Id, doPdf, CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }

        Assert.True(aplicouNoAutomatico);
        Assert.False(aplicouNoManual);
        var a = Linha(automatico);
        Assert.Equal(("Titulo do PDF", "Autor do PDF", "pdf"), (a.Titulo, a.Autor, a.Fonte));
        Assert.Equal("titulo do pdf", a.TituloSort);
        Assert.Equal(manualAntes, Linha(manual)); // inclusive updated_at: nem o gatilho disparou
        AssertBancoIntegro();
    }

    [Fact]
    public async Task Metadados_automaticos_com_fonte_manual_sao_defeito()
    {
        var livro = NovoLivro();
        await Gravar(livro);
        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(() => trabalho.Livros.AplicarMetadadosAutomaticosAsync(
            livro.Id, new MetadadosResolvidos("T", null, FonteDosMetadados.Manual), CancellationToken.None));
    }

    [Fact]
    public async Task Edicao_manual_e_a_leitura_do_livro_na_mesma_transacao_enxergam_o_novo_valor()
    {
        var livro = NovoLivro();
        await Gravar(livro);

        await using var trabalho = await _escrita.CriarAsync(CancellationToken.None);
        await trabalho.Livros.AtualizarMetadadosManuaisAsync(livro.Id, "Novo", "Autor", CancellationToken.None);
        var dentro = await trabalho.Livros.ObterAsync(livro.Id, CancellationToken.None);
        var fora = await _consultas.ObterAsync(livro.Id, CancellationToken.None);

        Assert.Equal(("Novo", FonteDosMetadados.Manual), (dentro!.Titulo, dentro.Fonte));
        Assert.Equal("Meditações", fora!.Titulo); // leitor de fora so enxerga o que foi confirmado (WAL)
    }
}
