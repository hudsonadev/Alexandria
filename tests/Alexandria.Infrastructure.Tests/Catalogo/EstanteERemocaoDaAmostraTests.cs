using System.Security.Cryptography;
using Alexandria.Application.Catalogo;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Amostra;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>
/// Importa os 16 PDFs reais da amostra (somente leitura: copiados para uma raiz temporaria; a Lixeira e a falsa), consulta a
/// Estante e remove nos dois modos. Nenhum titulo ou autor real vai para o codigo: as buscas usam o que o proprio banco devolve.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class EstanteERemocaoDaAmostraTests : IDisposable
{
    private readonly AmostraFixture _amostra;
    private readonly ITestOutputHelper _saida;
    private readonly AmbienteDeImportacao _ambiente = new();

    public EstanteERemocaoDaAmostraTests(AmostraFixture amostra, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    public void Dispose() => _ambiente.Dispose();

    private async Task ImportarOs16()
    {
        var importar = _ambiente.Importar();
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var resultado = await importar.ExecutarAsync(Path.Combine(_amostra.Pasta, entrada.Nome), CancellationToken.None);
            Assert.True(resultado.Sucesso, entrada.Nome);
        }
    }

    private async Task<IReadOnlyList<LivroResumo>> Listar(ConsultaLivros? consulta = null) =>
        (await _ambiente.Consultas.ListarResumosAsync(consulta ?? ConsultaLivros.Padrao, CancellationToken.None));

    [FatoSeAmostra]
    public async Task Os_16_livros_aparecem_na_estante_sao_achados_por_titulo_ordenam_e_paginam()
    {
        await ImportarOs16();

        var todos = await Listar();
        Assert.Equal(16, todos.Count);
        Assert.Equal(16, await _ambiente.Consultas.ContarAsync(CancellationToken.None));
        Assert.All(todos, l => Assert.Null(l.PaginaAtual));
        Assert.Null(await _ambiente.Consultas.ObterUltimoLidoAsync(CancellationToken.None));

        // Cada livro e achado pelo proprio titulo (como esta, em maiusculas e sem acento) e pela primeira palavra.
        foreach (var livro in todos)
        {
            foreach (var texto in new[] { livro.Titulo, livro.Titulo.ToUpperInvariant(), TextoDeBusca.Normalizar(livro.Titulo), livro.Titulo.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0] })
            {
                var achados = await Listar(new ConsultaLivros { Texto = texto });
                Assert.Contains(livro.Id, achados.Select(a => a.Id));
                Assert.Equal(achados.Count, await _ambiente.Consultas.ContarCorrespondentesAsync(texto, CancellationToken.None));
            }
        }

        Assert.Empty(await Listar(new ConsultaLivros { Texto = "zzqxjkw" }));

        var porTitulo = await Listar(new ConsultaLivros { Campo = CampoDeOrdenacao.Titulo, Direcao = DirecaoDaOrdenacao.Crescente });
        var chaves = porTitulo.Select(l => TextoDeBusca.Normalizar(l.Titulo)).ToList();
        Assert.Equal(chaves.Order(StringComparer.Ordinal), chaves);
        var porImportacao = await Listar(new ConsultaLivros { Campo = CampoDeOrdenacao.ImportadoEm, Direcao = DirecaoDaOrdenacao.Crescente });
        Assert.Equal(porImportacao.Select(l => l.ImportadoEm).Order(), porImportacao.Select(l => l.ImportadoEm));
        Assert.Equal(todos.Select(l => l.Id.Valor).Order(), porTitulo.Select(l => l.Id.Valor).Order());

        var paginas = new List<LivroId>();
        for (var deslocamento = 0; deslocamento < 16; deslocamento += 5)
        {
            paginas.AddRange((await Listar(new ConsultaLivros { Campo = CampoDeOrdenacao.Titulo, Direcao = DirecaoDaOrdenacao.Crescente, Limite = 5, Deslocamento = deslocamento })).Select(l => l.Id));
        }

        Assert.Equal(porTitulo.Select(l => l.Id), paginas);
        _ambiente.AssertConsistente(16);
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    [FatoSeAmostra]
    public async Task Remover_os_16_nos_dois_modos_deixa_o_banco_integro_a_lixeira_com_os_arquivos_certos_e_a_amostra_intacta()
    {
        await ImportarOs16();
        var livros = await Listar(new ConsultaLivros { Campo = CampoDeOrdenacao.ImportadoEm, Direcao = DirecaoDaOrdenacao.Crescente });
        var completos = new List<Livro>();
        foreach (var resumo in livros)
        {
            completos.Add((await _ambiente.Consultas.ObterAsync(resumo.Id, CancellationToken.None))!);
        }

        var comAnotacoes = _ambiente.SemearDependentes(completos[0], destaques: 3, notasSoltas: 1, marcadores: 2, paginas: 2);
        _ambiente.SemearDependentes(completos[8], destaques: 2, notasSoltas: 0, marcadores: 1, paginas: 1);

        var remocao = _ambiente.Remover();
        var primeiro = await remocao.ExecutarAsync(completos[0].Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);
        Assert.Equal(comAnotacoes.Contagem, primeiro.Valor.Contagem);
        for (var i = 1; i < 8; i++)
        {
            Assert.True((await remocao.ExecutarAsync(completos[i].Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None)).Sucesso);
        }

        Assert.Empty(_ambiente.Disco.Lixeira.Itens);
        foreach (var removido in completos.Take(8))
        {
            Assert.True(File.Exists(_ambiente.Armazenamento.ResolverCaminho(removido.ArquivoRelativo).Valor)); // D2: PDFs ficam
        }

        for (var i = 8; i < 16; i++)
        {
            var r = await remocao.ExecutarAsync(completos[i].Id, ModoRemocao.ApagarTambemOPdf, CancellationToken.None);
            Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor);
            Assert.Equal(DestinoDoPdf.EnviadoParaLixeira, r.Valor.Pdf);
        }

        Assert.Equal(0, await _ambiente.Consultas.ContarAsync(CancellationToken.None));
        Assert.True((await _ambiente.Estante().ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor.EstanteVazia);

        // A lixeira recebeu exatamente os 8 PDFs do segundo grupo, identicos aos da amostra (movidos, nunca apagados).
        var hashesNaLixeira = _ambiente.Disco.Lixeira.Itens.Select(i => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(i)))).Order(StringComparer.Ordinal);
        Assert.Equal(completos.Skip(8).Select(l => l.Hash.Hex).Order(StringComparer.Ordinal), hashesNaLixeira);
        Assert.All(_amostra.Manifesto.Arquivos, a => Assert.Contains(a.Sha256, completos.Select(l => l.Hash.Hex)));

        // Sobram so os 8 PDFs orfaos do primeiro grupo, e o banco nao guarda mais nada.
        Assert.Equal(8, _ambiente.PdfsGerenciados().Length);
        using (var c = _ambiente.AbrirBanco())
        {
            Assert.Empty(VerificadorDeBanco.QuickCheck(c));
            Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
            Assert.Empty(VerificadorDeBanco.IndiceFts(c));
            foreach (var tabela in new[] { "book", "book_file", "reading_progress", "bookmark", "highlight", "note", "document_page" })
            {
                Assert.Equal(0, c.Escalar<int>($"SELECT count(*) FROM {tabela}"));
            }
        }

        Assert.Empty(_ambiente.Disco.ArquivosDeStaging());
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        _saida.WriteLine("16 livros removidos: 8 so da biblioteca (PDFs ficaram), 8 enviados para a Lixeira falsa.");
    }
}
