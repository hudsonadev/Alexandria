using System.Diagnostics;
using Alexandria.Application.Extracao;
using Alexandria.Infrastructure.Tests.Amostra;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Extracao;

/// <summary>
/// Inspecionar nos 16 PDFs reais (somente leitura). Oraculo independente: PdfPig conta as paginas. Registra o tempo de cada
/// inspecao no relatorio do teste (numeros medidos, nao promessa) e confere o SHA-256 dos 16 antes e depois.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class ExtratorAmostraTests
{
    private readonly AmostraFixture _amostra;
    private readonly ITestOutputHelper _saida;

    public ExtratorAmostraTests(AmostraFixture amostra, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    [FatoSeAmostra]
    public async Task Os_16_livros_sao_ok_com_o_total_de_paginas_do_pdfpig_e_a_amostra_fica_intacta()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        var extrator = ExecutaveisDeTeste.ClienteReal();
        var total = Stopwatch.StartNew();
        var tempos = new List<double>();

        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var caminho = Path.Combine(_amostra.Pasta, entrada.Nome);
            int paginasPdfPig;
            string? tituloPdfPig;
            using (var documento = PdfDocument.Open(caminho))
            {
                paginasPdfPig = documento.NumberOfPages;
                tituloPdfPig = documento.Information.Title;
            }

            var cronometro = Stopwatch.StartNew();
            var resultado = await extrator.InspecionarAsync(caminho, CancellationToken.None);
            cronometro.Stop();

            Assert.True(resultado.Sucesso, $"{entrada.Nome}: {(resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor)}");
            var inspecao = resultado.Valor;
            Assert.Equal(ClasseDoPdf.Ok, inspecao.Classe);
            Assert.Equal(paginasPdfPig, inspecao.TotalPaginas);
            Assert.True(inspecao.TemTexto, entrada.Nome + " tem camada de texto");
            if (!string.IsNullOrWhiteSpace(tituloPdfPig))
            {
                Assert.Equal(tituloPdfPig.Trim(), inspecao.Metadados?.Titulo?.Trim());
            }

            tempos.Add(cronometro.Elapsed.TotalMilliseconds);
            _saida.WriteLine($"INSPECIONAR {entrada.Nome,-45} {inspecao.TotalPaginas,5} pag  {cronometro.Elapsed.TotalMilliseconds,7:F0} ms  titulo={(string.IsNullOrWhiteSpace(inspecao.Metadados?.Titulo) ? "(nenhum)" : "sim")} autor={(string.IsNullOrWhiteSpace(inspecao.Metadados?.Autor) ? "(nenhum)" : "sim")}");
        }

        tempos.Sort();
        _saida.WriteLine($"INSPECIONAR resumo: {tempos.Count} livros em {total.Elapsed.TotalMilliseconds:F0} ms; minimo {tempos[0]:F0} ms, mediana {tempos[tempos.Count / 2]:F0} ms, maximo {tempos[^1]:F0} ms");
        Assert.Equal(16, tempos.Count);
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }
}
