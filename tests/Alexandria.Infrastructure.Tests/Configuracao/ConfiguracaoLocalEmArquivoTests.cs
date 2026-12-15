using System.Text;
using Alexandria.Application.Configuracao;
using Alexandria.Infrastructure.Configuracao;

namespace Alexandria.Infrastructure.Tests.Configuracao;

/// <summary>IConfiguracaoLocal sobre o config.json (E6-5): campos do ultimo backup, tolerancia a arquivo ruim e atomicidade. Tudo em raiz temporaria.</summary>
public sealed class ConfiguracaoLocalEmArquivoTests
{
    private static (ConfiguracaoLocalEmArquivo Config, string Caminho) Nova(RaizTemporaria raiz)
    {
        Directory.CreateDirectory(raiz.Caminho);
        var caminho = Path.Combine(raiz.Caminho, "config.json");
        return (new ConfiguracaoLocalEmArquivo(new ArquivoDeConfiguracaoLocal(caminho)), caminho);
    }

    [Fact]
    public void Ida_e_volta_dos_campos_do_ultimo_backup_e_da_pasta_lembrada()
    {
        using var raiz = new RaizTemporaria();
        var (config, _) = Nova(raiz);
        var original = new ConfiguracaoLocal
        {
            UltimoBackupEm = new DateTimeOffset(2026, 12, 12, 15, 30, 0, TimeSpan.Zero),
            UltimoBackupNome = "ALEXANDRIA-2026-12-12-1530.alexandria-backup",
            UltimoBackupLivros = 16,
            UltimoBackupComAviso = true,
            PastaDeBackup = @"D:\Backups",
        };

        config.Gravar(original);

        Assert.Equal(original, config.Ler());
    }

    [Fact]
    public void O_json_tem_so_o_nome_do_backup_e_nunca_o_caminho_de_um_PDF()
    {
        using var raiz = new RaizTemporaria();
        var (config, caminho) = Nova(raiz);

        config.Gravar(new ConfiguracaoLocal { UltimoBackupEm = DateTimeOffset.UtcNow, UltimoBackupNome = "x.alexandria-backup", UltimoBackupLivros = 3, PastaDeBackup = raiz.Caminho });

        var json = File.ReadAllText(caminho);
        Assert.Contains("\"ultimoBackupNome\": \"x.alexandria-backup\"", json);
        Assert.DoesNotContain(".pdf", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("livros\\\\", json);
    }

    [Fact]
    public void Arquivo_ausente_volta_ao_padrao()
    {
        using var raiz = new RaizTemporaria();
        var (config, caminho) = Nova(raiz);

        Assert.Equal(ConfiguracaoLocal.Padrao, config.Ler());
        Assert.False(File.Exists(caminho));
    }

    [Theory]
    [InlineData("{ isto nao e json")]
    [InlineData("[1, 2, 3]")]
    [InlineData("\"so um texto\"")]
    [InlineData("")]
    [InlineData("   \r\n  ")]
    public void Arquivo_corrompido_volta_ao_padrao_sem_derrubar_e_o_seguinte_Gravar_funciona(string conteudo)
    {
        using var raiz = new RaizTemporaria();
        var (config, caminho) = Nova(raiz);
        File.WriteAllText(caminho, conteudo);

        var lida = config.Ler();

        Assert.Equal(ConfiguracaoLocal.Padrao, lida);
        config.Gravar(new ConfiguracaoLocal { UltimoBackupNome = "novo.alexandria-backup", UltimoBackupEm = DateTimeOffset.UtcNow });
        Assert.Equal("novo.alexandria-backup", config.Ler().UltimoBackupNome);
    }

    [Fact]
    public void Bytes_invalidos_em_UTF8_guardam_o_arquivo_ao_lado_e_voltam_ao_padrao()
    {
        using var raiz = new RaizTemporaria();
        var (config, caminho) = Nova(raiz);
        File.WriteAllBytes(caminho, [0x7B, 0xFF, 0xFE, 0x7D]);

        Assert.Equal(ConfiguracaoLocal.Padrao, config.Ler());
        Assert.Single(Directory.GetFiles(raiz.Caminho, "config.json.corrompido-*"));
    }

    [Theory]
    [InlineData("\"ultimoBackupNome\": \"..\\\\..\\\\Windows\\\\x.exe\"")]
    [InlineData("\"ultimoBackupNome\": \"D:\\\\pasta\\\\x.alexandria-backup\"")]
    [InlineData("\"ultimoBackupNome\": \"sub/pasta.alexandria-backup\"")]
    [InlineData("\"ultimoBackupNome\": 42")]
    [InlineData("\"ultimoBackupNome\": \"\"")]
    public void Nome_do_ultimo_backup_com_caminho_ou_tipo_errado_e_ignorado(string campo)
    {
        using var raiz = new RaizTemporaria();
        var (config, caminho) = Nova(raiz);
        File.WriteAllText(caminho, "{ " + campo + ", \"ultimoBackupEm\": \"2026-12-12T15:30:00+00:00\" }");

        Assert.Null(config.Ler().UltimoBackupNome);
    }

    [Fact]
    public void Nome_do_ultimo_backup_com_mais_de_255_caracteres_e_ignorado()
    {
        using var raiz = new RaizTemporaria();
        var (config, caminho) = Nova(raiz);
        File.WriteAllText(caminho, "{ \"ultimoBackupNome\": \"" + new string('a', 256) + "\" }");

        Assert.Null(config.Ler().UltimoBackupNome);
    }

    [Theory]
    [InlineData("\"ultimoBackupLivros\": -1")]
    [InlineData("\"ultimoBackupLivros\": \"dez\"")]
    [InlineData("\"ultimoBackupLivros\": 1.5")]
    [InlineData("\"ultimoBackupLivros\": 99999999999")]
    public void Contagem_de_livros_absurda_ou_de_tipo_errado_e_ignorada_e_o_resto_do_arquivo_vale(string campo)
    {
        using var raiz = new RaizTemporaria();
        var (config, caminho) = Nova(raiz);
        File.WriteAllText(caminho, "{ " + campo + ", \"larguraDaJanela\": 1000 }");

        var lida = config.Ler();

        Assert.Null(lida.UltimoBackupLivros);
        Assert.Equal(1000, lida.LarguraDaJanela);
    }

    [Fact]
    public void Config_antigo_so_com_ultimoBackupEm_e_pasta_continua_legivel()
    {
        using var raiz = new RaizTemporaria();
        var (config, caminho) = Nova(raiz);
        File.WriteAllText(caminho, "{ \"ultimoBackupEm\": \"2026-12-08T10:30:00+00:00\", \"pastaDeBackup\": \"D:\\\\Backups\", \"campoNovoDesconhecido\": 1 }", new UTF8Encoding(false));

        var lida = config.Ler();

        Assert.Equal(new DateTimeOffset(2026, 12, 8, 10, 30, 0, TimeSpan.Zero), lida.UltimoBackupEm);
        Assert.Equal(@"D:\Backups", lida.PastaDeBackup);
        Assert.Null(lida.UltimoBackupNome);
        Assert.False(lida.UltimoBackupComAviso);
    }

    [Fact]
    public void Atualizar_le_altera_grava_e_preserva_os_outros_campos()
    {
        using var raiz = new RaizTemporaria();
        var (config, _) = Nova(raiz);
        config.Gravar(new ConfiguracaoLocal { LarguraDaJanela = 1280, AlturaDaJanela = 720, OrdenacaoDaEstante = "author" });

        var nova = config.Atualizar(c => c with { UltimoBackupNome = "a.alexandria-backup", UltimoBackupEm = DateTimeOffset.UtcNow });

        var lida = config.Ler();
        Assert.Equal(nova, lida);
        Assert.Equal(1280, lida.LarguraDaJanela);
        Assert.Equal("author", lida.OrdenacaoDaEstante);
        Assert.Equal("a.alexandria-backup", lida.UltimoBackupNome);
    }

    [Fact]
    public void Gravacao_atomica_nao_deixa_temporario_e_a_falha_do_disco_nao_apaga_o_config_bom()
    {
        using var raiz = new RaizTemporaria();
        var (config, caminho) = Nova(raiz);
        config.Gravar(new ConfiguracaoLocal { LarguraDaJanela = 1000 });
        var antes = File.ReadAllText(caminho);

        // Um arquivo bloqueado na troca (aberto sem compartilhar) faz a gravacao falhar; o config bom continua intacto e sem temporario.
        using (new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var falha = Assert.ThrowsAny<Exception>(() => config.Gravar(new ConfiguracaoLocal { LarguraDaJanela = 2000 }));
            Assert.True(falha is IOException or UnauthorizedAccessException, falha.GetType().Name); // o que o servico de backup sabe tratar
        }

        Assert.Equal(antes, File.ReadAllText(caminho));
        Assert.Equal(caminho, Assert.Single(Directory.GetFiles(raiz.Caminho)));
    }

    [Fact]
    public async Task Atualizacoes_concorrentes_nao_perdem_nenhuma()
    {
        using var raiz = new RaizTemporaria();
        var (config, _) = Nova(raiz);
        config.Gravar(new ConfiguracaoLocal { LarguraDaJanela = 321 });

        await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Task.Run(() =>
            config.Atualizar(c => c with { UltimoBackupLivros = (c.UltimoBackupLivros ?? 0) + 1 }))));

        var lida = config.Ler();
        Assert.Equal(40, lida.UltimoBackupLivros);
        Assert.Equal(321, lida.LarguraDaJanela);
    }

    [Fact]
    public void Argumentos_nulos_sao_defeito()
    {
        using var raiz = new RaizTemporaria();
        var (config, _) = Nova(raiz);

        Assert.Throws<ArgumentNullException>(() => new ConfiguracaoLocalEmArquivo(null!));
        Assert.Throws<ArgumentNullException>(() => config.Gravar(null!));
        Assert.Throws<ArgumentNullException>(() => config.Atualizar(null!));
    }
}
