using Alexandria.Application.Backup;
using Alexandria.Application.Backup.Guardas;
using Alexandria.Application.Capas;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Backup;

/// <summary>Todos os casos de uso guardados numa classe so: cada chamada conta e devolve uma falha propria (que prova que a chamada passou).</summary>
public sealed class UsosFalsos :
    IImportarUmLivro, IImportarLivros, IRemoverLivro, IEditarMetadados,
    ISalvarPosicao, IAlternarMarcador, IExcluirMarcador, IReinserirMarcador, ICriarDestaque, IExcluirDestaque,
    IExcluirDestaqueComDesfazer, IDesfazerExclusaoDeDestaque,
    ICriarNota, IAtualizarNota, IExcluirNota, IDefinirCapaDoLivro
{
    public static readonly CodigoErro Passou = new("interno_chamado");

    public int Chamadas { get; private set; }

    public EstadoDoLote Estado => default;

    private Task<Resultado<T>> Responder<T>()
    {
        Chamadas++;
        return Task.FromResult(Resultado<T>.Falha(new Erro(Passou, "passou")));
    }

    Task<Resultado<ResultadoDaImportacao>> IImportarUmLivro.ExecutarAsync(string caminhoOrigem, CancellationToken ct) => Responder<ResultadoDaImportacao>();

    Task<Resultado<ResultadoDaImportacao>> IImportarUmLivro.ExecutarAsync(string caminhoOrigem, bool aceitarDuplicata, IProgress<AndamentoDoLivro>? andamento, CancellationToken ct) =>
        Responder<ResultadoDaImportacao>();

    Task<Resultado<ResumoDoLote>> IImportarLivros.ExecutarAsync(IReadOnlyList<string> caminhos, IResolvedorDeDuplicata? duplicatas, IProgress<ProgressoDoLote>? progresso, CancellationToken ct) =>
        Responder<ResumoDoLote>();

    Task<Resultado<RelatorioRemocao>> IRemoverLivro.ExecutarAsync(LivroId id, ModoRemocao modo, CancellationToken ct) => Responder<RelatorioRemocao>();

    Task<Resultado<Livro>> IEditarMetadados.ExecutarAsync(LivroId id, MetadadosEditaveis novos, CancellationToken ct) => Responder<Livro>();

    Task<Resultado> ISalvarPosicao.ExecutarAsync(LivroId livro, PontoDeLeitura ponto, CancellationToken ct)
    {
        Chamadas++;
        return Task.FromResult(Resultado.Falha(new Erro(Passou, "passou")));
    }

    Task<Resultado<EstadoDoMarcador>> IAlternarMarcador.ExecutarAsync(LivroId livro, NumeroPagina pagina, CancellationToken ct) => Responder<EstadoDoMarcador>();

    Task<Resultado<MarcasDoLivro>> IExcluirMarcador.ExecutarAsync(LivroId livro, Guid marcadorId, CancellationToken ct) => Responder<MarcasDoLivro>();

    Task<Resultado<MarcasDoLivro>> IReinserirMarcador.ExecutarAsync(LivroId livro, Guid marcadorId, NumeroPagina pagina, DateTimeOffset criadoEm, CancellationToken ct) =>
        Responder<MarcasDoLivro>();

    Task<Resultado<ResultadoDoDestaque>> ICriarDestaque.ExecutarAsync(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, CancellationToken ct) =>
        Responder<ResultadoDoDestaque>();

    Task<Resultado<DestaquesDoLivro>> IExcluirDestaque.ExecutarAsync(LivroId livro, Guid destaqueId, CancellationToken ct) => Responder<DestaquesDoLivro>();

    Task<Resultado<ExclusaoDeDestaque>> IExcluirDestaqueComDesfazer.ExecutarAsync(LivroId livro, Guid destaqueId, CancellationToken ct) => Responder<ExclusaoDeDestaque>();

    Task<Resultado<DestaquesDoLivro>> IDesfazerExclusaoDeDestaque.ExecutarAsync(InstantaneoDeDestaque instantaneo, CancellationToken ct) => Responder<DestaquesDoLivro>();

    Task<Resultado<NotaDaSelecao>> ICriarNota.DeSelecaoAsync(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, CancellationToken ct) => Responder<NotaDaSelecao>();

    Task<Resultado<NotaObtida>> ICriarNota.DePaginaAsync(LivroId livro, NumeroPagina pagina, CancellationToken ct) => Responder<NotaObtida>();

    Task<Resultado<NotaObtida>> ICriarNota.DoDestaqueAsync(LivroId livro, Guid destaqueId, CancellationToken ct) => Responder<NotaObtida>();

    Task<Resultado<NotaDoLivro>> IAtualizarNota.ExecutarAsync(LivroId livro, Guid notaId, string corpo, CancellationToken ct) => Responder<NotaDoLivro>();

    Task<Resultado<NotasDoLivro>> IExcluirNota.ExecutarAsync(LivroId livro, Guid notaId, CancellationToken ct) => Responder<NotasDoLivro>();

    Task<Resultado<CapaDoLivro>> IDefinirCapaDoLivro.ExecutarAsync(LivroId id, EscolhaDaCapa escolha, CancellationToken ct) => Responder<CapaDoLivro>();

    Task<Resultado<CapaDoLivro>> IDefinirCapaDoLivro.EscolherPaginaAsync(LivroId id, int pagina, CancellationToken ct) => Responder<CapaDoLivro>();
}

/// <summary>Cada caso de uso guardado recusa conforme o estado do coordenador e libera ao fim; o caso de uso de verdade nao e chamado quando recusa.</summary>
public class GuardasDeEscritaTests
{
    /// <summary>Um caso: nome, tipo de escrita e como chamar o caso de uso guardado (devolve o codigo do erro que voltou).</summary>
    public sealed record Caso(string Nome, TipoDeEscrita Tipo, Func<ICoordenadorDeBackup, UsosFalsos, Task<CodigoErro>> Chamar)
    {
        public override string ToString() => Nome;
    }

    private static async Task<CodigoErro> Codigo<T>(Task<Resultado<T>> tarefa) => (await tarefa).Erro.Codigo;

    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly LivroId Livro = default;
    private static readonly NumeroPagina Pagina = default;

    private static readonly InstantaneoDeDestaque UmInstantaneo = new(
        new Destaque(Guid.NewGuid(), LivroId.Novo(DateTimeOffset.UnixEpoch), new NumeroPagina(1), [new RetanguloNormalizado(0.1, 0.1, 0.5, 0.2)], "trecho", 1, DateTimeOffset.UnixEpoch),
        new HashSha256(new string('a', 64)), "gold", "", "", EstadosDaAncora.Ok, null, null, null, DateTimeOffset.UnixEpoch, tinhaNota: false);

    public static IEnumerable<object[]> Casos()
    {
        Caso[] casos =
        [
            new("ImportarUmLivro", TipoDeEscrita.Estrutural, (c, f) => Codigo(new ImportarUmLivroGuardado(f, c).ExecutarAsync("a.pdf", Ct))),
            new("ImportarUmLivro (duplicata)", TipoDeEscrita.Estrutural, (c, f) => Codigo(new ImportarUmLivroGuardado(f, c).ExecutarAsync("a.pdf", true, null, Ct))),
            new("ImportarLivros", TipoDeEscrita.Estrutural, (c, f) => Codigo(new ImportarLivrosGuardado(f, c).ExecutarAsync(["a.pdf"], null, null, Ct))),
            new("RemoverLivro", TipoDeEscrita.Estrutural, (c, f) => Codigo(new RemoverLivroGuardado(f, c).ExecutarAsync(Livro, ModoRemocao.SoDaBiblioteca, Ct))),
            new("EditarMetadados", TipoDeEscrita.Estrutural, (c, f) => Codigo(new EditarMetadadosGuardado(f, c).ExecutarAsync(Livro, new MetadadosEditaveis("t", "a"), Ct))),
            new("SalvarPosicao", TipoDeEscrita.Conteudo, async (c, f) => (await new SalvarPosicaoGuardado(f, c).ExecutarAsync(Livro, default, Ct)).Erro.Codigo),
            new("AlternarMarcador", TipoDeEscrita.Conteudo, (c, f) => Codigo(new AlternarMarcadorGuardado(f, c).ExecutarAsync(Livro, Pagina, Ct))),
            new("ExcluirMarcador", TipoDeEscrita.Conteudo, (c, f) => Codigo(new ExcluirMarcadorGuardado(f, c).ExecutarAsync(Livro, Guid.NewGuid(), Ct))),
            new("ReinserirMarcador", TipoDeEscrita.Conteudo, (c, f) => Codigo(new ReinserirMarcadorGuardado(f, c).ExecutarAsync(Livro, Guid.NewGuid(), Pagina, DateTimeOffset.UtcNow, Ct))),
            new("CriarDestaque", TipoDeEscrita.Conteudo, (c, f) => Codigo(new CriarDestaqueGuardado(f, c).ExecutarAsync(Livro, [], Ct))),
            new("ExcluirDestaque", TipoDeEscrita.Conteudo, (c, f) => Codigo(new ExcluirDestaqueGuardado(f, c).ExecutarAsync(Livro, Guid.NewGuid(), Ct))),
            new("ExcluirDestaqueComDesfazer", TipoDeEscrita.Conteudo, (c, f) => Codigo(new ExcluirDestaqueComDesfazerGuardado(f, c).ExecutarAsync(Livro, Guid.NewGuid(), Ct))),
            new("DesfazerExclusaoDeDestaque", TipoDeEscrita.Conteudo, (c, f) => Codigo(new DesfazerExclusaoDeDestaqueGuardado(f, c).ExecutarAsync(UmInstantaneo, Ct))),
            new("CriarNota.DeSelecao", TipoDeEscrita.Conteudo, (c, f) => Codigo(new CriarNotaGuardado(f, c).DeSelecaoAsync(Livro, [], Ct))),
            new("CriarNota.DePagina", TipoDeEscrita.Conteudo, (c, f) => Codigo(new CriarNotaGuardado(f, c).DePaginaAsync(Livro, Pagina, Ct))),
            new("CriarNota.DoDestaque", TipoDeEscrita.Conteudo, (c, f) => Codigo(new CriarNotaGuardado(f, c).DoDestaqueAsync(Livro, Guid.NewGuid(), Ct))),
            new("AtualizarNota", TipoDeEscrita.Conteudo, (c, f) => Codigo(new AtualizarNotaGuardado(f, c).ExecutarAsync(Livro, Guid.NewGuid(), "x", Ct))),
            new("ExcluirNota", TipoDeEscrita.Conteudo, (c, f) => Codigo(new ExcluirNotaGuardado(f, c).ExecutarAsync(Livro, Guid.NewGuid(), Ct))),
            new("DefinirCapaDoLivro", TipoDeEscrita.Conteudo, (c, f) => Codigo(new DefinirCapaDoLivroGuardado(f, c).ExecutarAsync(Livro, EscolhaDaCapa.Desenhada, Ct))),
            new("DefinirCapaDoLivro.EscolherPagina", TipoDeEscrita.Conteudo, (c, f) => Codigo(new DefinirCapaDoLivroGuardado(f, c).EscolherPaginaAsync(Livro, 3, Ct))),
        ];
        return casos.Select(c => new object[] { c });
    }

    private static bool Recusa(EstadoDoBackup estado, TipoDeEscrita tipo) =>
        estado switch
        {
            EstadoDoBackup.Ocioso => false,
            EstadoDoBackup.AguardandoReinicio => true,
            _ => tipo == TipoDeEscrita.Estrutural,
        };

    [Theory]
    [MemberData(nameof(Casos))]
    public async Task Cada_caso_de_uso_recusa_conforme_o_estado_e_so_chama_o_de_verdade_quando_libera(Caso caso)
    {
        foreach (var estado in Enum.GetValues<EstadoDoBackup>())
        {
            var coordenador = new CoordenadorDeBackup();
            var falso = new UsosFalsos();
            using var _ = CoordenadorDeBackupTests.LevarAo(coordenador, estado);

            var codigo = await caso.Chamar(coordenador, falso);

            if (Recusa(estado, caso.Tipo))
            {
                Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, codigo);
                Assert.Equal(0, falso.Chamadas);
            }
            else
            {
                Assert.Equal(UsosFalsos.Passou, codigo);
                Assert.Equal(1, falso.Chamadas);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public async Task Cada_caso_de_uso_libera_ao_fim_do_backup_por_qualquer_caminho_e_nunca_fica_preso(Caso caso)
    {
        var coordenador = new CoordenadorDeBackup();
        var falso = new UsosFalsos();
        foreach (var terminar in new Action<IOperacaoDeBackup>[] { o => o.Concluir(), o => o.Falhar(), o => o.Cancelar(), o => o.Dispose() })
        {
            var operacao = coordenador.Iniciar(TipoDeOperacaoDeBackup.Backup).Valor;
            var durante = await caso.Chamar(coordenador, falso);
            terminar(operacao);
            var depois = await caso.Chamar(coordenador, falso);

            Assert.Equal(caso.Tipo == TipoDeEscrita.Estrutural ? CodigosDeErro.Backup.OperacaoBloqueada : UsosFalsos.Passou, durante);
            Assert.Equal(UsosFalsos.Passou, depois);
        }
    }

    [Fact]
    public async Task Restauracao_agendada_desfeita_libera_de_novo_tudo_o_que_grava()
    {
        var coordenador = new CoordenadorDeBackup();
        var falso = new UsosFalsos();
        var operacao = coordenador.Iniciar(TipoDeOperacaoDeBackup.Restauracao).Valor;
        var id = Guid.NewGuid();
        operacao.ConcluirAguardandoReinicio(id);

        Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, await Codigo(new AtualizarNotaGuardado(falso, coordenador).ExecutarAsync(Livro, Guid.NewGuid(), "x", Ct)));
        coordenador.DesistirDaRestauracaoAgendada(id);

        Assert.Equal(UsosFalsos.Passou, await Codigo(new AtualizarNotaGuardado(falso, coordenador).ExecutarAsync(Livro, Guid.NewGuid(), "x", Ct)));
    }

    [Fact]
    public void O_estado_do_lote_continua_sendo_o_do_lote_de_verdade_e_construtores_recusam_nulo()
    {
        var coordenador = new CoordenadorDeBackup();

        Assert.Equal(default, new ImportarLivrosGuardado(new UsosFalsos(), coordenador).Estado);
        Assert.Throws<ArgumentNullException>(() => new ImportarUmLivroGuardado(null!, coordenador));
        Assert.Throws<ArgumentNullException>(() => new RemoverLivroGuardado(new UsosFalsos(), null!));
        Assert.Throws<ArgumentNullException>(() => new SalvarPosicaoGuardado(new UsosFalsos(), null!));
    }
}
