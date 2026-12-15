using System.Diagnostics;
using Alexandria.Application.Catalogo;
using Alexandria.Domain;
using Alexandria.Infrastructure.Tests.Amostra;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>
/// Importa os 16 PDFs reais da amostra (somente leitura: copiados so para uma raiz temporaria) e confere hash (do manifesto
/// versionado) e paginas (PdfPig, independente do codigo testado). Registra o tempo no relatorio do teste.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class ImportacaoDaAmostraTests : IDisposable
{
    private readonly AmostraFixture _amostra;
    private readonly ITestOutputHelper _saida;
    private readonly AmbienteDeImportacao _ambiente = new();

    public ImportacaoDaAmostraTests(AmostraFixture amostra, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    public void Dispose() => _ambiente.Dispose();

    [FatoSeAmostra]
    public async Task Os_16_livros_entram_com_paginas_e_hash_corretos_a_listagem_os_mostra_e_a_amostra_fica_intacta()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        var importar = _ambiente.Importar();
        var tempos = new List<double>();
        var total = Stopwatch.StartNew();

        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var caminho = Path.Combine(_amostra.Pasta, entrada.Nome);
            int paginasPdfPig;
            using (var documento = PdfDocument.Open(caminho))
            {
                paginasPdfPig = documento.NumberOfPages;
            }

            var cronometro = Stopwatch.StartNew();
            var resultado = await importar.ExecutarAsync(caminho, CancellationToken.None);
            cronometro.Stop();

            Assert.True(resultado.Sucesso, $"{entrada.Nome}: {(resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor)}");
            Assert.Equal(DesfechoDaImportacao.Importado, resultado.Valor.Desfecho);
            Assert.Equal(entrada.Sha256, resultado.Valor.Livro.Hash.Hex);
            Assert.Equal(paginasPdfPig, resultado.Valor.Livro.TotalPaginas);
            tempos.Add(cronometro.Elapsed.TotalMilliseconds);
            _saida.WriteLine($"IMPORTAR {entrada.Nome,-45} {resultado.Valor.Livro.TotalPaginas,5} pag  {entrada.Tamanho / 1024.0 / 1024.0,5:F1} MB  {cronometro.Elapsed.TotalMilliseconds,7:F0} ms");
        }

        total.Stop();
        tempos.Sort();
        _saida.WriteLine($"IMPORTAR resumo: {tempos.Count} livros em {total.Elapsed.TotalMilliseconds:F0} ms; minimo {tempos[0]:F0} ms, mediana {tempos[tempos.Count / 2]:F0} ms, maximo {tempos[^1]:F0} ms");

        var listagem = await _ambiente.Consultas.ListarAsync(CancellationToken.None);
        Assert.Equal(16, listagem.Count);
        Assert.Equal(
            _amostra.Manifesto.Arquivos.Select(a => a.Sha256).Order(StringComparer.Ordinal),
            listagem.Select(l => l.Hash.Hex).Order(StringComparer.Ordinal));
        Assert.All(listagem, l => Assert.Equal(SituacaoTexto.NaoIndexado, l.SituacaoTexto));
        _ambiente.AssertConsistente(16);

        // Cada PDF gerenciado e identico byte a byte (hash) ao da amostra.
        foreach (var livro in listagem)
        {
            var gerenciado = _ambiente.Armazenamento.ResolverCaminho(livro.ArquivoRelativo).Valor;
            Assert.Equal(livro.Hash.Hex, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(gerenciado))));
        }

        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    [FatoSeAmostra]
    public async Task Reimportar_os_16_e_tudo_duplicata_sem_nenhum_arquivo_novo()
    {
        var importar = _ambiente.Importar();
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            await importar.ExecutarAsync(Path.Combine(_amostra.Pasta, entrada.Nome), CancellationToken.None);
        }

        var cronometro = Stopwatch.StartNew();
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var resultado = await importar.ExecutarAsync(Path.Combine(_amostra.Pasta, entrada.Nome), CancellationToken.None);

            Assert.Equal(DesfechoDaImportacao.Duplicata, resultado.Valor.Desfecho);
            Assert.Equal(entrada.Sha256, resultado.Valor.Livro.Hash.Hex);
        }

        _saida.WriteLine($"DUPLICATAS: 16 detectadas em {cronometro.Elapsed.TotalMilliseconds:F0} ms");
        _ambiente.AssertConsistente(16);
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }
}
