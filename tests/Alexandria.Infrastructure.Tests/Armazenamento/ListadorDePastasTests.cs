using Alexandria.Application.Catalogo;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

public sealed class ListadorDePastasTests : IDisposable
{
    private readonly RaizTemporaria _raiz = new();
    private readonly ListadorDePastas _listador = new();

    public ListadorDePastasTests() => Directory.CreateDirectory(_raiz.Caminho);

    public void Dispose() => _raiz.Dispose();

    private string Criar(string relativo)
    {
        var caminho = Path.Combine(_raiz.Caminho, relativo);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        File.WriteAllBytes(caminho, [1]);
        return caminho;
    }

    [Fact]
    public void Lista_so_os_pdfs_da_pasta_em_ordem_sem_recursao_e_sem_extensoes_parecidas()
    {
        var b = Criar("b.pdf");
        var a = Criar("A.PDF");
        Criar("nota.txt");
        Criar("x.pdfx");
        Criar("sub\\dentro.pdf");

        var lista = _listador.ListarPdfs(_raiz.Caminho);

        Assert.Equal([a, b], lista);
    }

    [Fact]
    public void Classifica_pasta_arquivo_e_inexistente()
    {
        var arquivo = Criar("a.pdf");

        Assert.Equal(TipoDeOrigem.Pasta, _listador.Classificar(_raiz.Caminho));
        Assert.Equal(TipoDeOrigem.Arquivo, _listador.Classificar(arquivo));
        Assert.Equal(TipoDeOrigem.Inexistente, _listador.Classificar(Path.Combine(_raiz.Caminho, "nao-existe")));
    }

    [Fact]
    public void Pasta_inexistente_ao_listar_lanca()
    {
        Assert.Throws<DirectoryNotFoundException>(() => _listador.ListarPdfs(Path.Combine(_raiz.Caminho, "nao-existe")));
    }
}
