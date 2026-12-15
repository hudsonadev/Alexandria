using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Servicos;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

internal sealed class IdentificarFalso(SalvarEmMemoria salvar) : IIdentificarLivro
{
    public LivroId? Pedido { get; private set; }

    public Task<Resultado<IdentificacaoDoLivro>> ExecutarAsync(LivroId id, CancellationToken ct)
    {
        Pedido = id;
        return Task.FromResult(Resultado<IdentificacaoDoLivro>.Ok(
            new IdentificacaoDoLivro(id, "Meditações", "Marco Aurélio", "arquivo.pdf", $"livros/{id}/arquivo.pdf", 340, salvar.Gravada(id)?.Pagina.Valor)));
    }
}

internal sealed class ReinserirFalso(MarcadoresEmMemoria marcadores) : IReinserirMarcador
{
    public int Chamadas { get; private set; }

    public bool Falhar { get; set; }

    public List<(Guid Id, int Pagina)> Reinseridos { get; } = [];

    public Task<Resultado<MarcasDoLivro>> ExecutarAsync(LivroId livro, Guid marcadorId, NumeroPagina pagina, DateTimeOffset criadoEm, CancellationToken ct)
    {
        Chamadas++;
        if (Falhar)
        {
            return Task.FromResult(Resultado<MarcasDoLivro>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar)));
        }

        Reinseridos.Add((marcadorId, pagina.Valor));
        marcadores.Reinserir(new Marcador(marcadorId, livro, pagina, criadoEm));
        return Task.FromResult(Resultado<MarcasDoLivro>.Ok(marcadores.Marcas(livro)));
    }
}

internal sealed class PonteFalsa : IPonteDaEstante
{
    public bool ImportacaoEmAndamento { get; set; }

    public List<IReadOnlyList<string>> Importados { get; } = [];

    public bool Remove { get; set; } = true;

    public int Remocoes { get; private set; }

    public Task ImportarAsync(IReadOnlyList<string> caminhos)
    {
        Importados.Add(caminhos);
        return Task.CompletedTask;
    }

    public Task<bool> RemoverLivroAsync(LivroId id, string? titulo)
    {
        Remocoes++;
        return Task.FromResult(Remove);
    }
}

internal sealed class AreaFalsa : IAreaDeTransferencia
{
    public List<string> Textos { get; } = [];

    public bool Recusa { get; set; }

    public bool CopiarTexto(string texto)
    {
        if (Recusa)
        {
            return false;
        }

        Textos.Add(texto);
        return true;
    }
}

internal sealed class PastasFalsas : IPastasDoLeitor
{
    public string? PastaDoLivro { get; set; } = @"C:\dados\livros\x";

    public string PastaDeLogs => @"C:\logs";

    public string? PastaParaAbrirDoLivro(string caminhoRelativo) => PastaDoLivro;
}

/// <summary>E3-5 parte 1: erros de tela cheia, Ctrl+O, fora do livro e desfazer exclusao, no ViewModel (sem janela nem WebView2).</summary>
public sealed class ErrosEDesfazerDoLeitorTests
{
    private readonly Registro _registro = new();
    private readonly RelogioManual _relogio = new();
    private readonly SalvarEmMemoria _salvar;
    private readonly MarcadoresEmMemoria _marcadores;
    private readonly AbrirEmMemoria _abrir;
    private readonly ShellFalso _shell;
    private readonly ViewerFalso _viewer;
    private readonly ReinserirFalso _reinserir;
    private readonly PonteFalsa _ponte = new();
    private readonly AreaFalsa _area = new();
    private readonly SeletorFalso _seletor = new();
    private readonly ExploradorFalso _explorador = new();
    private readonly PastasFalsas _pastas = new();
    private readonly LeitorViewModel _vm;

    public ErrosEDesfazerDoLeitorTests()
    {
        _salvar = new SalvarEmMemoria(_registro);
        _marcadores = new MarcadoresEmMemoria(_registro);
        _abrir = new AbrirEmMemoria(_salvar, _marcadores);
        _shell = new ShellFalso(_registro);
        _viewer = new ViewerFalso(_registro);
        _reinserir = new ReinserirFalso(_marcadores);
        var colaboradores = new ColaboradoresDoLeitor
        {
            Identificar = new IdentificarFalso(_salvar),
            Reinserir = _reinserir,
            Estante = _ponte,
            Seletor = _seletor,
            Explorador = _explorador,
            Pastas = _pastas,
            Area = _area,
            VersaoDoAplicativo = "1.0.0",
        };
        _vm = new LeitorViewModel(
            _abrir, _salvar, _marcadores, _marcadores, new JanelaFalsa(_registro, _viewer), _shell, _relogio, NullLoggerFactory.Instance,
            colaboradores: colaboradores);
    }

    private async Task<Livro> AbrirAsync(int total = 340, params int[] marcados)
    {
        var livro = _abrir.Semear(total);
        foreach (var p in marcados)
        {
            _marcadores.Semear(livro.Id, p);
        }

        await _vm.AbrirAsync(livro.Id);
        return livro;
    }

    private int[] Paginas => [.. _vm.Marcadores.Where(m => !m.ExclusaoRecente).Select(m => m.Pagina)];

    // ---------- erros ----------

    [Fact]
    public async Task Arquivo_ausente_mostra_titulo_e_autor_na_barra_e_nao_vaza_o_caminho()
    {
        var livro = _abrir.Semear();
        _abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;

        await _vm.AbrirAsync(livro.Id);

        Assert.Equal(EstadoDoLeitor.Erro, _vm.Estado);
        Assert.Equal("Meditações", _vm.Titulo);
        Assert.Equal("Marco Aurélio", _vm.Autor);
        var a = _vm.ApresentacaoDoErro!;
        Assert.Equal(EstadoDeErroDoLeitor.ArquivoAusente, a.Estado);
        var tudo = string.Join("\n", a.Paragrafos.Select(p => p.Texto).Concat(a.LinhasDeDetalhes));
        Assert.DoesNotContain(@":\", tudo);
        Assert.DoesNotContain(livro.Id.ToString(), tudo);
        Assert.Contains(a.Acoes, b => b.Acao == AcaoDoErro.Remover);
        Assert.Contains(a.Acoes, b => b.Acao == AcaoDoErro.AbrirPastaDoLivro);
    }

    [Theory]
    [InlineData("arquivo_ausente", EstadoDeErroDoLeitor.ArquivoAusente)]
    [InlineData("leitor_pdf_protegido_por_senha", EstadoDeErroDoLeitor.PdfSenha)]
    [InlineData("leitor_pdf_invalido", EstadoDeErroDoLeitor.PdfInvalido)]
    [InlineData("viewer_indisponivel", EstadoDeErroDoLeitor.ViewerIndisponivel)]
    [InlineData("viewer_nao_respondeu", EstadoDeErroDoLeitor.ViewerNaoRespondeu)]
    [InlineData("viewer_versao_incompativel", EstadoDeErroDoLeitor.ViewerVersaoIncompativel)]
    [InlineData("viewer_caiu", EstadoDeErroDoLeitor.ViewerCaiu)]
    [InlineData("falha_ao_ler", EstadoDeErroDoLeitor.FalhaAoLer)]
    [InlineData("livro_nao_encontrado", EstadoDeErroDoLeitor.LivroNaoEncontrado)]
    [InlineData("qualquer_outro", EstadoDeErroDoLeitor.FalhaAoAbrir)]
    public void Cada_codigo_cai_num_dos_onze_estados(string codigo, EstadoDeErroDoLeitor esperado)
    {
        Assert.Equal(esperado, TextosDoErroDoLeitor.Classificar(new CodigoErro(codigo), 0));
    }

    [Fact]
    public void Segunda_queda_do_mesmo_livro_vira_viewer_caiu_de_novo()
    {
        Assert.Equal(EstadoDeErroDoLeitor.ViewerCaiuDeNovo, TextosDoErroDoLeitor.Classificar(CodigosDeErro.Leitor.ViewerCaiu, 2));
        Assert.Equal(EstadoDeErroDoLeitor.ViewerCaiu, TextosDoErroDoLeitor.Classificar(CodigosDeErro.Leitor.ViewerCaiu, 1));
    }

    [Fact]
    public void Todos_os_estados_trazem_titulo_corpo_acoes_e_Detalhes_so_com_codigo_e_pasta_de_logs()
    {
        var codigos = new[]
        {
            CodigosDeErro.Armazenamento.ArquivoAusente, CodigosDeErro.Leitor.PdfProtegidoPorSenha, CodigosDeErro.Leitor.PdfInvalido,
            CodigosDeErro.Leitor.ViewerIndisponivel, CodigosDeErro.Leitor.ViewerNaoRespondeu, CodigosDeErro.Leitor.ViewerVersaoIncompativel,
            CodigosDeErro.Leitor.ViewerCaiu, CodigosDeErro.Persistencia.FalhaAoLer, CodigosDeErro.Catalogo.LivroNaoEncontrado,
            CodigosDeErro.Persistencia.FalhaAoGravar,
        };
        foreach (var codigo in codigos)
        {
            var a = TextosDoErroDoLeitor.Montar(new DadosDoErroDoLeitor(codigo, "arquivo.pdf", 12, 0, "1.0.0"));
            Assert.False(string.IsNullOrWhiteSpace(a.Titulo));
            if (a.Estado != EstadoDeErroDoLeitor.LivroNaoEncontrado)
            {
                Assert.NotEmpty(a.Paragrafos); // livro_nao_encontrado so tem titulo e Voltar (spec 3)
            }

            Assert.NotEmpty(a.Acoes);
            Assert.Equal(a.Acoes[0].Acao, a.FocoInicial);
            if (a.TemDetalhes)
            {
                Assert.Contains($"Código: {codigo.Valor}", a.LinhasDeDetalhes);
                Assert.Contains(a.AcoesDosDetalhes, b => b.Acao == AcaoDoErro.Copiar);
            }

            Assert.All(a.LinhasDeDetalhes, l => Assert.DoesNotContain(@"C:\Users", l));
        }
    }

    [Fact]
    public void Reabrir_so_aparece_com_pagina_gravada_maior_ou_igual_a_2()
    {
        Assert.Equal(7, TextosDoErroDoLeitor.Montar(new DadosDoErroDoLeitor(CodigosDeErro.Leitor.ViewerCaiu, null, 7, 0, "1.0.0")).PaginaParaReabrir);
        Assert.Null(TextosDoErroDoLeitor.Montar(new DadosDoErroDoLeitor(CodigosDeErro.Leitor.ViewerCaiu, null, 1, 0, "1.0.0")).PaginaParaReabrir);
        Assert.Null(TextosDoErroDoLeitor.Montar(new DadosDoErroDoLeitor(CodigosDeErro.Leitor.ViewerCaiu, null, null, 0, "1.0.0")).PaginaParaReabrir);
    }

    [Fact]
    public async Task T2_o_Reabrir_usa_a_ultima_pagina_realmente_gravada_depois_da_queda()
    {
        await AbrirAsync();
        _viewer.Mudou(9);
        _viewer.Cair();

        for (var i = 0; i < 300 && _vm.ApresentacaoDoErro?.PaginaParaReabrir != 9; i++)
        {
            await Task.Delay(10); // o flush da posicao roda em segundo plano
        }

        Assert.Equal(9, _vm.ApresentacaoDoErro!.PaginaParaReabrir);
        Assert.Equal(9, _salvar.Gravada(_vm.LivroAtual!.Value)?.Pagina.Valor);
    }

    [Fact]
    public void O_texto_de_copiar_nao_leva_titulo_nem_caminho()
    {
        Assert.Equal("ALEXANDRIA 1.0.0 · Leitor · viewer_caiu · 2026-12-10 14:32",
            TextosDoErroDoLeitor.TextoParaCopiar("1.0.0", CodigosDeErro.Leitor.ViewerCaiu, new DateTimeOffset(2026, 12, 10, 14, 32, 5, TimeSpan.Zero)));
    }

    [Fact]
    public void Nome_curto_do_arquivo_corta_o_meio_acima_de_48_caracteres()
    {
        var longo = new string('a', 80) + ".pdf";
        var curto = TextosDoErroDoLeitor.NomeCurtoDoArquivo(longo)!;
        Assert.True(curto.Length <= 49);
        Assert.EndsWith(".pdf", curto);
        Assert.Equal("a.pdf", TextosDoErroDoLeitor.NomeCurtoDoArquivo("a.pdf"));
    }

    [Fact]
    public async Task Viewer_que_cai_abre_o_erro_e_a_segunda_queda_do_mesmo_livro_muda_o_estado()
    {
        var livro = await AbrirAsync();
        _viewer.Mudou(5);

        _viewer.Cair();
        Assert.Equal(EstadoDeErroDoLeitor.ViewerCaiu, _vm.ApresentacaoDoErro!.Estado);

        await _vm.TentarDeNovoAsync();
        _viewer.Cair();
        Assert.Equal(EstadoDeErroDoLeitor.ViewerCaiuDeNovo, _vm.ApresentacaoDoErro!.Estado);
        Assert.Equal(livro.Id, _vm.LivroAtual);
    }

    [Fact]
    public async Task Abrir_pasta_do_livro_usa_o_explorador_e_some_quando_ele_falha()
    {
        var livro = _abrir.Semear();
        _abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
        await _vm.AbrirAsync(livro.Id);

        _vm.AbrirPastaDoLivroCommand.Execute(null);
        Assert.Equal([@"C:\dados\livros\x"], _explorador.PastasAbertas);
        Assert.True(_vm.PodeAbrirPastaDoLivro);

        _explorador.AbrirPastaFunciona = false;
        _vm.AbrirPastaDoLivroCommand.Execute(null);
        Assert.False(_vm.PodeAbrirPastaDoLivro);
    }

    [Fact]
    public async Task Copiar_detalhes_copia_o_texto_curto_vira_Copiado_por_2_segundos_e_falha_em_silencio()
    {
        await AbrirAsync();
        _viewer.Cair();

        _area.Recusa = true;
        _vm.CopiarDetalhesCommand.Execute(null);
        Assert.False(_vm.Copiado);
        Assert.Empty(_area.Textos);

        _area.Recusa = false;
        _vm.CopiarDetalhesCommand.Execute(null);
        Assert.True(_vm.Copiado);
        Assert.Equal("✓ Copiado", _vm.RotuloDoCopiar);
        var texto = Assert.Single(_area.Textos);
        Assert.StartsWith("ALEXANDRIA 1.0.0 · Leitor · viewer_caiu · ", texto);
        Assert.DoesNotContain("Meditações", texto);

        _relogio.Avancar(LeitorViewModel.DuracaoDoCopiado);
        Assert.False(_vm.Copiado);
    }

    [Fact]
    public async Task Remover_no_erro_de_arquivo_ausente_volta_para_a_Estante_so_se_removeu()
    {
        var livro = _abrir.Semear();
        _abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
        await _vm.AbrirAsync(livro.Id);

        _ponte.Remove = false;
        await _vm.RemoverLivroCommand.ExecuteAsync(null);
        Assert.Equal(EstadoDoLeitor.Erro, _vm.Estado);
        Assert.Equal(0, _shell.Estantes);

        _ponte.Remove = true;
        await _vm.RemoverLivroCommand.ExecuteAsync(null);
        Assert.Equal(2, _ponte.Remocoes);
        Assert.Equal(1, _shell.Estantes);
    }

    // ---------- Ctrl+O ----------

    [Fact]
    public async Task Ctrl_O_cancelado_nao_muda_nada()
    {
        await AbrirAsync();
        _seletor.Escolha = null;

        await _vm.AbrirSeletorDeImportacaoCommand.ExecuteAsync(null);

        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
        Assert.Equal(0, _shell.Estantes);
        Assert.Empty(_ponte.Importados);
    }

    [Fact]
    public async Task Ctrl_O_com_arquivos_salva_a_posicao_volta_para_a_Estante_e_inicia_a_importacao()
    {
        await AbrirAsync();
        _seletor.Escolha = [@"C:\x\a.pdf", @"C:\x\b.pdf"];

        await _vm.AbrirSeletorDeImportacaoCommand.ExecuteAsync(null);
        await _vm.ImportacaoDoLeitor;

        Assert.Equal(1, _shell.Estantes);
        Assert.Equal([@"C:\x\a.pdf", @"C:\x\b.pdf"], Assert.Single(_ponte.Importados));
        Assert.True(_registro.Contar("shell:estante") == 1);
    }

    [Fact]
    public async Task Ctrl_O_com_importacao_em_andamento_nao_abre_o_seletor()
    {
        await AbrirAsync();
        _ponte.ImportacaoEmAndamento = true;
        _seletor.Escolha = [@"C:\x\a.pdf"];

        await _vm.AbrirSeletorDeImportacaoCommand.ExecuteAsync(null);

        Assert.Equal(0, _seletor.Chamadas);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    [Fact]
    public async Task Ctrl_O_funciona_na_tela_de_erro()
    {
        var livro = _abrir.Semear();
        _abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
        await _vm.AbrirAsync(livro.Id);
        _seletor.Escolha = [@"C:\x\a.pdf"];

        await _vm.AbrirSeletorDeImportacaoCommand.ExecuteAsync(null);
        await _vm.ImportacaoDoLeitor;

        Assert.Equal(1, _shell.Estantes);
        Assert.Single(_ponte.Importados);
    }

    // ---------- fora do livro ----------

    [Fact]
    public async Task Marcador_alem_do_fim_do_PDF_vai_para_a_lista_fora_do_livro_sem_ir_para_a_pagina_mas_com_exclusao()
    {
        var livro = _abrir.Semear(340);
        _viewer.TotalDePaginas = 12;
        _marcadores.Semear(livro.Id, 7);
        _marcadores.Semear(livro.Id, 300);
        await _vm.AbrirAsync(livro.Id);

        Assert.Equal([7], Paginas);
        var fora = Assert.Single(_vm.MarcadoresForaDoLivro);
        Assert.True(fora.EhForaDoLivro);
        Assert.False(fora.PodeIrParaAPagina);
        Assert.True(_vm.TemMarcadoresForaDoLivro);
        Assert.Equal([7], _vm.Regua.Marcas.Select(m => m.Pagina));
        Assert.Equal(2, _vm.ContagemDeMarcadores);

        await _vm.ExcluirMarcadorCommand.ExecuteAsync(fora);
        Assert.DoesNotContain(300, _marcadores.Paginas(livro.Id));
        Assert.Equal(1, _vm.ContagemDeMarcadores);
    }

    // ---------- desfazer ----------

    [Fact]
    public async Task Excluir_abre_a_janela_de_5_segundos_e_ela_fecha_sozinha_com_a_exclusao_valendo()
    {
        await AbrirAsync(340, 10, 20);
        var item = _vm.Marcadores[0];

        await _vm.ExcluirMarcadorCommand.ExecuteAsync(item);

        Assert.Equal([20], Paginas);
        Assert.Contains(_vm.Marcadores, m => m.ExclusaoRecente && m.Pagina == 10);
        Assert.False(string.IsNullOrEmpty(_vm.AnuncioDoPainel));

        _relogio.Avancar(LeitorViewModel.TempoParaDesfazer);

        Assert.DoesNotContain(_vm.Marcadores, m => m.ExclusaoRecente);
        Assert.Equal([20], _marcadores.Paginas(_vm.LivroAtual!.Value));
        Assert.Equal(0, _reinserir.Chamadas);
    }

    [Fact]
    public async Task Desfazer_reinsere_o_mesmo_id_na_mesma_pagina_e_o_painel_volta_ao_normal()
    {
        var livro = await AbrirAsync(340, 10, 20);
        var item = _vm.Marcadores[0];
        var id = item.Id;

        await _vm.ExcluirMarcadorCommand.ExecuteAsync(item);
        var linha = _vm.Marcadores.Single(m => m.ExclusaoRecente);
        await _vm.DesfazerExclusaoCommand.ExecuteAsync(linha);

        Assert.Equal([(id, 10)], _reinserir.Reinseridos);
        Assert.Equal([10, 20], Paginas);
        Assert.DoesNotContain(_vm.Marcadores, m => m.ExclusaoRecente);
        Assert.Equal([10, 20], _marcadores.Paginas(livro.Id));
    }

    [Fact]
    public async Task Pausar_para_o_tempo_e_retomar_recomeca_com_5_segundos_inteiros()
    {
        await AbrirAsync(340, 10);
        await _vm.ExcluirMarcadorCommand.ExecuteAsync(_vm.Marcadores[0]);
        var linha = _vm.Marcadores.Single(m => m.ExclusaoRecente);

        _vm.PausarDesfazer(linha);
        _relogio.Avancar(TimeSpan.FromSeconds(30));
        Assert.Contains(_vm.Marcadores, m => m.ExclusaoRecente);

        _vm.RetomarDesfazer(linha);
        _relogio.Avancar(TimeSpan.FromSeconds(4));
        Assert.Contains(_vm.Marcadores, m => m.ExclusaoRecente);
        _relogio.Avancar(TimeSpan.FromSeconds(1));
        Assert.DoesNotContain(_vm.Marcadores, m => m.ExclusaoRecente);
    }

    [Fact]
    public async Task Falha_ao_desfazer_diz_que_o_marcador_continua_excluido_e_nao_o_recoloca()
    {
        await AbrirAsync(340, 10);
        await _vm.ExcluirMarcadorCommand.ExecuteAsync(_vm.Marcadores[0]);
        _reinserir.Falhar = true;

        await _vm.DesfazerExclusaoCommand.ExecuteAsync(_vm.Marcadores.Single(m => m.ExclusaoRecente));

        Assert.Equal("Não deu para desfazer. O marcador da p. 10 continua excluído.", _vm.AvisoDeMarcador!.Completo);
        Assert.Empty(Paginas);
    }

    [Fact]
    public async Task Ctrl_D_na_mesma_pagina_durante_o_desfazer_marca_de_novo_e_tira_a_linha_de_desfazer()
    {
        await AbrirAsync(340, 1);
        await _vm.ExcluirMarcadorCommand.ExecuteAsync(_vm.Marcadores[0]);
        Assert.Contains(_vm.Marcadores, m => m.ExclusaoRecente);

        await _vm.AlternarMarcadorCommand.ExecuteAsync(null); // Ctrl+D na p. 1

        Assert.DoesNotContain(_vm.Marcadores, m => m.ExclusaoRecente);
        Assert.Equal([1], Paginas);
    }

    [Fact]
    public async Task Fechar_o_painel_ou_sair_do_livro_deixa_a_exclusao_valendo()
    {
        await AbrirAsync(340, 10, 20);
        await _vm.ExcluirMarcadorCommand.ExecuteAsync(_vm.Marcadores[0]);
        _vm.DispensarDesfazeres();
        Assert.DoesNotContain(_vm.Marcadores, m => m.ExclusaoRecente);

        await _vm.ExcluirMarcadorCommand.ExecuteAsync(_vm.Marcadores[0]);
        await _vm.VoltarAsync();
        Assert.Empty(_vm.Marcadores);
        Assert.Equal(0, _reinserir.Chamadas);
    }

    [Fact]
    public async Task Desfazer_e_idempotente_e_a_segunda_vez_nao_duplica()
    {
        await AbrirAsync(340, 10);
        await _vm.ExcluirMarcadorCommand.ExecuteAsync(_vm.Marcadores[0]);
        var linha = _vm.Marcadores.Single(m => m.ExclusaoRecente);

        await _vm.DesfazerExclusaoCommand.ExecuteAsync(linha);
        await _vm.DesfazerExclusaoCommand.ExecuteAsync(linha);

        Assert.Equal([10], Paginas);
        Assert.Equal(1, _reinserir.Chamadas);
    }
}
