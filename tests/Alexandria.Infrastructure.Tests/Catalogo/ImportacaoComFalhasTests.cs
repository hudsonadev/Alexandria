using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Extracao;
using Alexandria.Infrastructure.Tests.Extracao;
using Alexandria.Infrastructure.Tests.Fixtures;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>
/// Falha, cancelamento e "queda" injetados em CADA passo do fluxo 4.1, com disco e SQLite de verdade por baixo.
/// Em todos, a invariante e a mesma: nada em staging e os PDFs em livros\ sao exatamente os livros do banco.
/// </summary>
public sealed class ImportacaoComFalhasTests : IDisposable
{
    private readonly AmbienteDeImportacao _ambiente = new();
    private readonly string _origem;

    public ImportacaoComFalhasTests()
    {
        _origem = _ambiente.Disco.CriarOrigem("livro.pdf", PdfsSinteticos.Obter("quarenta-paginas.pdf").Bytes);
    }

    public void Dispose() => _ambiente.Dispose();

    public static TheoryData<string> Passos() => new(Passo.Todos);

    public static TheoryData<string> PassosComBanco() => new(Passo.AbrirBanco, Passo.AntesDeAdicionar, Passo.DepoisDeAdicionar, Passo.AntesDoCommit);

    [Theory]
    [MemberData(nameof(Passos))]
    public async Task Defeito_em_qualquer_passo_propaga_e_deixa_disco_e_banco_consistentes(string passo)
    {
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Lancar(passo, new InvalidOperationException("defeito injetado")) };

        await Assert.ThrowsAsync<InvalidOperationException>(() => _ambiente.Importar(ganchos).ExecutarAsync(_origem, CancellationToken.None));

        Assert.Contains(passo, ganchos.Passados);
        _ambiente.AssertConsistente(0);
    }

    [Theory]
    [MemberData(nameof(PassosComBanco))]
    public async Task Falha_esperada_do_banco_em_qualquer_passo_desfaz_o_pdf_ja_movido_e_devolve_erro_tipado(string passo)
    {
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Lancar(passo, new FalhaDePersistenciaException("falha injetada")) };

        var resultado = await _ambiente.Importar(ganchos).ExecutarAsync(_origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, resultado.Erro.Codigo);
        Assert.Contains(Passo.ConfirmarArquivo, ganchos.Passados); // o arquivo CHEGOU a ser movido antes da falha
        _ambiente.AssertConsistente(0);
    }

    [Fact]
    public async Task Falha_depois_de_inserir_as_duas_linhas_e_antes_do_commit_nao_deixa_linha_nenhuma()
    {
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Lancar(Passo.AntesDoCommit, new FalhaDePersistenciaException("falha")) };

        await _ambiente.Importar(ganchos).ExecutarAsync(_origem, CancellationToken.None);

        using var conexao = _ambiente.AbrirBanco();
        Assert.Equal(0, conexao.Escalar<int>("SELECT count(*) FROM book"));
        Assert.Equal(0, conexao.Escalar<int>("SELECT count(*) FROM book_file"));
    }

    [Theory]
    [MemberData(nameof(Passos))]
    public async Task Cancelar_em_qualquer_passo_limpa_tudo_e_lanca_cancelamento(string passo)
    {
        using var cancelamento = new CancellationTokenSource();
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Em(passo, () => cancelamento.CancelAsync()) };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _ambiente.Importar(ganchos).ExecutarAsync(_origem, cancelamento.Token));

        _ambiente.AssertConsistente(0);
        Assert.Empty(await _ambiente.Consultas.ListarAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Cancelar_durante_a_inspecao_mata_o_extrator_e_limpa_tudo()
    {
        using var cancelamento = new CancellationTokenSource();
        var extratorTravado = ExecutaveisDeTeste.ClienteFalso(TimeSpan.FromMinutes(1), null, "--falso-dormir");
        var ganchos = new Ganchos { AoChegarEm = Ganchos.Em(Passo.Inspecionar, () => { cancelamento.CancelAfter(300); return Task.CompletedTask; }) };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _ambiente.Importar(ganchos, extratorTravado).ExecutarAsync(_origem, cancelamento.Token));

        _ambiente.AssertConsistente(0);
    }

    [Theory]
    [InlineData("--falso-sem-fim", "extrator_caiu")]
    [InlineData("--falso-json-invalido", "extrator_resposta_invalida")]
    public async Task Extrator_que_falha_ou_responde_errado_nao_deixa_livro_nem_arquivo(string modo, string codigo)
    {
        var extrator = ExecutaveisDeTeste.ClienteFalso(null, null, modo);

        var resultado = await _ambiente.Importar(extrator: extrator).ExecutarAsync(_origem, CancellationToken.None);

        Assert.Equal(codigo, resultado.Erro.Codigo.Valor);
        _ambiente.AssertConsistente(0);
    }

    [Fact]
    public async Task Extrator_travado_estoura_o_prazo_e_nao_deixa_nada()
    {
        var extrator = ExecutaveisDeTeste.ClienteFalso(TimeSpan.FromMilliseconds(800), null, "--falso-dormir");

        var resultado = await _ambiente.Importar(extrator: extrator).ExecutarAsync(_origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Extracao.ExtratorTempoEsgotado, resultado.Erro.Codigo);
        _ambiente.AssertConsistente(0);
    }

    [Fact]
    public async Task Extrator_ausente_e_falha_tipada_e_nada_entra()
    {
        var extrator = new ExtratorEmProcessoSeparado(new OpcoesDoExtrator(Path.Combine(_ambiente.Disco.Raiz, "nao-existe", "Alexandria.Extractor.exe")));

        var resultado = await _ambiente.Importar(extrator: extrator).ExecutarAsync(_origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Extracao.ExtratorIndisponivel, resultado.Erro.Codigo);
        _ambiente.AssertConsistente(0);
    }

    [Fact]
    public async Task Banco_ocupado_por_outro_escritor_desfaz_o_pdf_ja_movido()
    {
        using (var externo = _ambiente.AbrirBanco())
        {
            externo.Executar("BEGIN IMMEDIATE");

            var resultado = await _ambiente.Importar().ExecutarAsync(_origem, CancellationToken.None); // espera o busy_timeout de 5 s

            Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, resultado.Erro.Codigo);
            externo.Executar("ROLLBACK");
        }

        _ambiente.AssertConsistente(0);

        var depois = await _ambiente.Importar().ExecutarAsync(_origem, CancellationToken.None); // o sistema segue utilizavel
        Assert.Equal(DesfechoDaImportacao.Importado, depois.Valor.Desfecho);
        _ambiente.AssertConsistente(1);
    }

    [Fact]
    public async Task Staging_que_some_antes_de_confirmar_vira_erro_tipado_e_nada_entra()
    {
        var ganchos = new Ganchos
        {
            AoChegarEm = Ganchos.Em(Passo.ConfirmarArquivo, () =>
            {
                foreach (var arquivo in _ambiente.Disco.ArquivosDeStaging())
                {
                    File.Delete(arquivo); // o antivirus (ou o usuario) apagou a copia temporaria
                }

                return Task.CompletedTask;
            }),
        };

        var resultado = await _ambiente.Importar(ganchos).ExecutarAsync(_origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.StagingInexistente, resultado.Erro.Codigo);
        _ambiente.AssertConsistente(0);
    }

    // ---------------------------------------------------------------- queda do processo (nada de finally: o processo morreu)

    /// <summary>
    /// Simula a queda parando o fluxo no passo (o gancho nunca volta) e "reiniciando" o app: um novo armazenamento sobre as
    /// mesmas pastas roda a limpeza de partida. O fluxo preso e cancelado so no fim, para liberar a thread do teste.
    /// </summary>
    private async Task<(Task Preso, CancellationTokenSource Soltar)> ParadoEmAsync(string passo)
    {
        var chegou = new TaskCompletionSource();
        var soltar = new CancellationTokenSource();
        var ganchos = new Ganchos
        {
            AoChegarEm = Ganchos.Em(passo, async () =>
            {
                chegou.SetResult();
                await Task.Delay(Timeout.Infinite, soltar.Token);
            }),
        };
        var preso = Task.Run(() => _ambiente.Importar(ganchos).ExecutarAsync(_origem, CancellationToken.None));
        await chegou.Task.WaitAsync(TimeSpan.FromSeconds(30));
        return (preso, soltar);
    }

    private async Task<int> ReiniciarELimparAsync()
    {
        var novoProcesso = new ArmazenamentoDeArquivos(_ambiente.Disco.Pastas, _ambiente.Disco.Lixeira);
        return await novoProcesso.LimparStagingOrfaoAsync(CancellationToken.None);
    }

    [Theory]
    [InlineData(Passo.Duplicata)]
    [InlineData(Passo.Inspecionar)]
    [InlineData(Passo.ConfirmarArquivo)]
    public async Task Queda_antes_de_mover_o_pdf_a_limpeza_da_partida_deixa_tudo_consistente(string passo)
    {
        var (preso, soltar) = await ParadoEmAsync(passo);

        Assert.Single(_ambiente.Disco.ArquivosDeStaging()); // o .part ficou para tras, como numa queda de verdade
        var removidos = await ReiniciarELimparAsync();

        Assert.Equal(1, removidos);
        _ambiente.AssertConsistente(0);

        await soltar.CancelAsync(); // libera o fluxo preso do teste
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preso);
    }

    [Theory]
    [InlineData(Passo.AbrirBanco)]
    [InlineData(Passo.AntesDeAdicionar)]
    [InlineData(Passo.DepoisDeAdicionar)]
    [InlineData(Passo.AntesDoCommit)]
    public async Task Queda_depois_de_mover_o_pdf_e_antes_do_commit_nunca_deixa_livro_sem_arquivo_e_o_orfao_e_o_unico_residuo(string passo)
    {
        var (preso, soltar) = await ParadoEmAsync(passo);

        // "Reinicio": o banco e aberto por outra conexao. Nada foi confirmado, entao nao ha livro (nem em AntesDoCommit).
        Assert.Equal(0, await _ambiente.Consultas.ContarAsync(CancellationToken.None));
        Assert.Empty(_ambiente.Disco.ArquivosDeStaging()); // o staging ja foi movido
        // Limite conhecido (ARCHITECTURE 4.1: "arquivos orfaos em livros\ nao sao apagados automaticamente", DEC-018 D2):
        // o PDF ja movido fica em livros\ sem linha no banco. Janela de milissegundos; nao e apagado na partida.
        Assert.Single(_ambiente.PdfsGerenciados());

        await soltar.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preso);
        _ambiente.AssertConsistente(0); // com o fluxo vivo e cancelado, a limpeza normal remove o PDF: sem residuo
    }
}
