namespace Alexandria.Infrastructure.Tests.Amostra;

/// <summary>
/// Testes que leem a amostra real livros/ (somente leitura). Sem a pasta, sao pulados com aviso visivel.
/// A colecao "Amostra" faz a fixture conferir os 16 SHA-256 antes e depois destes testes.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class AmostraRealTests
{
    private readonly AmostraFixture _amostra;

    public AmostraRealTests(AmostraFixture amostra) => _amostra = amostra;

    [FatoSeAmostra]
    public void Os_16_pdfs_da_amostra_conferem_com_o_manifesto()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    [FatoSeAmostra]
    public void Cada_pdf_da_amostra_comeca_com_o_cabecalho_pdf()
    {
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            using var fluxo = new FileStream(Path.Combine(_amostra.Pasta, entrada.Nome), FileMode.Open, FileAccess.Read, FileShare.Read);
            var cabecalho = new byte[5];
            fluxo.ReadExactly(cabecalho);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(cabecalho));
        }
    }
}
