using Alexandria.Application.Catalogo;
using Alexandria.Application.Catalogo.Metadados;
using Alexandria.Application.Extracao;
using Alexandria.Domain;
using Alexandria.Infrastructure.Tests.Amostra;
using Alexandria.Infrastructure.Tests.Extracao;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>
/// Calibracao da heuristica de titulo nos 16 PDFs reais (somente leitura; a importacao copia para a raiz temporaria).
/// Os dados brutos da amostra so vao para a saida do teste (ITestOutputHelper): nenhum titulo ou autor real e
/// versionado em codigo ou arquivo. As afirmacoes sao invariantes (hash antes/depois, coerencia banco x heuristica,
/// integridade), nunca o texto dos livros.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class CalibracaoDeMetadadosDaAmostraTests : IDisposable
{
    private readonly AmostraFixture _amostra;
    private readonly ITestOutputHelper _saida;
    private readonly AmbienteDeImportacao _ambiente = new();

    public CalibracaoDeMetadadosDaAmostraTests(AmostraFixture amostra, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    public void Dispose() => _ambiente.Dispose();

    private static string Visivel(string? texto) =>
        texto is null ? "(nulo)" : "[" + string.Concat(texto.Select(c => char.IsControl(c) ? $"<U+{(int)c:X4}>" : c.ToString())) + "]";

    [FatoSeAmostra]
    public async Task Os_16_livros_importam_com_metadados_coerentes_com_a_heuristica_e_a_amostra_fica_intacta()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        var extrator = ExecutaveisDeTeste.ClienteReal();
        var importar = _ambiente.Importar();
        var contagem = new Dictionary<FonteDosMetadados, int>();

        _saida.WriteLine("CALIBRACAO arquivo | Title bruto | Author bruto | Subject bruto | resultado titulo | resultado autor | meta_source");
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var caminho = Path.Combine(_amostra.Pasta, entrada.Nome);
            var inspecao = (await extrator.InspecionarAsync(caminho, CancellationToken.None)).Valor;
            var bruto = inspecao.Metadados;

            // Oraculo independente do Extractor: o Title que o PdfPig le do Info.
            using (var documento = PdfDocument.Open(caminho))
            {
                var tituloPdfPig = documento.Information.Title;
                if (!string.IsNullOrWhiteSpace(tituloPdfPig))
                {
                    Assert.Equal(tituloPdfPig.Trim(), bruto?.Titulo?.Trim());
                }
            }

            var esperado = HeuristicaDeMetadados.Resolver(bruto, caminho);
            var livro = (await importar.ExecutarAsync(caminho, CancellationToken.None)).Valor.Livro;

            Assert.Equal((esperado.Titulo, esperado.Autor, esperado.Fonte), (livro.Titulo, livro.Autor, livro.Fonte));
            Assert.False(string.IsNullOrWhiteSpace(livro.Titulo));
            Assert.InRange(livro.Titulo.Length, 1, HeuristicaDeMetadados.TamanhoMaximo);
            Assert.Equal(livro.Titulo.Normalize(System.Text.NormalizationForm.FormC), livro.Titulo);
            Assert.DoesNotContain(livro.Titulo.ToCharArray(), char.IsControl);
            contagem[livro.Fonte] = contagem.GetValueOrDefault(livro.Fonte) + 1;

            _saida.WriteLine(
                $"CALIBRACAO {entrada.Nome} | {Visivel(bruto?.Titulo)} | {Visivel(bruto?.Autor)} | {Visivel(bruto?.Assunto)} | {Visivel(livro.Titulo)} | {Visivel(livro.Autor)} | {livro.Fonte}");
        }

        _saida.WriteLine("CALIBRACAO resumo: " + string.Join(", ", contagem.Select(c => $"{c.Key}={c.Value}")));

        // O banco guarda o que a heuristica decidiu, com as chaves normalizadas e a fonte certa.
        using (var c = _ambiente.AbrirBanco())
        {
            Assert.Equal(16, c.Escalar<int>("SELECT count(*) FROM book"));
            Assert.Equal(contagem.GetValueOrDefault(FonteDosMetadados.Pdf), c.Escalar<int>("SELECT count(*) FROM book WHERE meta_source = 'pdf'"));
            Assert.Equal(contagem.GetValueOrDefault(FonteDosMetadados.NomeDoArquivo), c.Escalar<int>("SELECT count(*) FROM book WHERE meta_source = 'filename'"));
            Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM book WHERE meta_source = 'manual'"));
            Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM book WHERE title_sort = '' OR search_key = ''"));
        }

        var listagem = await _ambiente.Consultas.ListarAsync(CancellationToken.None);
        foreach (var livro in listagem)
        {
            using var c = _ambiente.AbrirBanco();
            Assert.Equal(TextoDeBusca.Normalizar(livro.Titulo), c.Escalar<string>("SELECT title_sort FROM book WHERE id = $id", ("$id", livro.Id.Valor.ToString("D"))));
            Assert.Equal(TextoDeBusca.Normalizar(livro.Autor), c.Escalar<string>("SELECT author_sort FROM book WHERE id = $id", ("$id", livro.Id.Valor.ToString("D"))) ?? "");
        }

        _ambiente.AssertConsistente(16); // inclui quick_check e foreign_key_check limpos
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto)); // hash depois
    }

    [FatoSeAmostra]
    public async Task Edicao_manual_de_um_livro_da_amostra_sobrevive_a_reimportar_os_16()
    {
        var importar = _ambiente.Importar();
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            await importar.ExecutarAsync(Path.Combine(_amostra.Pasta, entrada.Nome), CancellationToken.None);
        }

        var alvo = (await _ambiente.Consultas.ListarAsync(CancellationToken.None))[0];
        var editar = new EditarMetadados(_ambiente.Escrita, Microsoft.Extensions.Logging.Abstractions.NullLogger<EditarMetadados>.Instance);
        Assert.True((await editar.ExecutarAsync(alvo.Id, new MetadadosEditaveis("Titulo corrigido a mao", "Autor corrigido"), CancellationToken.None)).Sucesso);

        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var r = await importar.ExecutarAsync(Path.Combine(_amostra.Pasta, entrada.Nome), CancellationToken.None);
            Assert.Equal(DesfechoDaImportacao.Duplicata, r.Valor.Desfecho);
        }

        var depois = await _ambiente.Consultas.ObterAsync(alvo.Id, CancellationToken.None);
        Assert.Equal(("Titulo corrigido a mao", "Autor corrigido", FonteDosMetadados.Manual), (depois!.Titulo, depois.Autor, depois.Fonte));
        _ambiente.AssertConsistente(16);
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }
}
