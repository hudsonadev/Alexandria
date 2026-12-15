using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Backup;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>E6-5 (T-8): qual pasta guarda os livros quando a restauracao foi interrompida e <c>dados\</c> nao existe.</summary>
public sealed class LocalizadorDaPastaDeResgateTests : IDisposable
{
    private const string AreaValida = "restauracao-0123456789abcdef0123456789abcdef";
    private readonly RaizTemporaria _raiz = new();
    private PastasDoAplicativo Pastas => new(_raiz.Caminho);

    public LocalizadorDaPastaDeResgateTests() => Directory.CreateDirectory(_raiz.Caminho);

    public void Dispose() => _raiz.Dispose();

    [Fact]
    public void Sem_nenhuma_das_duas_diz_nenhuma()
    {
        Directory.CreateDirectory(Path.Combine(_raiz.Caminho, "temp", "qualquer-coisa", "dados"));

        Assert.Equal(PastaDeResgate.Nenhuma, LocalizadorDaPastaDeResgate.Descobrir(Pastas));
    }

    [Fact]
    public void Raiz_inexistente_diz_nenhuma_sem_lancar()
    {
        Assert.Equal(PastaDeResgate.Nenhuma, LocalizadorDaPastaDeResgate.Descobrir(new PastasDoAplicativo(Path.Combine(_raiz.Caminho, "nao-existe"))));
    }

    [Fact]
    public void Dados_anterior_e_reconhecida()
    {
        Directory.CreateDirectory(Path.Combine(_raiz.Caminho, "dados.anterior"));

        Assert.Equal(PastaDeResgate.DadosAnterior, LocalizadorDaPastaDeResgate.Descobrir(Pastas));
    }

    [Fact]
    public void Area_da_restauracao_com_dados_dentro_de_temp_e_reconhecida()
    {
        Directory.CreateDirectory(Path.Combine(_raiz.Caminho, "temp", AreaValida, "dados"));

        Assert.Equal(PastaDeResgate.AreaDaRestauracao, LocalizadorDaPastaDeResgate.Descobrir(Pastas));
    }

    [Fact]
    public void Area_irma_na_raiz_tambem_e_reconhecida()
    {
        Directory.CreateDirectory(Path.Combine(_raiz.Caminho, AreaValida, "dados"));

        Assert.Equal(PastaDeResgate.AreaDaRestauracao, LocalizadorDaPastaDeResgate.Descobrir(Pastas));
    }

    [Fact]
    public void Area_sem_a_pasta_dados_ou_com_nome_fora_do_padrao_nao_conta()
    {
        Directory.CreateDirectory(Path.Combine(_raiz.Caminho, "temp", AreaValida)); // sem dados\
        Directory.CreateDirectory(Path.Combine(_raiz.Caminho, "temp", "restauracao-XYZ", "dados")); // nome fora do padrao

        Assert.Equal(PastaDeResgate.Nenhuma, LocalizadorDaPastaDeResgate.Descobrir(Pastas));
    }

    [Fact]
    public void Dados_anterior_vence_a_area()
    {
        Directory.CreateDirectory(Path.Combine(_raiz.Caminho, "dados.anterior"));
        Directory.CreateDirectory(Path.Combine(_raiz.Caminho, "temp", AreaValida, "dados"));

        Assert.Equal(PastaDeResgate.DadosAnterior, LocalizadorDaPastaDeResgate.Descobrir(Pastas));
    }

    [Fact]
    public void Um_arquivo_chamado_dados_anterior_nao_e_a_pasta()
    {
        File.WriteAllText(Path.Combine(_raiz.Caminho, "dados.anterior"), "x");

        Assert.Equal(PastaDeResgate.Nenhuma, LocalizadorDaPastaDeResgate.Descobrir(Pastas));
    }
}
