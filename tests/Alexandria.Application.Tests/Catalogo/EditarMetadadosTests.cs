using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Catalogo;

/// <summary>Edicao manual (RF-003, DEC-006) sobre o fluxo de importacao com fakes: vazio recusado, manual sobrevive a duplicata.</summary>
public class EditarMetadadosTests
{
    private const string Origem = @"C:\origem\dom_casmurro.pdf";

    private readonly Trilha _trilha = new();
    private readonly ArmazenamentoFalso _armazenamento;
    private readonly ExtratorDeMentira _extrator;
    private readonly BancoFalso _banco;
    private readonly ImportarUmLivro _importar;
    private readonly LogEmLista<EditarMetadados> _log = new();
    private readonly EditarMetadados _editar;

    public EditarMetadadosTests()
    {
        _armazenamento = new ArmazenamentoFalso(_trilha);
        _extrator = new ExtratorDeMentira(_trilha);
        _banco = new BancoFalso(_trilha);
        _armazenamento.Origens[Origem] = System.Text.Encoding.UTF8.GetBytes("%PDF-1.7 livro");
        _importar = new ImportarUmLivro(_armazenamento, _extrator, _banco, _banco, TimeProvider.System, new LogEmLista<ImportarUmLivro>());
        _editar = new EditarMetadados(_banco, _log);
    }

    private async Task<Livro> Importar() => (await _importar.ExecutarAsync(Origem, CancellationToken.None)).Valor.Livro;

    [Fact]
    public async Task Edita_titulo_e_autor_e_a_fonte_vira_manual()
    {
        var livro = await Importar();

        var r = await _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis("Dom Casmurro", "Machado de Assis"), CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal("Dom Casmurro", r.Valor.Titulo);
        Assert.Equal("Machado de Assis", r.Valor.Autor);
        Assert.Equal(FonteDosMetadados.Manual, r.Valor.Fonte);
        Assert.Equal(livro.Hash, r.Valor.Hash); // o resto do livro nao muda
        Assert.Equal(livro.ArquivoRelativo, r.Valor.ArquivoRelativo);
        Assert.Same(r.Valor, (await _banco.ObterAsync(livro.Id, CancellationToken.None)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    [InlineData("\u202E\u200B")] // so invisiveis: vazio depois da higiene
    public async Task Titulo_vazio_e_recusado_e_nada_muda(string? titulo)
    {
        var livro = await Importar();

        var r = await _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis(titulo, "Alguem"), CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Metadados.TituloVazio, r.Erro.Codigo);
        var depois = await _banco.ObterAsync(livro.Id, CancellationToken.None);
        Assert.Equal("Dom casmurro", depois!.Titulo);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, depois.Fonte);
        Assert.Null(depois.Autor);
    }

    [Fact]
    public async Task Autor_vazio_ou_em_branco_vira_sem_autor()
    {
        var livro = await Importar();
        await _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis("T", "Alguem"), CancellationToken.None);

        var r = await _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis("T", "   "), CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Null(r.Valor.Autor);
    }

    [Fact]
    public async Task Texto_do_gestor_recebe_a_higiene_mas_nao_o_filtro_de_lixo()
    {
        var livro = await Importar();
        var nfd = "  Untitled\u202E  Meditac\u0327o\u0303es ".Normalize(System.Text.NormalizationForm.FormD);

        var r = await _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis(nfd, "Jose\u0301  de\nAlencar"), CancellationToken.None);

        Assert.Equal("Untitled Meditações", r.Valor.Titulo); // "Untitled" e escolha dele
        Assert.Equal("José de Alencar", r.Valor.Autor);
    }

    [Fact]
    public async Task Limites_de_500_caracteres_sao_respeitados_para_titulo_e_autor()
    {
        var livro = await Importar();

        var titulo = await _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis(new string('t', 501), null), CancellationToken.None);
        var autor = await _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis("T", new string('a', 10_000)), CancellationToken.None);
        var ok = await _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis(new string('t', 500), new string('a', 500)), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Metadados.TituloLongoDemais, titulo.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Metadados.AutorLongoDemais, autor.Erro.Codigo);
        Assert.True(ok.Sucesso);
    }

    [Fact]
    public async Task Livro_inexistente_falha_com_codigo_proprio()
    {
        var r = await _editar.ExecutarAsync(LivroId.Novo(), new MetadadosEditaveis("T", null), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
    }

    [Fact]
    public async Task Edicao_manual_sobrevive_a_duplicata_e_a_importar_outra_copia()
    {
        var livro = await Importar();
        await _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis("Meu Titulo", "Meu Autor"), CancellationToken.None);

        var duplicata = await _importar.ExecutarAsync(Origem, CancellationToken.None);
        var outraCopia = await _importar.ExecutarAsync(Origem, aceitarDuplicata: true, andamento: null, CancellationToken.None);

        Assert.Equal(DesfechoDaImportacao.Duplicata, duplicata.Valor.Desfecho);
        Assert.Equal("Meu Titulo", duplicata.Valor.Livro.Titulo);
        var original = await _banco.ObterAsync(livro.Id, CancellationToken.None);
        Assert.Equal(("Meu Titulo", "Meu Autor", FonteDosMetadados.Manual), (original!.Titulo, original.Autor, original.Fonte));
        // a copia e outro livro, com metadados automaticos proprios
        Assert.NotEqual(livro.Id, outraCopia.Valor.Livro.Id);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, outraCopia.Valor.Livro.Fonte);
        Assert.Equal("Dom casmurro", outraCopia.Valor.Livro.Titulo);
    }

    [Fact]
    public async Task Importar_usa_os_metadados_do_pdf_e_a_fonte_pdf_quando_confiaveis()
    {
        _extrator.Resposta = Resultado<InspecaoPdf>.Ok(new InspecaoPdf(
            ClasseDoPdf.Ok, 10, new MetadadosPdf("  Dom  Casmurro ", "Machado de Assis", null, null, null, null, null), true, null));

        var livro = await Importar();

        Assert.Equal("Dom Casmurro", livro.Titulo);
        Assert.Equal("Machado de Assis", livro.Autor);
        Assert.Equal(FonteDosMetadados.Pdf, livro.Fonte);
    }

    [Fact]
    public async Task Importar_com_titulo_de_pdf_ruim_cai_para_o_arquivo_e_descarta_o_autor_da_mesma_ficha()
    {
        _extrator.Resposta = Resultado<InspecaoPdf>.Ok(new InspecaoPdf(
            ClasseDoPdf.Ok, 10, new MetadadosPdf("Microsoft Word - x.docx", "Machado de Assis", null, null, null, null, null), true, null));

        var livro = await Importar();

        Assert.Equal("Dom casmurro", livro.Titulo);
        Assert.Null(livro.Autor);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, livro.Fonte);
    }

    [Fact]
    public async Task Falha_de_persistencia_vira_resultado_de_falha_sem_alterar_o_livro()
    {
        var livro = await Importar();
        var editar = new EditarMetadados(new FabricaQueFalha(), _log);

        var r = await editar.ExecutarAsync(livro.Id, new MetadadosEditaveis("T", null), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
        Assert.Equal("Dom casmurro", (await _banco.ObterAsync(livro.Id, CancellationToken.None))!.Titulo);
    }

    [Fact]
    public async Task Cancelamento_antes_de_comecar_lanca_e_nao_grava()
    {
        var livro = await Importar();
        using var cancelado = new CancellationTokenSource();
        await cancelado.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis("T", null), cancelado.Token));

        Assert.Equal("Dom casmurro", (await _banco.ObterAsync(livro.Id, CancellationToken.None))!.Titulo);
    }

    [Fact]
    public async Task Falha_no_meio_da_transacao_desfaz_tudo()
    {
        var livro = await Importar();
        _trilha.AoChegarEm = passo =>
        {
            if (passo == Passo.ConfirmarBanco)
            {
                throw new Alexandria.Application.Persistencia.FalhaDePersistenciaException("falha", new InvalidOperationException());
            }
        };

        var r = await _editar.ExecutarAsync(livro.Id, new MetadadosEditaveis("Outro", "Autor"), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
        var depois = await _banco.ObterAsync(livro.Id, CancellationToken.None);
        Assert.Equal("Dom casmurro", depois!.Titulo);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, depois.Fonte);
    }

    private sealed class FabricaQueFalha : Alexandria.Application.Persistencia.IFabricaDeUnidadeDeTrabalho
    {
        public Task<Alexandria.Application.Persistencia.IUnidadeDeTrabalho> CriarAsync(CancellationToken ct) =>
            throw new Alexandria.Application.Persistencia.FalhaDePersistenciaException("banco fora", new InvalidOperationException());
    }
}
