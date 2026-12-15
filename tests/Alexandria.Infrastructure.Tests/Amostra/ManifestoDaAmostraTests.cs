namespace Alexandria.Infrastructure.Tests.Amostra;

public sealed class ManifestoDaAmostraTests
{
    [Fact]
    public void Manifesto_versionado_lista_os_16_pdfs_com_sha256_valido()
    {
        var manifesto = ManifestoDaAmostra.CarregarVersionado();

        Assert.Equal(16, manifesto.Arquivos.Count);
        Assert.Equal(16, manifesto.Arquivos.Select(a => a.Nome).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(manifesto.Arquivos, a =>
        {
            Assert.EndsWith(".pdf", a.Nome, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(64, a.Sha256.Length);
            Assert.All(a.Sha256, c => Assert.True(c is (>= '0' and <= '9') or (>= 'a' and <= 'f')));
            Assert.True(a.Tamanho > 0);
        });
    }

    [Fact]
    public void Variavel_de_ambiente_tem_precedencia_sobre_a_pasta_padrao()
    {
        Assert.Equal(@"X:\outra", LocalizadorDaAmostra.Resolver(@"X:\outra", @"C:\repo"));
    }

    [Fact]
    public void Sem_variavel_a_pasta_padrao_e_livros_na_raiz()
    {
        Assert.Equal(Path.Combine(@"C:\repo", "livros"), LocalizadorDaAmostra.Resolver(null, @"C:\repo"));
        Assert.Equal(Path.Combine(@"C:\repo", "livros"), LocalizadorDaAmostra.Resolver("  ", @"C:\repo"));
    }

    [Fact]
    public void Pasta_inexistente_ou_sem_pdf_e_amostra_indisponivel()
    {
        using var raiz = new RaizTemporaria();
        Assert.False(LocalizadorDaAmostra.EstaDisponivel(raiz.Caminho));

        Directory.CreateDirectory(raiz.Caminho);
        Assert.False(LocalizadorDaAmostra.EstaDisponivel(raiz.Caminho));

        File.WriteAllText(Path.Combine(raiz.Caminho, "a.pdf"), "%PDF-");
        Assert.True(LocalizadorDaAmostra.EstaDisponivel(raiz.Caminho));
    }

    [Fact]
    public void Raiz_do_repositorio_e_achada_pela_solution()
    {
        var raiz = LocalizadorDaAmostra.RaizDoRepositorio();

        Assert.True(File.Exists(Path.Combine(raiz, "Alexandria.sln")));
    }
}
