using System.Text;

namespace Alexandria.Infrastructure.Tests.Amostra;

/// <summary>
/// Prova que a guarda de hash falha de verdade. Toda mutacao acontece em copia sintetica
/// numa pasta temporaria; a amostra real (livros/) nunca e aberta para escrita.
/// </summary>
public sealed class GuardaDaAmostraTests
{
    private static (string Pasta, ManifestoDaAmostra Manifesto) CriarAmostraSintetica(RaizTemporaria raiz, int quantidade = 4)
    {
        Directory.CreateDirectory(raiz.Caminho);
        var entradas = new List<EntradaDoManifesto>();
        for (var i = 0; i < quantidade; i++)
        {
            var nome = $"livro-{i}.pdf";
            var caminho = Path.Combine(raiz.Caminho, nome);
            File.WriteAllBytes(caminho, Encoding.ASCII.GetBytes($"%PDF-1.4 conteudo sintetico {i} " + new string('x', 100 + i)));
            entradas.Add(new EntradaDoManifesto(nome, new FileInfo(caminho).Length, GuardaDaAmostra.CalcularSha256(caminho)));
        }
        return (raiz.Caminho, new ManifestoDaAmostra(1, entradas));
    }

    [Fact]
    public void Pasta_intacta_nao_tem_divergencias()
    {
        using var raiz = new RaizTemporaria();
        var (pasta, manifesto) = CriarAmostraSintetica(raiz);

        Assert.Empty(GuardaDaAmostra.Conferir(pasta, manifesto));
    }

    [Fact]
    public void Um_byte_alterado_com_mesmo_tamanho_e_detectado_pelo_hash()
    {
        using var raiz = new RaizTemporaria();
        var (pasta, manifesto) = CriarAmostraSintetica(raiz);
        var alvo = Path.Combine(pasta, "livro-2.pdf");
        var bytes = File.ReadAllBytes(alvo);
        bytes[^1] ^= 0x01;
        File.WriteAllBytes(alvo, bytes);

        var divergencia = Assert.Single(GuardaDaAmostra.Conferir(pasta, manifesto));

        Assert.Equal("livro-2.pdf", divergencia.Nome);
        Assert.Equal(TipoDeDivergencia.HashDiferente, divergencia.Tipo);
    }

    [Fact]
    public void Arquivo_com_tamanho_diferente_e_apontado()
    {
        using var raiz = new RaizTemporaria();
        var (pasta, manifesto) = CriarAmostraSintetica(raiz);
        File.AppendAllText(Path.Combine(pasta, "livro-0.pdf"), "x");

        var divergencia = Assert.Single(GuardaDaAmostra.Conferir(pasta, manifesto));

        Assert.Equal(TipoDeDivergencia.TamanhoDiferente, divergencia.Tipo);
    }

    [Fact]
    public void Arquivo_removido_e_apontado()
    {
        using var raiz = new RaizTemporaria();
        var (pasta, manifesto) = CriarAmostraSintetica(raiz);
        File.Delete(Path.Combine(pasta, "livro-1.pdf"));

        var divergencia = Assert.Single(GuardaDaAmostra.Conferir(pasta, manifesto));

        Assert.Equal(TipoDeDivergencia.Ausente, divergencia.Tipo);
    }

    [Fact]
    public void Arquivo_extra_na_pasta_nao_e_divergencia()
    {
        using var raiz = new RaizTemporaria();
        var (pasta, manifesto) = CriarAmostraSintetica(raiz);
        File.WriteAllText(Path.Combine(pasta, "novo-livro-do-gestor.pdf"), "%PDF-1.4");

        Assert.Empty(GuardaDaAmostra.Conferir(pasta, manifesto));
    }

    [Fact]
    public void Conferir_nao_modifica_os_arquivos()
    {
        using var raiz = new RaizTemporaria();
        var (pasta, manifesto) = CriarAmostraSintetica(raiz);
        var antes = Directory.GetFiles(pasta).ToDictionary(f => f, File.GetLastWriteTimeUtc);

        GuardaDaAmostra.Conferir(pasta, manifesto);

        foreach (var (arquivo, instante) in antes)
            Assert.Equal(instante, File.GetLastWriteTimeUtc(arquivo));
    }

    [Fact]
    public async Task Fixture_falha_na_inicializacao_se_a_amostra_ja_estava_alterada()
    {
        using var raiz = new RaizTemporaria();
        var (pasta, manifesto) = CriarAmostraSintetica(raiz);
        File.AppendAllText(Path.Combine(pasta, "livro-3.pdf"), "adulterado");
        var fixture = new AmostraFixture(pasta, manifesto);

        var erro = await Assert.ThrowsAsync<AmostraAlteradaException>(() => fixture.InitializeAsync());

        Assert.Contains("livro-3.pdf", erro.Message);
        Assert.Contains("antes", erro.Message);
    }

    [Fact]
    public async Task Fixture_falha_ao_encerrar_se_a_amostra_mudou_durante_a_suite()
    {
        using var raiz = new RaizTemporaria();
        var (pasta, manifesto) = CriarAmostraSintetica(raiz);
        var fixture = new AmostraFixture(pasta, manifesto);
        await fixture.InitializeAsync(); // antes: intacta, nao lanca

        var alvo = Path.Combine(pasta, "livro-0.pdf");
        var bytes = File.ReadAllBytes(alvo);
        bytes[10] ^= 0xFF; // um teste "malcomportado" alterou a amostra
        File.WriteAllBytes(alvo, bytes);

        var erro = await Assert.ThrowsAsync<AmostraAlteradaException>(() => fixture.DisposeAsync());

        Assert.Contains("livro-0.pdf", erro.Message);
        Assert.Contains("depois", erro.Message);
    }

    [Fact]
    public async Task Fixture_sem_amostra_nao_falha_e_informa_indisponivel()
    {
        using var raiz = new RaizTemporaria(); // pasta nunca criada
        var manifesto = new ManifestoDaAmostra(1, [new EntradaDoManifesto("a.pdf", 1, new string('0', 64))]);
        var fixture = new AmostraFixture(raiz.Caminho, manifesto);

        await fixture.InitializeAsync();
        await fixture.DisposeAsync();

        Assert.False(fixture.Disponivel);
    }
}
