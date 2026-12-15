using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

public sealed class PastasDoAplicativoTests
{
    [Fact]
    public void Caminhos_derivam_da_raiz_injetada_conforme_o_ARCHITECTURE_5_1()
    {
        using var raiz = new RaizTemporaria();

        var pastas = new PastasDoAplicativo(raiz.Caminho);

        Assert.Equal(raiz.Caminho, pastas.Raiz);
        Assert.Equal(Path.Combine(raiz.Caminho, "config.json"), pastas.ArquivoDeConfiguracao);
        Assert.Equal(Path.Combine(raiz.Caminho, "dados"), pastas.Dados);
        Assert.Equal(Path.Combine(raiz.Caminho, "dados", "alexandria.db"), pastas.ArquivoDoBanco);
        Assert.Equal(Path.Combine(raiz.Caminho, "dados", "livros"), pastas.Livros);
        Assert.Equal(Path.Combine(raiz.Caminho, "logs"), pastas.Logs);
        Assert.Equal(Path.Combine(raiz.Caminho, "temp"), pastas.Temporaria);
    }

    [Fact]
    public void GarantirCriadas_cria_as_pastas_e_e_idempotente()
    {
        using var raiz = new RaizTemporaria();
        var pastas = new PastasDoAplicativo(raiz.Caminho);

        pastas.GarantirCriadas();
        pastas.GarantirCriadas();

        Assert.True(Directory.Exists(pastas.Dados));
        Assert.True(Directory.Exists(pastas.Livros));
        Assert.True(Directory.Exists(pastas.Logs));
        Assert.True(Directory.Exists(pastas.Temporaria));
    }

    [Fact]
    public void GarantirCriadas_preserva_o_conteudo_existente()
    {
        using var raiz = new RaizTemporaria();
        var pastas = new PastasDoAplicativo(raiz.Caminho);
        pastas.GarantirCriadas();
        var arquivo = Path.Combine(pastas.Dados, "alexandria.db");
        File.WriteAllText(arquivo, "conteudo");

        pastas.GarantirCriadas();

        Assert.Equal("conteudo", File.ReadAllText(arquivo));
    }

    [Fact]
    public void Raiz_relativa_ou_vazia_e_recusada()
    {
        Assert.Throws<ArgumentException>(() => new PastasDoAplicativo(""));
        Assert.Throws<ArgumentException>(() => new PastasDoAplicativo("dados-relativos"));
        Assert.Throws<ArgumentException>(() => new PastasDoAplicativo(@"..\fora"));
    }

    [Fact]
    public void Raiz_com_segmento_de_subida_e_recusada()
    {
        using var raiz = new RaizTemporaria();

        Assert.Throws<ArgumentException>(() => new PastasDoAplicativo(Path.Combine(raiz.Caminho, "..", "fora")));
    }

    [Fact]
    public void Arquivo_no_lugar_de_uma_pasta_falha_com_mensagem_sem_caminho()
    {
        using var raiz = new RaizTemporaria();
        Directory.CreateDirectory(raiz.Caminho);
        File.WriteAllText(Path.Combine(raiz.Caminho, "dados"), "intruso");
        var pastas = new PastasDoAplicativo(raiz.Caminho);

        var falha = Assert.Throws<InvalidOperationException>(pastas.GarantirCriadas);

        Assert.DoesNotContain(raiz.Caminho, falha.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("intruso", File.ReadAllText(Path.Combine(raiz.Caminho, "dados")));
    }

    [Fact]
    public void Padrao_fica_em_LocalAppData_ALEXANDRIA()
    {
        var esperado = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ALEXANDRIA");

        Assert.Equal(esperado, PastasDoAplicativo.Padrao().Raiz);
    }
}
