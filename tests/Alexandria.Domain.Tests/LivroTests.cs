namespace Alexandria.Domain.Tests;

public class LivroTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private static Livro Criar(
        string titulo = "Os Irmaos Karamazov",
        string arquivoRelativo = "livros/019b1c2e/karamazov.pdf",
        long tamanho = 1024,
        int paginas = 340,
        int? ano = 1880,
        int versaoIndice = 0) =>
        new(LivroId.Novo(), titulo, "Dostoievski", "Editora", ano, null, FonteDosMetadados.NomeDoArquivo,
            arquivoRelativo, "karamazov.pdf", tamanho, new HashSha256(new string('b', 64)), paginas,
            SituacaoTexto.NaoIndexado, versaoIndice, Agora, null);

    [Fact]
    public void Cria_livro_valido()
    {
        var livro = Criar();

        Assert.Equal("Os Irmaos Karamazov", livro.Titulo);
        Assert.Equal(SituacaoTexto.NaoIndexado, livro.SituacaoTexto);
        Assert.Null(livro.UltimaLeituraEm);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Rejeita_titulo_vazio(string titulo)
    {
        Assert.Throws<ArgumentException>(() => Criar(titulo: titulo));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/livros/a.pdf")]
    [InlineData("C:/livros/a.pdf")]
    [InlineData("livros\\a.pdf")]
    [InlineData("../a.pdf")]
    [InlineData("livros/../../a.pdf")]
    public void Rejeita_caminho_nao_relativo_ou_com_travessia(string caminho)
    {
        Assert.Throws<ArgumentException>(() => Criar(arquivoRelativo: caminho));
    }

    [Fact]
    public void Aceita_nome_legitimo_com_dois_pontos_consecutivos()
    {
        var livro = Criar(arquivoRelativo: "livros/x/Vol..1.pdf");

        Assert.Equal("livros/x/Vol..1.pdf", livro.ArquivoRelativo);
    }

    [Fact]
    public void Rejeita_tamanho_zero() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Criar(tamanho: 0));

    [Fact]
    public void Rejeita_total_de_paginas_zero() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Criar(paginas: 0));

    [Theory]
    [InlineData(0)]
    [InlineData(10000)]
    public void Rejeita_ano_fora_de_1_a_9999(int ano) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Criar(ano: ano));

    [Fact]
    public void Rejeita_fonte_de_metadados_fora_da_enumeracao() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Livro(LivroId.Novo(), "T", null, null, null, null, (FonteDosMetadados)99, "a.pdf", "a.pdf", 1,
                new HashSha256(new string('b', 64)), 1, SituacaoTexto.Ok, 1, Agora, null));

    [Fact]
    public void Rejeita_versao_de_indice_negativa() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Criar(versaoIndice: -1));

    [Fact]
    public void Rejeita_ultima_leitura_anterior_a_importacao()
    {
        Assert.Throws<ArgumentException>(() =>
            new Livro(LivroId.Novo(), "T", null, null, null, null, FonteDosMetadados.Pdf, "a.pdf", "a.pdf", 1,
                new HashSha256(new string('b', 64)), 1, SituacaoTexto.Ok, 1, Agora, Agora.AddSeconds(-1)));
    }
}
