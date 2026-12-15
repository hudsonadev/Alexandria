using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Catalogo;

public class ImportarUmLivroTests
{
    private const string Origem = @"C:\origem\Meditações - Marco Aurélio.pdf";

    private readonly Trilha _trilha = new();
    private readonly ArmazenamentoFalso _armazenamento;
    private readonly ExtratorDeMentira _extrator;
    private readonly BancoFalso _banco;
    private readonly LogEmLista<ImportarUmLivro> _log = new();
    private readonly ImportarUmLivro _importar;

    public ImportarUmLivroTests()
    {
        _armazenamento = new ArmazenamentoFalso(_trilha);
        _extrator = new ExtratorDeMentira(_trilha);
        _banco = new BancoFalso(_trilha);
        _armazenamento.Origens[Origem] = Conteudo("livro-1");
        _importar = new ImportarUmLivro(_armazenamento, _extrator, _banco, _banco, TimeProvider.System, _log);
    }

    private static byte[] Conteudo(string texto) => System.Text.Encoding.UTF8.GetBytes("%PDF-1.7 " + texto);

    private void AssertEstadoConsistente()
    {
        // Nunca livro sem arquivo nem arquivo sem livro; nada em staging.
        Assert.Empty(_armazenamento.Staging);
        Assert.Equal(
            _banco.Livros.Select(l => l.ArquivoRelativo).Order(StringComparer.Ordinal),
            _armazenamento.Biblioteca.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Importa_o_livro_com_titulo_do_arquivo_hash_paginas_e_texto_nao_indexado()
    {
        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(DesfechoDaImportacao.Importado, resultado.Valor.Desfecho);
        var livro = resultado.Valor.Livro;
        Assert.Equal("Meditações - Marco Aurélio", livro.Titulo);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, livro.Fonte); // o extrator falso nao devolve metadados
        Assert.Equal("Meditações - Marco Aurélio.pdf", livro.NomeOriginal);
        Assert.Equal(12, livro.TotalPaginas);
        Assert.Equal(SituacaoTexto.NaoIndexado, livro.SituacaoTexto);
        Assert.Equal(0, livro.VersaoIndice);
        Assert.Equal(_armazenamento.Origens[Origem].Length, livro.TamanhoBytes);
        Assert.Null(livro.Autor);
        Assert.Equal([livro], _banco.Livros);
        Assert.StartsWith($"livros/{livro.Id}/", livro.ArquivoRelativo);
        AssertEstadoConsistente();
    }

    [Fact]
    public async Task Duplicata_devolve_o_livro_existente_sem_novo_arquivo_nem_nova_inspecao()
    {
        var primeira = await _importar.ExecutarAsync(Origem, CancellationToken.None);
        var inspecoes = _extrator.Chamadas;

        var segunda = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.True(segunda.Sucesso);
        Assert.Equal(DesfechoDaImportacao.Duplicata, segunda.Valor.Desfecho);
        Assert.Equal(primeira.Valor.Livro, segunda.Valor.Livro);
        Assert.Single(_banco.Livros);
        Assert.Single(_armazenamento.Biblioteca);
        Assert.Equal(inspecoes, _extrator.Chamadas);
        AssertEstadoConsistente();
    }

    [Fact]
    public async Task Mesmo_conteudo_com_outro_nome_tambem_e_duplicata()
    {
        await _importar.ExecutarAsync(Origem, CancellationToken.None);
        const string outroNome = @"C:\outra\copia-renomeada.pdf";
        _armazenamento.Origens[outroNome] = _armazenamento.Origens[Origem];

        var resultado = await _importar.ExecutarAsync(outroNome, CancellationToken.None);

        Assert.Equal(DesfechoDaImportacao.Duplicata, resultado.Valor.Desfecho);
        Assert.Equal("Meditações - Marco Aurélio", resultado.Valor.Livro.Titulo);
        Assert.Single(_armazenamento.Biblioteca);
        AssertEstadoConsistente();
    }

    [Fact]
    public async Task Conteudo_diferente_entra_como_outro_livro()
    {
        await _importar.ExecutarAsync(Origem, CancellationToken.None);
        const string outro = @"C:\origem\outro.pdf";
        _armazenamento.Origens[outro] = Conteudo("livro-2");

        var resultado = await _importar.ExecutarAsync(outro, CancellationToken.None);

        Assert.Equal(DesfechoDaImportacao.Importado, resultado.Valor.Desfecho);
        Assert.Equal(2, _banco.Livros.Count);
        AssertEstadoConsistente();
    }

    [Theory]
    [InlineData(ClasseDoPdf.ProtegidoPorSenha, "pdf_protegido_por_senha")]
    [InlineData(ClasseDoPdf.Danificado, "pdf_danificado")]
    [InlineData(ClasseDoPdf.NaoEPdf, "nao_e_pdf")]
    [InlineData(ClasseDoPdf.Vazio, "arquivo_vazio")]
    [InlineData(ClasseDoPdf.ErroInesperado, "pdf_nao_inspecionavel")]
    public async Task Pdf_que_o_extrator_nao_aceita_e_recusado_com_erro_tipado_e_nada_sobra(ClasseDoPdf classe, string codigo)
    {
        _extrator.Resposta = Resultado<InspecaoPdf>.Ok(new InspecaoPdf(classe, 0, null, false, "pdfium_x"));

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.True(resultado.Falhou);
        Assert.Equal(codigo, resultado.Erro.Codigo.Valor);
        Assert.Empty(_banco.Livros);
        Assert.Empty(_armazenamento.Biblioteca);
        AssertEstadoConsistente();
    }

    [Fact]
    public async Task Pdf_ok_sem_paginas_e_tratado_como_danificado()
    {
        _extrator.Resposta = Resultado<InspecaoPdf>.Ok(new InspecaoPdf(ClasseDoPdf.Ok, 0, null, false, null));

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Importacao.PdfDanificado, resultado.Erro.Codigo);
        AssertEstadoConsistente();
    }

    [Fact]
    public async Task Falha_do_proprio_extrator_vai_para_o_chamador_com_o_codigo_de_extracao()
    {
        _extrator.Resposta = Resultado<InspecaoPdf>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Extracao.ExtratorCaiu));

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Extracao.ExtratorCaiu, resultado.Erro.Codigo);
        Assert.Empty(_banco.Livros);
        AssertEstadoConsistente();
    }

    [Theory]
    [InlineData(@"C:\origem\inexistente.pdf", "origem_inexistente")]
    [InlineData(@"C:\origem\texto.txt", "extensao_invalida")]
    [InlineData(@"C:\origem\vazio.pdf", "arquivo_vazio")]
    public async Task Origem_invalida_e_recusada_antes_de_copiar(string caminho, string codigo)
    {
        _armazenamento.Origens[@"C:\origem\texto.txt"] = Conteudo("t");
        _armazenamento.Origens[@"C:\origem\vazio.pdf"] = [];

        var resultado = await _importar.ExecutarAsync(caminho, CancellationToken.None);

        Assert.Equal(codigo, resultado.Erro.Codigo.Valor);
        Assert.DoesNotContain(Passo.Copiar, _trilha.Passados);
        Assert.Equal(0, _extrator.Chamadas);
        AssertEstadoConsistente();
    }

    [Fact]
    public async Task Mensagens_de_erro_nao_levam_o_caminho_da_origem()
    {
        _extrator.Resposta = Resultado<InspecaoPdf>.Ok(new InspecaoPdf(ClasseDoPdf.Danificado, 0, null, false, null));

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.DoesNotContain("origem", resultado.Erro.Mensagem, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@":\", resultado.Erro.Mensagem);
    }

    // ---------------------------------------------------------------- falha injetada em cada passo

    [Theory]
    [InlineData(Passo.Validar)]
    [InlineData(Passo.Copiar)]
    [InlineData(Passo.Duplicata)]
    [InlineData(Passo.ResolverStaging)]
    [InlineData(Passo.Inspecionar)]
    [InlineData(Passo.ConfirmarArquivo)]
    [InlineData(Passo.AbrirBanco)]
    [InlineData(Passo.Adicionar)]
    [InlineData(Passo.ConfirmarBanco)]
    public async Task Defeito_inesperado_em_qualquer_passo_propaga_e_deixa_o_estado_consistente(string passo)
    {
        _trilha.AoChegarEm = chegou =>
        {
            if (chegou == passo)
            {
                throw new InvalidOperationException("defeito injetado");
            }
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => _importar.ExecutarAsync(Origem, CancellationToken.None));

        Assert.Empty(_banco.Livros);
        AssertEstadoConsistente();
        Assert.Empty(_armazenamento.Biblioteca);
    }

    [Theory]
    [InlineData(Passo.AbrirBanco)]
    [InlineData(Passo.Adicionar)]
    [InlineData(Passo.ConfirmarBanco)]
    public async Task Falha_esperada_do_banco_desfaz_o_arquivo_e_devolve_erro_tipado(string passo)
    {
        _trilha.AoChegarEm = chegou =>
        {
            if (chegou == passo)
            {
                throw new FalhaDePersistenciaException("disco cheio simulado");
            }
        };

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.True(resultado.Falhou);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, resultado.Erro.Codigo);
        Assert.Empty(_banco.Livros);
        Assert.Empty(_armazenamento.Biblioteca);
        Assert.Equal(1, _armazenamento.ChamadasDeApagar);
        AssertEstadoConsistente();
    }

    [Fact]
    public async Task Falha_da_confirmacao_do_arquivo_nao_chega_ao_banco()
    {
        _trilha.AoChegarEm = chegou =>
        {
            if (chegou == Passo.ConfirmarArquivo)
            {
                throw new IOException("falha de disco simulada");
            }
        };

        await Assert.ThrowsAsync<IOException>(() => _importar.ExecutarAsync(Origem, CancellationToken.None));

        Assert.DoesNotContain(Passo.AbrirBanco, _trilha.Passados);
        AssertEstadoConsistente();
    }

    [Fact]
    public async Task Se_desfazer_o_arquivo_tambem_falha_a_falha_original_e_devolvida_e_o_orfao_vai_para_o_log()
    {
        _armazenamento.FalharAoDesfazer = CodigosDeErro.Armazenamento.OrigemEmUso;
        _trilha.AoChegarEm = chegou =>
        {
            if (chegou == Passo.ConfirmarBanco)
            {
                throw new FalhaDePersistenciaException("falha");
            }
        };

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, resultado.Erro.Codigo);
        Assert.Contains(_log.Registros, r => r.Nivel == Microsoft.Extensions.Logging.LogLevel.Error && r.Mensagem.Contains("sobrou um PDF sem livro"));
        Assert.DoesNotContain(_log.Registros, r => r.Mensagem.Contains("Meditações") || r.Mensagem.Contains(@":\"));
    }

    // ---------------------------------------------------------------- cancelamento

    [Theory]
    [InlineData(Passo.Validar)]
    [InlineData(Passo.Copiar)]
    [InlineData(Passo.Duplicata)]
    [InlineData(Passo.Inspecionar)]
    [InlineData(Passo.ConfirmarArquivo)]
    [InlineData(Passo.AbrirBanco)]
    [InlineData(Passo.Adicionar)]
    [InlineData(Passo.ConfirmarBanco)]
    public async Task Cancelar_em_qualquer_passo_limpa_tudo_e_lanca_cancelamento(string passo)
    {
        using var cancelamento = new CancellationTokenSource();
        _trilha.AoChegarEm = chegou =>
        {
            if (chegou == passo)
            {
                cancelamento.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _importar.ExecutarAsync(Origem, cancelamento.Token));

        Assert.Empty(_banco.Livros);
        Assert.Empty(_armazenamento.Biblioteca);
        AssertEstadoConsistente();
    }

    [Fact]
    public async Task Token_ja_cancelado_nao_toca_em_nada()
    {
        using var cancelamento = new CancellationTokenSource();
        await cancelamento.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _importar.ExecutarAsync(Origem, cancelamento.Token));

        Assert.Empty(_trilha.Passados);
    }

    [Fact]
    public async Task Cancelar_depois_do_commit_nao_desfaz_o_livro()
    {
        using var cancelamento = new CancellationTokenSource();
        _banco.Livros.Clear();
        var importar = new ImportarUmLivro(_armazenamento, _extrator, _banco, new CancelaDepoisDoCommit(_banco, cancelamento), TimeProvider.System, _log);

        var resultado = await importar.ExecutarAsync(Origem, cancelamento.Token);

        Assert.True(resultado.Sucesso);
        Assert.Single(_banco.Livros);
        Assert.Single(_armazenamento.Biblioteca);
        AssertEstadoConsistente();
    }

    [Theory]
    [InlineData(@"C:\origem\.pdf", "Sem título")]
    [InlineData(@"C:\origem\  espaco  .pdf", "Espaco")]
    [InlineData(@"C:\origem\sem-extensao-pdf.PDF", "Sem extensao pdf")]
    public async Task Sem_metadados_do_pdf_o_titulo_e_o_nome_do_arquivo_limpo(string caminho, string titulo)
    {
        _armazenamento.Origens[caminho] = Conteudo(caminho);

        var resultado = await _importar.ExecutarAsync(caminho, CancellationToken.None);

        Assert.Equal(titulo, resultado.Valor.Livro.Titulo);
    }

    [Fact]
    public async Task Titulo_do_nome_do_arquivo_e_limitado_a_500_caracteres()
    {
        var caminho = @"C:\origem\" + new string('a', 300) + ".pdf";
        _armazenamento.Origens[caminho] = Conteudo("longo");

        var resultado = await _importar.ExecutarAsync(caminho, CancellationToken.None);

        Assert.Equal(300, resultado.Valor.Livro.Titulo.Length);
        Assert.Equal(FonteDosMetadados.NomeDoArquivo, resultado.Valor.Livro.Fonte);
    }

    [Fact]
    public async Task Data_de_importacao_vem_do_relogio_injetado_ao_milissegundo()
    {
        var relogio = new RelogioFixo(new DateTimeOffset(2026, 12, 8, 10, 30, 15, 123, TimeSpan.Zero).AddTicks(4567));
        var importar = new ImportarUmLivro(_armazenamento, _extrator, _banco, _banco, relogio, _log);

        var resultado = await importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.Equal(new DateTimeOffset(2026, 12, 8, 10, 30, 15, 123, TimeSpan.Zero), resultado.Valor.Livro.ImportadoEm);
    }

    private sealed class RelogioFixo : TimeProvider
    {
        private readonly DateTimeOffset _agora;

        public RelogioFixo(DateTimeOffset agora) => _agora = agora;

        public override DateTimeOffset GetUtcNow() => _agora;
    }

    private sealed class CancelaDepoisDoCommit : IFabricaDeUnidadeDeTrabalho
    {
        private readonly IFabricaDeUnidadeDeTrabalho _interna;
        private readonly CancellationTokenSource _cancelamento;

        public CancelaDepoisDoCommit(IFabricaDeUnidadeDeTrabalho interna, CancellationTokenSource cancelamento)
        {
            _interna = interna;
            _cancelamento = cancelamento;
        }

        public async Task<IUnidadeDeTrabalho> CriarAsync(CancellationToken ct) => new Unidade(await _interna.CriarAsync(ct), _cancelamento);

        private sealed class Unidade : IUnidadeDeTrabalho
        {
            private readonly IUnidadeDeTrabalho _interna;
            private readonly CancellationTokenSource _cancelamento;

            public Unidade(IUnidadeDeTrabalho interna, CancellationTokenSource cancelamento)
            {
                _interna = interna;
                _cancelamento = cancelamento;
            }

            public IRepositorioLivros Livros => _interna.Livros;

            public IRepositorioPosicoes Posicoes => _interna.Posicoes;

            public IRepositorioMarcadores Marcadores => _interna.Marcadores;

            public IRepositorioDestaques Destaques => _interna.Destaques;

            public IRepositorioNotas Notas => _interna.Notas;

            public IIndiceTexto Indice => _interna.Indice;

            public async Task ConfirmarAsync(CancellationToken ct)
            {
                await _interna.ConfirmarAsync(ct);
                await _cancelamento.CancelAsync(); // o pedido de cancelar chega tarde demais: o commit ja aconteceu
            }

            public ValueTask DisposeAsync() => _interna.DisposeAsync();
        }
    }
}
