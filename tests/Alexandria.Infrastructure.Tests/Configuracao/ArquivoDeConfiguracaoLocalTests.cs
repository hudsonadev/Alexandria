using System.Text;
using Alexandria.Application.Configuracao;
using Alexandria.Infrastructure.Configuracao;

namespace Alexandria.Infrastructure.Tests.Configuracao;

public sealed class ArquivoDeConfiguracaoLocalTests
{
    private static ArquivoDeConfiguracaoLocal Novo(RaizTemporaria raiz)
    {
        Directory.CreateDirectory(raiz.Caminho);
        return new ArquivoDeConfiguracaoLocal(Path.Combine(raiz.Caminho, "config.json"));
    }

    [Fact]
    public void Arquivo_ausente_devolve_o_padrao_sem_criar_arquivo()
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);

        var lida = config.Ler();

        Assert.Equal(ConfiguracaoLocal.Padrao, lida);
        Assert.False(File.Exists(Path.Combine(raiz.Caminho, "config.json")));
    }

    [Fact]
    public void Gravar_e_ler_preserva_os_valores()
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);
        var original = new ConfiguracaoLocal
        {
            UltimoBackupEm = new DateTimeOffset(2026, 12, 8, 10, 30, 0, TimeSpan.Zero),
            PastaDeBackup = @"D:\Backups",
            LarguraDaJanela = 1280,
            AlturaDaJanela = 800,
            OrdenacaoDaEstante = "author",
            LogDeDepuracao = true,
        };

        config.Gravar(original);

        Assert.Equal(original, config.Ler());
    }

    [Fact]
    public void Gravar_nao_deixa_arquivo_temporario_e_sobrescreve()
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);

        config.Gravar(new ConfiguracaoLocal { LarguraDaJanela = 1000 });
        config.Gravar(new ConfiguracaoLocal { LarguraDaJanela = 1100 });

        Assert.Equal(1100, config.Ler().LarguraDaJanela);
        Assert.Equal(Path.Combine(raiz.Caminho, "config.json"), Assert.Single(Directory.GetFiles(raiz.Caminho)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ isto nao e json")]
    [InlineData("[1,2,3]")]
    [InlineData("null")]
    [InlineData("\"texto\"")]
    public void Arquivo_vazio_ou_corrompido_devolve_o_padrao(string conteudo)
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);
        File.WriteAllText(Path.Combine(raiz.Caminho, "config.json"), conteudo);

        Assert.Equal(ConfiguracaoLocal.Padrao, config.Ler());
    }

    [Fact]
    public void Arquivo_binario_devolve_o_padrao()
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);
        File.WriteAllBytes(Path.Combine(raiz.Caminho, "config.json"), [0xFF, 0xFE, 0x00, 0x01, 0x80]);

        Assert.Equal(ConfiguracaoLocal.Padrao, config.Ler());
    }

    [Fact]
    public void Arquivo_corrompido_e_guardado_ao_lado_e_o_proximo_gravar_funciona()
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);
        var caminho = Path.Combine(raiz.Caminho, "config.json");
        File.WriteAllText(caminho, "{ quebrado");

        config.Ler();
        config.Gravar(new ConfiguracaoLocal { LarguraDaJanela = 900 });

        Assert.Equal(900, config.Ler().LarguraDaJanela);
        Assert.Single(Directory.GetFiles(raiz.Caminho, "config.json.corrompido-*"));
    }

    [Fact]
    public void Campo_desconhecido_e_ignorado_e_os_conhecidos_sao_lidos()
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);
        File.WriteAllText(Path.Combine(raiz.Caminho, "config.json"),
            """{ "larguraDaJanela": 1111, "campoDeUmaVersaoFutura": { "x": [1, 2] }, "outro": 5 }""");

        var lida = config.Ler();

        Assert.Equal(1111, lida.LarguraDaJanela);
        Assert.Null(lida.PastaDeBackup);
    }

    [Fact]
    public void Campo_com_tipo_errado_nao_derruba_a_leitura_e_os_outros_sobrevivem()
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);
        File.WriteAllText(Path.Combine(raiz.Caminho, "config.json"),
            """{ "larguraDaJanela": "larga", "alturaDaJanela": 700, "ultimoBackupEm": "ontem" }""");

        var lida = config.Ler();

        Assert.Null(lida.LarguraDaJanela);
        Assert.Equal(700, lida.AlturaDaJanela);
        Assert.Null(lida.UltimoBackupEm);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(99999)]
    public void Tamanho_de_janela_fora_da_faixa_vira_nulo(int valor)
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);
        File.WriteAllText(Path.Combine(raiz.Caminho, "config.json"),
            $$"""{ "larguraDaJanela": {{valor}}, "alturaDaJanela": {{valor}} }""");

        var lida = config.Ler();

        Assert.Null(lida.LarguraDaJanela);
        Assert.Null(lida.AlturaDaJanela);
    }

    [Fact]
    public void Arquivo_com_BOM_e_lido()
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);
        File.WriteAllText(Path.Combine(raiz.Caminho, "config.json"), """{ "larguraDaJanela": 1500 }""", new UTF8Encoding(true));

        Assert.Equal(1500, config.Ler().LarguraDaJanela);
    }

    [Fact]
    public void Pasta_de_backup_com_texto_vazio_vira_nula()
    {
        using var raiz = new RaizTemporaria();
        var config = Novo(raiz);
        File.WriteAllText(Path.Combine(raiz.Caminho, "config.json"), """{ "pastaDeBackup": "  " }""");

        Assert.Null(config.Ler().PastaDeBackup);
    }
}
