using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>E6-5: o cadastro de arquivos (titulo + caminho relativo) lido do SQLite real, para a Estante e o aviso "voltou sem o PDF".</summary>
public sealed class ConsultasDeArquivosDosLivrosTests : IDisposable
{
    private readonly BancoTemporario _banco = BancoTemporario.Migrado();

    public void Dispose() => _banco.Dispose();

    private async Task<Livro> SemearAsync(string titulo, int n)
    {
        var instante = new DateTimeOffset(2026, 12, 1, 10, n, 0, TimeSpan.Zero);
        var id = LivroId.Novo(instante);
        var livro = new Livro(
            id, titulo, null, null, null, null, FonteDosMetadados.Pdf, $"livros/{id}/arquivo.pdf", "arquivo.pdf", 1000,
            new HashSha256(n.ToString("x").PadLeft(64, '0')), 10, SituacaoTexto.NaoIndexado, 0, instante, null);
        await using var trabalho = await new FabricaDeUnidadeDeTrabalho(_banco.Fabrica).CriarAsync(CancellationToken.None);
        await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
        await trabalho.ConfirmarAsync(CancellationToken.None);
        return livro;
    }

    [Fact]
    public async Task Biblioteca_vazia_devolve_lista_vazia()
    {
        Assert.Empty(await new ConsultasDeArquivosDosLivros(_banco.Fabrica).ListarAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Lista_todos_os_livros_por_titulo_com_o_caminho_relativo_do_arquivo()
    {
        var b = await SemearAsync("Odisseia", 1);
        var a = await SemearAsync("Elementos", 2);

        var lista = await new ConsultasDeArquivosDosLivros(_banco.Fabrica).ListarAsync(CancellationToken.None);

        Assert.Equal(["Elementos", "Odisseia"], lista.Select(x => x.Titulo));
        Assert.Equal(new ArquivoDoLivro(a.Id, "Elementos", a.ArquivoRelativo), lista[0]);
        Assert.Equal(b.ArquivoRelativo, lista[1].ArquivoRelativo);
    }

    [Fact]
    public async Task Consulta_cancelada_lanca_cancelamento()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ConsultasDeArquivosDosLivros(_banco.Fabrica).ListarAsync(cts.Token));
    }
}
