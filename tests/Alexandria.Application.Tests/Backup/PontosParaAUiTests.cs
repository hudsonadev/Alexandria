using Alexandria.Application.Armazenamento;
using Alexandria.Application.Backup;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Tests.Backup;

internal sealed class ImportacaoFalsa : IImportarLivros
{
    public EstadoDoLote Estado { get; set; } = EstadoDoLote.Ociosa;

    public Task<Resultado<ResumoDoLote>> ExecutarAsync(
        IReadOnlyList<string> caminhos, IResolvedorDeDuplicata? duplicatas, IProgress<ProgressoDoLote>? progresso, CancellationToken ct) =>
        throw new NotSupportedException();
}

internal sealed class ArquivosDosLivrosFalso : IConsultasDeArquivosDosLivros
{
    public List<ArquivoDoLivro> Arquivos { get; } = [];

    public bool Falhar { get; set; }

    public int Leituras { get; private set; }

    public Task<IReadOnlyList<ArquivoDoLivro>> ListarAsync(CancellationToken ct)
    {
        Leituras++;
        return Falhar ? throw new FalhaDePersistenciaException("banco") : Task.FromResult<IReadOnlyList<ArquivoDoLivro>>(Arquivos.ToList());
    }
}

/// <summary>Relogio manual para o cache de existencia dos PDFs.</summary>
internal sealed class RelogioManual : TimeProvider
{
    public DateTimeOffset Agora { get; set; } = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Agora;
}

internal sealed class ConsultasDeEstanteFalsas(IReadOnlyList<LivroResumo> livros, LivroResumo? ultimo = null) : IConsultasDeLivros
{
    public Task<Livro?> ObterAsync(LivroId id, CancellationToken ct) => throw new NotSupportedException();

    public Task<Livro?> ObterPorHashAsync(HashSha256 hash, CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<Livro>> ListarAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<int> ContarAsync(CancellationToken ct) => Task.FromResult(livros.Count);

    public Task<IReadOnlyList<LivroResumo>> ListarResumosAsync(ConsultaLivros consulta, CancellationToken ct) => Task.FromResult(livros);

    public Task<int> ContarCorrespondentesAsync(string? texto, CancellationToken ct) => Task.FromResult(livros.Count);

    public Task<LivroResumo?> ObterUltimoLidoAsync(CancellationToken ct) => Task.FromResult(ultimo);

    public Task<ContagemRemocao> ContarDependentesAsync(LivroId id, CancellationToken ct) => throw new NotSupportedException();
}

internal sealed class ReiniciadorQueFalha : IReiniciadorDoApp
{
    public int Pedidos { get; private set; }

    public Resultado Reiniciar()
    {
        Pedidos++;
        return Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.ReinicioFalhou));
    }
}

/// <summary>E6-5: os seis pontos que a interface precisa (importacao em andamento, reinicio que falha, livros sem PDF, aviso ambiguo).</summary>
public class PontosParaAUiTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "alexandria-tests", Guid.NewGuid().ToString("N"));
    private readonly CoordenadorDeBackup _coordenador = new();
    private readonly CriarBackupFalso _criar = new();
    private readonly RestaurarFalso _restaurar = new();
    private readonly ImportacaoFalsa _importacao = new();
    private readonly ArquivosDosLivrosFalso _arquivos = new();
    private readonly ArmazenamentoFalso _armazenamento = new(new Trilha());
    private readonly RelogioManual _relogio = new();
    private readonly ServicoDeBackup _servico;
    private readonly string _destino;

    public PontosParaAUiTests()
    {
        _destino = Path.Combine(_raiz, "destino");
        Directory.CreateDirectory(_destino);
        _servico = new ServicoDeBackup(
            _criar, new InspecionarFalso(), _restaurar, _coordenador, new ConfiguracaoEmMemoria(), new AvisosEmMemoria(), null,
            _importacao, new VerificadorDePdfs(_arquivos, _armazenamento, _relogio));
    }

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    private static ArquivoDoLivro Arquivo(string titulo) => new(LivroId.Novo(DateTimeOffset.UnixEpoch), titulo, $"livros/{Guid.NewGuid():N}/{titulo}.pdf");

    private static LivroResumo Resumo(LivroId id, string titulo) =>
        new(id, titulo, null, 10, SituacaoTexto.NaoIndexado, DateTimeOffset.UnixEpoch, null, null);

    // ------------------------------------------------ (1) importacao em andamento

    [Theory]
    [InlineData(EstadoDoLote.EmAndamento)]
    [InlineData(EstadoDoLote.AguardandoDecisao)]
    [InlineData(EstadoDoLote.Cancelando)]
    public async Task Importacao_em_andamento_impede_backup_e_restauracao_sem_iniciar_nada(EstadoDoLote estado)
    {
        _importacao.Estado = estado;

        var backup = await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);
        var restauracao = await _servico.RestaurarAsync("x.alexandria-backup", null, CancellationToken.None);

        Assert.True(_servico.ImportacaoEmAndamento);
        Assert.Equal(CodigosDeErro.Backup.Ocupado, backup.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Backup.Ocupado, restauracao.Erro.Codigo);
        Assert.Contains("importacao", backup.Erro.Mensagem);
        Assert.Equal(0, _criar.Chamadas);
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
        Assert.Equal("Backup e restauracao indisponiveis ate a importacao terminar.", _servico.MotivoDeBackupIndisponivel);
    }

    [Theory]
    [InlineData(EstadoDoLote.Ociosa)]
    [InlineData(EstadoDoLote.Concluida)]
    public async Task Sem_importacao_em_andamento_o_backup_roda_e_nao_ha_motivo(EstadoDoLote estado)
    {
        _importacao.Estado = estado;

        Assert.False(_servico.ImportacaoEmAndamento);
        Assert.Null(_servico.MotivoDeBackupIndisponivel);
        Assert.True((await _servico.FazerBackupAsync(_destino, null, CancellationToken.None)).Sucesso);
    }

    [Fact]
    public async Task Motivo_de_backup_indisponivel_acompanha_o_estado_do_coordenador()
    {
        var tcs = new TaskCompletionSource<Resultado<InfoBackup>>();
        _criar.Comportamento = (_, _, _) => tcs.Task;

        var tarefa = _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.Equal("Backup e restauracao indisponiveis ate o backup terminar.", _servico.MotivoDeBackupIndisponivel);
        tcs.SetResult(Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(_destino)));
        await tarefa;
        Assert.Null(_servico.MotivoDeBackupIndisponivel);

        await _servico.RestaurarAsync("x.alexandria-backup", null, CancellationToken.None);
        Assert.Equal(EstadoDoBackup.AguardandoReinicio, _servico.Estado);
        Assert.Contains("agendada", _servico.MotivoDeBackupIndisponivel);
    }

    // ------------------------------------------------ (3) reinicio que falha

    [Fact]
    public async Task Reinicio_que_falha_devolve_codigo_tipado_e_a_restauracao_segue_agendada_e_cancelavel()
    {
        var reiniciador = new ReiniciadorQueFalha();
        var agendada = await _servico.RestaurarAsync("x.alexandria-backup", null, CancellationToken.None);

        var reinicio = reiniciador.Reiniciar();

        Assert.True(reinicio.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.ReinicioFalhou, reinicio.Erro.Codigo);
        Assert.Equal(EstadoDoBackup.AguardandoReinicio, _servico.Estado);
        Assert.Equal(agendada.Valor.Id, _servico.RestauracaoAgendadaAtual!.Id);
        Assert.NotNull(_coordenador.RecusarEscrita(TipoDeEscrita.Conteudo));

        var cancelada = await _servico.CancelarRestauracaoAgendadaAsync(agendada.Valor.Id, CancellationToken.None);

        Assert.True(cancelada.Sucesso);
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
        Assert.Null(_coordenador.RecusarEscrita(TipoDeEscrita.Estrutural));
    }

    // ------------------------------------------------ (4) livros sem PDF

    [Fact]
    public async Task Consulta_de_livros_sem_pdf_traz_contagem_e_titulos_em_ordem_sem_caminho()
    {
        var a = Arquivo("Odisseia");
        var b = Arquivo("Elementos");
        var c = Arquivo("Hagakure");
        _arquivos.Arquivos.AddRange([a, b, c]);
        _armazenamento.Biblioteca[c.ArquivoRelativo] = [1]; // este existe

        var r = await _servico.ConsultarLivrosSemPdfAsync(CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(2, r.Valor.Total);
        Assert.Equal(["Elementos", "Odisseia"], r.Valor.Livros.Select(l => l.Titulo));
        Assert.Equal(b.Id, r.Valor.Livros[0].Id);
    }

    [Fact]
    public async Task Consulta_de_livros_sem_pdf_com_tudo_presente_ou_sem_verificador_devolve_nenhum()
    {
        var a = Arquivo("Odisseia");
        _arquivos.Arquivos.Add(a);
        _armazenamento.Biblioteca[a.ArquivoRelativo] = [1];
        var semVerificador = new ServicoDeBackup(_criar, new InspecionarFalso(), _restaurar, _coordenador, new ConfiguracaoEmMemoria(), new AvisosEmMemoria());

        Assert.Equal(0, (await _servico.ConsultarLivrosSemPdfAsync(CancellationToken.None)).Valor.Total);
        Assert.Equal(0, (await semVerificador.ConsultarLivrosSemPdfAsync(CancellationToken.None)).Valor.Total);
    }

    [Fact]
    public async Task Consulta_de_livros_sem_pdf_com_banco_recusando_falha_tipada()
    {
        _arquivos.Falhar = true;

        var r = await _servico.ConsultarLivrosSemPdfAsync(CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoLer, r.Erro.Codigo);
    }

    [Fact]
    public async Task A_lista_de_ausentes_e_limitada_mas_a_contagem_e_completa()
    {
        for (var i = 0; i < VerificadorDePdfs.LimiteDaLista + 5; i++)
        {
            _arquivos.Arquivos.Add(Arquivo($"Livro {i:D4}"));
        }

        var r = await _servico.ConsultarLivrosSemPdfAsync(CancellationToken.None);

        Assert.Equal(VerificadorDePdfs.LimiteDaLista + 5, r.Valor.Total);
        Assert.Equal(VerificadorDePdfs.LimiteDaLista, r.Valor.Livros.Count);
    }

    // ------------------------------------------------ (6) PdfAusente na Estante

    [Fact]
    public async Task Estante_marca_pdf_ausente_so_nos_livros_sem_arquivo_e_na_faixa_continuar()
    {
        var presente = Arquivo("Presente");
        var ausente = Arquivo("Ausente");
        _arquivos.Arquivos.AddRange([presente, ausente]);
        _armazenamento.Biblioteca[presente.ArquivoRelativo] = [1];
        var consultas = new ConsultasDeEstanteFalsas(
            [Resumo(presente.Id, "Presente"), Resumo(ausente.Id, "Ausente")], Resumo(ausente.Id, "Ausente"));
        var estante = new ConsultarEstante(consultas, NullLogger<ConsultarEstante>.Instance, new VerificadorDePdfs(_arquivos, _armazenamento, _relogio));

        var r = await estante.ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None);

        Assert.False(r.Valor.Livros.Single(l => l.Id == presente.Id).PdfAusente);
        Assert.True(r.Valor.Livros.Single(l => l.Id == ausente.Id).PdfAusente);
        Assert.True(r.Valor.Continuar!.PdfAusente);
    }

    [Fact]
    public async Task Estante_sem_verificador_ou_com_banco_recusando_nao_marca_nada_e_nao_falha()
    {
        var a = Arquivo("A");
        var consultas = new ConsultasDeEstanteFalsas([Resumo(a.Id, "A")]);
        var sem = await new ConsultarEstante(consultas, NullLogger<ConsultarEstante>.Instance).ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None);
        _arquivos.Falhar = true;
        var recusando = await new ConsultarEstante(consultas, NullLogger<ConsultarEstante>.Instance, new VerificadorDePdfs(_arquivos, _armazenamento, _relogio))
            .ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None);

        Assert.False(sem.Valor.Livros[0].PdfAusente);
        Assert.True(recusando.Sucesso);
        Assert.False(recusando.Valor.Livros[0].PdfAusente);
    }

    [Fact]
    public async Task A_existencia_do_arquivo_fica_em_cache_curto_e_depois_e_conferida_de_novo()
    {
        var a = Arquivo("A");
        _arquivos.Arquivos.Add(a);
        var verificador = new VerificadorDePdfs(_arquivos, _armazenamento, _relogio);
        var ids = new[] { a.Id };

        Assert.Single(await verificador.AusentesEntreAsync(ids, CancellationToken.None)); // ausente
        _armazenamento.Biblioteca[a.ArquivoRelativo] = [1]; // aparece, mas o cache ainda vale
        Assert.Single(await verificador.AusentesEntreAsync(ids, CancellationToken.None));
        _relogio.Agora += VerificadorDePdfs.ValidadeDoCache + TimeSpan.FromSeconds(1);

        Assert.Empty(await verificador.AusentesEntreAsync(ids, CancellationToken.None));
    }
}
