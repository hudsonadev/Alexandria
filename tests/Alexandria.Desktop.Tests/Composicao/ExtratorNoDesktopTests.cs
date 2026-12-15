using System.Text;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Configuracao;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Desktop.Composicao;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Configuracao;
using Alexandria.Infrastructure.Extracao;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Logs;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Extensions.DependencyInjection;

namespace Alexandria.Desktop.Tests.Composicao;

/// <summary>E2-3: o Extractor vai para extractor\ ao lado do exe do app e o conteiner entrega a importacao pronta.</summary>
public sealed class ExtratorNoDesktopTests
{
    [Fact]
    public void Caminho_padrao_do_extrator_e_a_pasta_extractor_ao_lado_do_exe()
    {
        Assert.Equal(@"C:\app\extractor\Alexandria.Extractor.exe", CaminhoDoExtrator.Padrao(@"C:\app"));
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "extractor", "Alexandria.Extractor.exe"), CaminhoDoExtrator.Padrao());
    }

    [Fact]
    public void O_build_do_Desktop_copia_o_Extractor_e_o_PDFium_nativo_para_extractor_e_nao_polui_a_pasta_do_app()
    {
        var pasta = PastaDeSaidaDoDesktop();

        Assert.True(File.Exists(Path.Combine(pasta, "extractor", "Alexandria.Extractor.exe")));
        Assert.True(File.Exists(Path.Combine(pasta, "extractor", "Alexandria.Extractor.runtimeconfig.json")));
        Assert.True(File.Exists(Path.Combine(pasta, "extractor", "pdfium.dll")));
        Assert.True(File.Exists(Path.Combine(pasta, "extractor", "PDFiumCore.dll")));
        // O app nao carrega o PDFium: nada dele na pasta do exe do app (ARCHITECTURE 7a, nota 2).
        Assert.False(File.Exists(Path.Combine(pasta, "pdfium.dll")));
        Assert.False(File.Exists(Path.Combine(pasta, "PDFiumCore.dll")));
        Assert.False(File.Exists(Path.Combine(pasta, "Alexandria.Extractor.exe")));
    }

    [Fact]
    public async Task O_conteiner_entrega_a_importacao_funcionando_de_ponta_a_ponta_com_o_Extractor_copiado_pelo_build()
    {
        using var raiz = new RaizTemporaria();
        var pastas = new PastasDoAplicativo(raiz.Caminho);
        pastas.GarantirCriadas();
        using var instancia = InstanciaUnica.Adquirir(RaizTemporaria.NovoIdentificador());
        using var log = FabricaDeLog.Criar(pastas.Logs);
        var contexto = new ContextoDePartida(
            instancia, pastas, new ArquivoDeConfiguracaoLocal(pastas.ArquivoDeConfiguracao), ConfiguracaoLocal.Padrao,
            FabricaDeLog.ComoFabricaDeLoggers(log), new AvisoGravador(), new WebView2Falso("1"), "1.0.0");
        var servicos = new ServiceCollection();
        RegistroDeServicos.Registrar(servicos, contexto);
        // Os testes rodam em outra pasta: aponta o extrator para o que o build do Desktop copiou.
        servicos.AddSingleton<IExtratorTexto>(_ => new ExtratorEmProcessoSeparado(
            new OpcoesDoExtrator(CaminhoDoExtrator.Padrao(PastaDeSaidaDoDesktop()))));
        using var provedor = servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        BancoMigrado(provedor);
        var origem = Path.Combine(raiz.Caminho, "livro.pdf");
        Directory.CreateDirectory(raiz.Caminho);
        await File.WriteAllBytesAsync(origem, PdfDeUmaPagina());
        var importar = provedor.GetRequiredService<IImportarUmLivro>();

        var primeira = await importar.ExecutarAsync(origem, CancellationToken.None);
        var segunda = await importar.ExecutarAsync(origem, CancellationToken.None);

        Assert.True(primeira.Sucesso, primeira.Sucesso ? "" : primeira.Erro.Codigo.Valor);
        Assert.Equal(DesfechoDaImportacao.Importado, primeira.Valor.Desfecho);
        Assert.Equal(1, primeira.Valor.Livro.TotalPaginas);
        Assert.Equal("Livro", primeira.Valor.Livro.Titulo);
        Assert.Equal(DesfechoDaImportacao.Duplicata, segunda.Valor.Desfecho);
        Assert.Equal(1, await provedor.GetRequiredService<Alexandria.Application.Persistencia.IConsultasDeLivros>().ContarAsync(CancellationToken.None));
        Assert.True(provedor.GetRequiredService<Alexandria.Application.Armazenamento.IArmazenamentoArquivos>().Existe(primeira.Valor.Livro.ArquivoRelativo));
    }

    [Fact]
    public async Task O_conteiner_importa_e_indexa_o_texto_no_mesmo_passo_e_entrega_o_caso_de_uso_de_reindexar()
    {
        using var raiz = new RaizTemporaria();
        var pastas = new PastasDoAplicativo(raiz.Caminho);
        pastas.GarantirCriadas();
        using var instancia = InstanciaUnica.Adquirir(RaizTemporaria.NovoIdentificador());
        using var log = FabricaDeLog.Criar(pastas.Logs);
        var contexto = new ContextoDePartida(
            instancia, pastas, new ArquivoDeConfiguracaoLocal(pastas.ArquivoDeConfiguracao), ConfiguracaoLocal.Padrao,
            FabricaDeLog.ComoFabricaDeLoggers(log), new AvisoGravador(), new WebView2Falso("1"), "1.0.0");
        var servicos = new ServiceCollection();
        RegistroDeServicos.Registrar(servicos, contexto);
        // Os testes rodam em outra pasta: o mesmo worker real, copiado pelo build do Desktop, serve de inspetor e de extrator de paginas.
        var extrator = new ExtratorEmProcessoSeparado(new OpcoesDoExtrator(CaminhoDoExtrator.Padrao(PastaDeSaidaDoDesktop())));
        servicos.AddSingleton<IExtratorTexto>(extrator);
        servicos.AddSingleton<IExtratorDePaginas>(extrator);
        using var provedor = servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        BancoMigrado(provedor);
        var origem = Path.Combine(raiz.Caminho, "livro.pdf");
        Directory.CreateDirectory(raiz.Caminho);
        await File.WriteAllBytesAsync(origem, PdfDeUmaPagina());

        var importacao = await provedor.GetRequiredService<IImportarUmLivro>().ExecutarAsync(origem, CancellationToken.None);

        Assert.True(importacao.Sucesso, importacao.Sucesso ? "" : importacao.Erro.Codigo.Valor);
        // A pagina do PDF de teste e em branco: texto inexistente e uma situacao, nao um erro.
        Assert.Equal(SituacaoTexto.SemCamadaDeTexto, importacao.Valor.Livro.SituacaoTexto);
        var reindexacao = await provedor.GetRequiredService<IExtrairEIndexarLivro>().ExecutarAsync(importacao.Valor.Livro.Id, null, CancellationToken.None);
        Assert.True(reindexacao.Sucesso, reindexacao.Sucesso ? "" : reindexacao.Erro.Codigo.Valor);
        Assert.Equal(SituacaoTexto.SemCamadaDeTexto, reindexacao.Valor.Situacao);
        var listagem = await provedor.GetRequiredService<Alexandria.Application.Persistencia.IConsultasDeLivros>().ListarAsync(CancellationToken.None);
        Assert.Equal(SituacaoTexto.SemCamadaDeTexto, Assert.Single(listagem).SituacaoTexto);
    }

    [Fact]
    public async Task Sem_o_Extractor_ao_lado_do_exe_a_importacao_falha_com_erro_tipado_e_nada_entra()
    {
        using var raiz = new RaizTemporaria();
        var pastas = new PastasDoAplicativo(raiz.Caminho);
        pastas.GarantirCriadas();
        using var instancia = InstanciaUnica.Adquirir(RaizTemporaria.NovoIdentificador());
        using var log = FabricaDeLog.Criar(pastas.Logs);
        var contexto = new ContextoDePartida(
            instancia, pastas, new ArquivoDeConfiguracaoLocal(pastas.ArquivoDeConfiguracao), ConfiguracaoLocal.Padrao,
            FabricaDeLog.ComoFabricaDeLoggers(log), new AvisoGravador(), new WebView2Falso("1"), "1.0.0");
        var servicos = new ServiceCollection();
        RegistroDeServicos.Registrar(servicos, contexto);
        using var provedor = servicos.BuildServiceProvider();
        BancoMigrado(provedor);
        var origem = Path.Combine(raiz.Caminho, "livro.pdf");
        await File.WriteAllBytesAsync(origem, PdfDeUmaPagina());

        // Nos testes AppContext.BaseDirectory nao tem extractor\: e exatamente o cenario "pasta faltando".
        var resultado = await provedor.GetRequiredService<IImportarUmLivro>().ExecutarAsync(origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Extracao.ExtratorIndisponivel, resultado.Erro.Codigo);
        Assert.Empty(Directory.GetFiles(pastas.Temporaria));
        Assert.Empty(Directory.GetFiles(pastas.Livros, "*", SearchOption.AllDirectories));
    }

    private static void BancoMigrado(ServiceProvider provedor) => provedor.GetRequiredService<MigradorDeBanco>().Migrar();

    /// <summary>src\Alexandria.Desktop\bin\&lt;cfg&gt;\&lt;tfm&gt;\ correspondente a esta execucao de testes.</summary>
    private static string PastaDeSaidaDoDesktop()
    {
        var teste = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var tfm = Path.GetFileName(teste);
        var configuracao = Path.GetFileName(Path.GetDirectoryName(teste))!;
        for (var dir = new DirectoryInfo(teste); dir is not null; dir = dir.Parent)
        {
            var candidato = Path.Combine(dir.FullName, "src", "Alexandria.Desktop", "bin", configuracao, tfm);
            if (Directory.Exists(candidato))
            {
                return candidato;
            }
        }

        throw new DirectoryNotFoundException("Saida do Desktop nao encontrada para " + AppContext.BaseDirectory);
    }

    /// <summary>PDF minimo de uma pagina em branco, sem xref (o PDFium reconstroi a tabela).</summary>
    private static byte[] PdfDeUmaPagina() => Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n" +
        "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n" +
        "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>\nendobj\n" +
        "trailer\n<< /Root 1 0 R /Size 4 >>\n%%EOF\n");
}
