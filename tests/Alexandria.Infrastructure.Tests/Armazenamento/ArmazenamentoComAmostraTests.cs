using Alexandria.Domain;
using Alexandria.Infrastructure.Tests.Amostra;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

/// <summary>
/// Copia um PDF real da amostra (somente leitura) para uma raiz temporaria e confere o hash contra o manifesto
/// versionado (independente do codigo testado). A colecao "Amostra" confere os 16 SHA-256 antes e depois.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class ArmazenamentoComAmostraTests
{
    private readonly AmostraFixture _amostra;

    public ArmazenamentoComAmostraTests(AmostraFixture amostra) => _amostra = amostra;

    [FatoSeAmostra]
    public async Task Copia_o_maior_pdf_da_amostra_com_hash_igual_ao_do_manifesto()
    {
        var entrada = _amostra.Manifesto.Arquivos.OrderByDescending(a => a.Tamanho).First();
        using var ambiente = new AmbienteDeArmazenamento();
        var origem = Path.Combine(_amostra.Pasta, entrada.Nome);

        var copia = await ambiente.Armazenamento.CopiarParaStagingAsync(origem, null, CancellationToken.None);

        Assert.True(copia.Sucesso);
        Assert.Equal(entrada.Sha256, copia.Valor.Hash.Hex);
        Assert.Equal(entrada.Tamanho, copia.Valor.TamanhoBytes);

        var rel = await ambiente.Armazenamento.ConfirmarAsync(copia.Valor, LivroId.Novo(), entrada.Nome, CancellationToken.None);

        Assert.True(rel.Sucesso);
        var gravado = ambiente.Armazenamento.ResolverCaminho(rel.Valor).Valor;
        Assert.StartsWith(ambiente.Raiz, gravado);
        Assert.Equal(entrada.Tamanho, new FileInfo(gravado).Length);
        Assert.Empty(ambiente.ArquivosDeStaging());
    }
}
