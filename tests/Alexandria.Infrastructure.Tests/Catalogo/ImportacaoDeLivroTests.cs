using System.Security.Cryptography;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Tests.Fixtures;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>Importacao de um livro com tudo de verdade: arquivos, SQLite, Alexandria.Extractor real e as fixtures sinteticas.</summary>
public sealed class ImportacaoDeLivroTests : IDisposable
{
    private readonly AmbienteDeImportacao _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    /// <summary>
    /// Fixtures que entram: as validas sem senha para abrir (14) mais bytes-corrompidos.pdf, que o PDFium recupera
    /// (ExtratorComFixturesTests). protegido-abrir.pdf e recusado (DEC-021) e tem teste proprio.
    /// </summary>
    public static TheoryData<string> FixturesImportaveis() => new(
        PdfsSinteticos.Todos.Where(f => f is { Valido: true, Senha: null }).Select(f => f.Nome).Append("bytes-corrompidos.pdf"));

    public static TheoryData<string, string> FixturesRecusadas() => new()
    {
        { "protegido-abrir.pdf", "pdf_protegido_por_senha" },
        { "truncado.pdf", "pdf_danificado" },
        { "truncado-fim.pdf", "pdf_danificado" },
        { "nao-e-pdf.pdf", "nao_e_pdf" },
        { "vazio.pdf", "arquivo_vazio" },
    };

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static int PaginasEsperadas(FixturePdf fixture) =>
        fixture.Nome == "bytes-corrompidos.pdf" ? PdfsSinteticos.Obter("quarenta-paginas.pdf").Paginas.Count : fixture.Paginas.Count;

    [Fact]
    public void O_catalogo_de_fixtures_importaveis_tem_15_arquivos()
    {
        Assert.Equal(15, FixturesImportaveis().Count);
    }

    [Theory]
    [MemberData(nameof(FixturesImportaveis))]
    public async Task Cada_fixture_valida_entra_e_aparece_na_listagem_com_paginas_e_hash_corretos(string nome)
    {
        var fixture = PdfsSinteticos.Obter(nome);
        var origem = _ambiente.Disco.CriarOrigem(fixture.Nome, fixture.Bytes);

        var resultado = await _ambiente.Importar().ExecutarAsync(origem, CancellationToken.None);

        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor);
        Assert.Equal(DesfechoDaImportacao.Importado, resultado.Valor.Desfecho);
        var listagem = await _ambiente.Consultas.ListarAsync(CancellationToken.None);
        var livro = Assert.Single(listagem);
        AssercaoDeLivro.Igual(resultado.Valor.Livro, livro);
        Assert.Equal(PaginasEsperadas(fixture), livro.TotalPaginas);
        Assert.Equal(Sha256(fixture.Bytes), livro.Hash.Hex);
        Assert.Equal(fixture.Bytes.Length, livro.TamanhoBytes);
        // Sem Title no Info, o titulo e o nome do arquivo limpo ("-" vira espaco; maiuscula so na primeira letra).
        Assert.Equal(TextoDeBusca.Normalizar(Path.GetFileNameWithoutExtension(fixture.Nome).Replace('-', ' ')), TextoDeBusca.Normalizar(livro.Titulo));
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, livro.Fonte);
        Assert.Equal(fixture.Nome, livro.NomeOriginal);
        Assert.Equal(SituacaoTexto.NaoIndexado, livro.SituacaoTexto);

        var gerenciado = _ambiente.Armazenamento.ResolverCaminho(livro.ArquivoRelativo).Valor;
        Assert.Equal(fixture.Bytes, await File.ReadAllBytesAsync(gerenciado));
        Assert.Equal(fixture.Bytes, await File.ReadAllBytesAsync(origem)); // a origem nao e tocada
        _ambiente.AssertConsistente(1);
    }

    [Theory]
    [MemberData(nameof(FixturesRecusadas))]
    public async Task Pdf_invalido_e_recusado_e_nada_sobra_em_disco_nem_no_banco(string nome, string codigo)
    {
        var fixture = PdfsSinteticos.Obter(nome);
        var origem = _ambiente.Disco.CriarOrigem(fixture.Nome, fixture.Bytes);

        var resultado = await _ambiente.Importar().ExecutarAsync(origem, CancellationToken.None);

        Assert.True(resultado.Falhou);
        Assert.Equal(codigo, resultado.Erro.Codigo.Valor);
        Assert.DoesNotContain(_ambiente.Disco.Raiz, resultado.Erro.Mensagem, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@":\", resultado.Erro.Mensagem);
        Assert.Equal(0, await _ambiente.Consultas.ContarAsync(CancellationToken.None));
        _ambiente.AssertConsistente(0);
        Assert.Equal(fixture.Bytes, await File.ReadAllBytesAsync(origem));
    }

    [Fact]
    public async Task Pdf_sem_texto_entra_normalmente_com_texto_nao_indexado()
    {
        var fixture = PdfsSinteticos.Obter("sem-texto.pdf");
        var origem = _ambiente.Disco.CriarOrigem(fixture.Nome, fixture.Bytes);

        var resultado = await _ambiente.Importar().ExecutarAsync(origem, CancellationToken.None);

        Assert.Equal(SituacaoTexto.NaoIndexado, resultado.Valor.Livro.SituacaoTexto);
        Assert.Equal(2, resultado.Valor.Livro.TotalPaginas);
    }

    [Fact]
    public async Task Extensao_que_nao_e_pdf_e_recusada_mesmo_com_conteudo_de_pdf()
    {
        var fixture = PdfsSinteticos.Obter("texto-simples.pdf");
        var origem = _ambiente.Disco.CriarOrigem("livro.txt", fixture.Bytes);

        var resultado = await _ambiente.Importar().ExecutarAsync(origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Importacao.ExtensaoInvalida, resultado.Erro.Codigo);
        _ambiente.AssertConsistente(0);
    }

    [Fact]
    public async Task Origem_inexistente_e_recusada_sem_deixar_nada()
    {
        var resultado = await _ambiente.Importar().ExecutarAsync(Path.Combine(_ambiente.Disco.Origens, "nao-existe.pdf"), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.OrigemInexistente, resultado.Erro.Codigo);
        _ambiente.AssertConsistente(0);
    }

    [Fact]
    public async Task O_mesmo_pdf_duas_vezes_e_duplicata_sem_novo_arquivo()
    {
        var fixture = PdfsSinteticos.Obter("quarenta-paginas.pdf");
        var origem = _ambiente.Disco.CriarOrigem(fixture.Nome, fixture.Bytes);
        var importar = _ambiente.Importar();
        var primeira = await importar.ExecutarAsync(origem, CancellationToken.None);

        var segunda = await importar.ExecutarAsync(origem, CancellationToken.None);

        Assert.Equal(DesfechoDaImportacao.Importado, primeira.Valor.Desfecho);
        Assert.True(segunda.Sucesso);
        Assert.Equal(DesfechoDaImportacao.Duplicata, segunda.Valor.Desfecho);
        AssercaoDeLivro.Igual(primeira.Valor.Livro, segunda.Valor.Livro);
        Assert.Single(_ambiente.PdfsGerenciados());
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Mesmo_conteudo_com_nome_diferente_e_duplicata()
    {
        var fixture = PdfsSinteticos.Obter("texto-simples.pdf");
        var original = _ambiente.Disco.CriarOrigem("original.pdf", fixture.Bytes);
        var renomeado = _ambiente.Disco.CriarOrigem(PdfsSinteticos.NomeComEspacosEAcentos, fixture.Bytes);
        var importar = _ambiente.Importar();
        var primeira = await importar.ExecutarAsync(original, CancellationToken.None);

        var segunda = await importar.ExecutarAsync(renomeado, CancellationToken.None);

        Assert.Equal(DesfechoDaImportacao.Duplicata, segunda.Valor.Desfecho);
        Assert.Equal(primeira.Valor.Livro.Id, segunda.Valor.Livro.Id);
        Assert.Equal("Original", segunda.Valor.Livro.Titulo);
        Assert.Single(_ambiente.PdfsGerenciados());
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Duplicata_de_pdf_invalido_nao_existe_porque_o_invalido_nunca_entra()
    {
        var fixture = PdfsSinteticos.Obter("truncado.pdf");
        var origem = _ambiente.Disco.CriarOrigem(fixture.Nome, fixture.Bytes);
        var importar = _ambiente.Importar();

        var primeira = await importar.ExecutarAsync(origem, CancellationToken.None);
        var segunda = await importar.ExecutarAsync(origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Importacao.PdfDanificado, primeira.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Importacao.PdfDanificado, segunda.Erro.Codigo);
        _ambiente.AssertConsistente(0);
    }

    [Fact]
    public async Task Livros_diferentes_ficam_cada_um_na_sua_pasta_e_a_listagem_traz_os_dois()
    {
        var importar = _ambiente.Importar();
        var a = _ambiente.Disco.CriarOrigem("a.pdf", PdfsSinteticos.Obter("texto-simples.pdf").Bytes);
        var b = _ambiente.Disco.CriarOrigem("b.pdf", PdfsSinteticos.Obter("quarenta-paginas.pdf").Bytes);

        await importar.ExecutarAsync(a, CancellationToken.None);
        await importar.ExecutarAsync(b, CancellationToken.None);

        var listagem = await _ambiente.Consultas.ListarAsync(CancellationToken.None);
        Assert.Equal(["B", "A"], listagem.Select(l => l.Titulo)); // mais recente primeiro
        Assert.Equal(2, listagem.Select(l => Path.GetDirectoryName(l.ArquivoRelativo)).Distinct().Count());
        _ambiente.AssertConsistente(2);
    }

    [Fact]
    public async Task Importar_em_paralelo_o_mesmo_pdf_nao_deixa_lixo()
    {
        var fixture = PdfsSinteticos.Obter("texto-simples.pdf");
        var origem = _ambiente.Disco.CriarOrigem("p.pdf", fixture.Bytes);
        var importar = _ambiente.Importar();

        var resultados = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => importar.ExecutarAsync(origem, CancellationToken.None)));

        Assert.All(resultados, r => Assert.True(r.Sucesso));
        // Sem fila (E2-4) duas chamadas simultaneas podem passar pela checagem juntas: o hash nao e unico (DEC-003), mas o
        // estado precisa seguir consistente (cada livro tem o seu arquivo).
        var livros = await _ambiente.Consultas.ContarAsync(CancellationToken.None);
        Assert.InRange(livros, 1, 3);
        _ambiente.AssertConsistente(livros);
    }
}
