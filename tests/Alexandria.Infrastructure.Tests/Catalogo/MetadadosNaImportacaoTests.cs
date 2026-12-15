using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Tests.Fixtures;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>Metadados de ponta a ponta: PDF sintetico com Info, extrator real, SQLite real, edicao manual e reimportacao.</summary>
public sealed class MetadadosNaImportacaoTests : IDisposable
{
    private readonly AmbienteDeImportacao _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    private string Origem(string nome, IReadOnlyDictionary<string, string>? info, string conteudo = "pagina") =>
        _ambiente.Disco.CriarOrigem(nome, PdfMinimo.Montar([new PaginaPdf([conteudo])], info: info));

    private EditarMetadados Editor() => new(_ambiente.Escrita, NullLogger<EditarMetadados>.Instance);

    [Fact]
    public async Task Pdf_com_titulo_e_autor_bons_entra_com_fonte_pdf_e_chaves_de_busca()
    {
        var origem = Origem("arquivo_qualquer.pdf", new Dictionary<string, string> { ["Title"] = "  Crime e   Castigo ", ["Author"] = "Fíodor Dostoiévski" });

        var r = await _ambiente.Importar().ExecutarAsync(origem, CancellationToken.None);

        Assert.Equal(("Crime e Castigo", "Fíodor Dostoiévski", FonteDosMetadados.Pdf), (r.Valor.Livro.Titulo, r.Valor.Livro.Autor, r.Valor.Livro.Fonte));
        var lido = await _ambiente.Consultas.ObterAsync(r.Valor.Livro.Id, CancellationToken.None);
        AssercaoDeLivro.Igual(r.Valor.Livro, lido!);
        using var c = _ambiente.AbrirBanco();
        Assert.Equal("pdf", c.Escalar<string>("SELECT meta_source FROM book"));
        Assert.Equal("crime e castigo", c.Escalar<string>("SELECT title_sort FROM book"));
        Assert.Equal("fiodor dostoievski", c.Escalar<string>("SELECT author_sort FROM book"));
        Assert.Equal("crime e castigo fiodor dostoievski", c.Escalar<string>("SELECT trim(search_key) FROM book"));
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Pdf_com_titulo_lixo_usa_o_nome_do_arquivo_e_nenhum_autor()
    {
        var origem = Origem("dom_casmurro.pdf", new Dictionary<string, string> { ["Title"] = "Microsoft Word - x.docx", ["Author"] = "Machado de Assis" });

        var r = await _ambiente.Importar().ExecutarAsync(origem, CancellationToken.None);

        Assert.Equal(("Dom casmurro", null, FonteDosMetadados.NomeDoArquivo), (r.Valor.Livro.Titulo, r.Valor.Livro.Autor, r.Valor.Livro.Fonte));
        using var c = _ambiente.AbrirBanco();
        Assert.Equal("filename", c.Escalar<string>("SELECT meta_source FROM book"));
    }

    [Fact]
    public async Task Pdf_sem_info_usa_o_nome_do_arquivo()
    {
        var r = await _ambiente.Importar().ExecutarAsync(Origem("Os-Sertoes.pdf", null), CancellationToken.None);

        Assert.Equal(("Os Sertoes", null, FonteDosMetadados.NomeDoArquivo), (r.Valor.Livro.Titulo, r.Valor.Livro.Autor, r.Valor.Livro.Fonte));
    }

    [Fact]
    public async Task Edicao_manual_sobrevive_a_duplicata_e_a_outra_copia_e_o_banco_segue_integro()
    {
        var origem = Origem("a.pdf", new Dictionary<string, string> { ["Title"] = "Titulo do PDF", ["Author"] = "Autor do PDF" });
        var importar = _ambiente.Importar();
        var livro = (await importar.ExecutarAsync(origem, CancellationToken.None)).Valor.Livro;
        var editado = await Editor().ExecutarAsync(livro.Id, new MetadadosEditaveis("Titulo corrigido", "Autor corrigido"), CancellationToken.None);
        Assert.True(editado.Sucesso);

        var duplicata = await importar.ExecutarAsync(origem, CancellationToken.None);
        var outraCopia = await importar.ExecutarAsync(origem, aceitarDuplicata: true, andamento: null, CancellationToken.None);

        Assert.Equal(DesfechoDaImportacao.Duplicata, duplicata.Valor.Desfecho);
        Assert.Equal(("Titulo corrigido", FonteDosMetadados.Manual), (duplicata.Valor.Livro.Titulo, duplicata.Valor.Livro.Fonte));
        var original = await _ambiente.Consultas.ObterAsync(livro.Id, CancellationToken.None);
        Assert.Equal(("Titulo corrigido", "Autor corrigido", FonteDosMetadados.Manual), (original!.Titulo, original.Autor, original.Fonte));
        Assert.Equal(("Titulo do PDF", FonteDosMetadados.Pdf), (outraCopia.Valor.Livro.Titulo, outraCopia.Valor.Livro.Fonte));
        _ambiente.AssertConsistente(2);
    }

    [Fact]
    public async Task Edicao_manual_com_titulo_vazio_e_recusada_e_o_banco_nao_muda()
    {
        var livro = (await _ambiente.Importar().ExecutarAsync(Origem("a.pdf", null), CancellationToken.None)).Valor.Livro;

        var r = await Editor().ExecutarAsync(livro.Id, new MetadadosEditaveis("   ", "X"), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Metadados.TituloVazio, r.Erro.Codigo);
        AssercaoDeLivro.Igual(livro, (await _ambiente.Consultas.ObterAsync(livro.Id, CancellationToken.None))!);
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Edicao_manual_muda_a_busca_pelo_titulo_novo_e_updated_at_avanca()
    {
        var livro = (await _ambiente.Importar().ExecutarAsync(Origem("a.pdf", null), CancellationToken.None)).Valor.Livro;
        using var c = _ambiente.AbrirBanco();
        var antes = c.Escalar<string>("SELECT updated_at FROM book")!;
        await Task.Delay(5);

        await Editor().ExecutarAsync(livro.Id, new MetadadosEditaveis("Ação e Reação", "Jose"), CancellationToken.None);

        Assert.Equal(1, c.Escalar<int>("SELECT count(*) FROM book WHERE search_key LIKE '%acao e reacao%'"));
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM book WHERE search_key LIKE '%a.pdf%'"));
        Assert.True(string.CompareOrdinal(c.Escalar<string>("SELECT updated_at FROM book")!, antes) > 0);
        _ambiente.AssertConsistente(1);
    }
}
