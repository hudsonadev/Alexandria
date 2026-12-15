using Alexandria.Application.Backup;
using Alexandria.Application.Backup.Guardas;
using Alexandria.Application.Busca;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>
/// E5-5: a fila de reindexacao por versao e a nova tentativa de ExtracaoFalhou. Indice e indexador falsos (a troca do indice em si e provada em
/// <see cref="ExtrairEIndexarLivroTests"/> e, com SQLite de verdade, em Alexandria.Infrastructure.Tests).
/// </summary>
public sealed class ReindexarBibliotecaTests
{
    private const string Extrator = "pdfium";
    private const string VersaoDoExtrator = "157.0.8100";
    private static readonly int Normalizador = NormalizadorDeTexto.Versao;

    private readonly IndiceFalso _indice = new();
    private readonly IndexadorFalso _indexador = new();
    private readonly CoordenadorDeBackup _coordenador = new();
    private readonly NormalizadorDeTexto _normalizador = new();

    private ReindexarBiblioteca Criar(IExtrairEIndexarLivro? indexador = null, OpcoesDaReindexacao? opcoes = null) => new(
        _indice, indexador ?? _indexador, new ExtratorDePaginasRoteirizado(), _normalizador, _coordenador, TimeProvider.System,
        NullLogger<ReindexarBiblioteca>.Instance, opcoes ?? Rapida);

    private static readonly OpcoesDaReindexacao Rapida = new() { PausaEntreLivros = TimeSpan.Zero, PausaSeRecusado = TimeSpan.FromMilliseconds(5) };

    private static SituacaoDoIndiceDoLivro Em(
        SituacaoTexto situacao, int numero = 1, string? extrator = Extrator, string? versao = VersaoDoExtrator, int? normalizador = null, CausaDoIndice causa = CausaDoIndice.Nenhuma) =>
        new(Livro(numero), situacao, causa, extrator, versao, normalizador ?? (situacao == SituacaoTexto.ExtracaoFalhou ? null : Normalizador));

    private static LivroId Livro(int numero) => new(new Guid($"0197a0a0-0000-7000-8000-{numero:D12}"));

    private static SituacaoDoIndiceDoLivro Desatualizado(int numero) => Em(SituacaoTexto.Ok, numero, normalizador: Normalizador - 1);

    // ---------- quem entra na fila ----------

    public static TheoryData<SituacaoTexto, string?, string?, int?, MotivoDaReindexacao?> Casos => new()
    {
        { SituacaoTexto.Ok, Extrator, VersaoDoExtrator, null, null }, // em dia
        { SituacaoTexto.Parcial, Extrator, VersaoDoExtrator, null, null },
        { SituacaoTexto.SemCamadaDeTexto, Extrator, VersaoDoExtrator, null, null }, // escaneado em dia nao e refeito
        { SituacaoTexto.Ok, Extrator, VersaoDoExtrator, 1000, null }, // normalizador MAIS NOVO (app antigo): nunca rebaixa
        { SituacaoTexto.Ok, Extrator, "999.0.0", null, null }, // extrator mais novo: idem
        { SituacaoTexto.Ok, Extrator, "157.0.8100", -1, MotivoDaReindexacao.NormalizadorDesatualizado }, // marcador abaixo (resolvido adiante)
        { SituacaoTexto.Ok, Extrator, "156.9.9999", null, MotivoDaReindexacao.ExtratorDesatualizado },
        { SituacaoTexto.Ok, Extrator, "157.0.8099", null, MotivoDaReindexacao.ExtratorDesatualizado },
        { SituacaoTexto.Ok, "pdfpig", "0.1.9", null, MotivoDaReindexacao.ExtratorDesatualizado }, // outro motor
        { SituacaoTexto.Ok, null, null, null, MotivoDaReindexacao.ExtratorDesatualizado }, // sem versao gravada
        { SituacaoTexto.Ok, Extrator, "versao-estranha", null, MotivoDaReindexacao.ExtratorDesatualizado }, // nao compara: diferente = desatualizada
        { SituacaoTexto.SemCamadaDeTexto, Extrator, "156.0.0", null, MotivoDaReindexacao.ExtratorDesatualizado }, // escaneado antigo pode ter texto agora
        { SituacaoTexto.ExtracaoFalhou, null, null, null, MotivoDaReindexacao.NovaTentativaAposFalha },
        { SituacaoTexto.NaoIndexado, null, null, null, MotivoDaReindexacao.SemIndice },
    };

    [Theory]
    [MemberData(nameof(Casos))]
    public void Avaliar_decide_pela_situacao_e_pelas_versoes(
        SituacaoTexto situacao, string? extrator, string? versao, int? normalizador, MotivoDaReindexacao? esperado)
    {
        // -1 = "um abaixo do atual", para o caso nao depender do numero do normalizador de hoje.
        int? versaoDoNormalizador = normalizador == -1 ? Normalizador - 1 : normalizador ?? Normalizador;
        var livro = new SituacaoDoIndiceDoLivro(Livro(1), situacao, CausaDoIndice.Nenhuma, extrator, versao, versaoDoNormalizador);

        Assert.Equal(esperado, ReindexarBiblioteca.Avaliar(livro, Extrator, VersaoDoExtrator, Normalizador));
    }

    [Fact]
    public void Avaliar_sem_versao_do_normalizador_gravada_reindexa()
    {
        var livro = new SituacaoDoIndiceDoLivro(Livro(1), SituacaoTexto.Ok, CausaDoIndice.Nenhuma, Extrator, VersaoDoExtrator, null);

        Assert.Equal(MotivoDaReindexacao.NormalizadorDesatualizado, ReindexarBiblioteca.Avaliar(livro, Extrator, VersaoDoExtrator, Normalizador));
    }

    [Fact]
    public async Task So_os_livros_que_precisam_entram_na_fila_em_ordem_e_um_de_cada_vez()
    {
        _indice.Situacoes.AddRange(
        [
            Em(SituacaoTexto.Ok, 1),                       // em dia: fora
            Desatualizado(2),                              // versao antiga: entra
            Em(SituacaoTexto.ExtracaoFalhou, 3, null, null, causa: CausaDoIndice.ExtratorCaiu), // falhou antes: entra
            Em(SituacaoTexto.SemCamadaDeTexto, 4),         // escaneado em dia: fora
            Em(SituacaoTexto.NaoIndexado, 5, null, null),  // nunca indexado: entra
        ]);

        var resumo = await Criar().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal([Livro(2), Livro(3), Livro(5)], _indexador.Chamadas);
        Assert.Equal(1, _indexador.MaximoSimultaneo);
        Assert.Equal(new ResumoDaReindexacao(3, 3, 0, 0, 0, 0, false), resumo);
    }

    [Fact]
    public async Task Biblioteca_em_dia_ou_vazia_nao_chama_o_indexador()
    {
        _indice.Situacoes.Add(Em(SituacaoTexto.Ok, 1));

        var resumo = await Criar().ExecutarAsync(null, CancellationToken.None);

        Assert.Empty(_indexador.Chamadas);
        Assert.Equal(ResumoDaReindexacao.Vazio, resumo);
    }

    // ---------- falha, uma tentativa, indice bom preservado ----------

    [Fact]
    public async Task Livro_que_falha_de_novo_e_tentado_uma_unica_vez_na_abertura_e_a_falha_e_contada()
    {
        _indice.Situacoes.Add(Em(SituacaoTexto.ExtracaoFalhou, 1, null, null, causa: CausaDoIndice.ExtratorCaiu));
        _indexador.Resposta = _ => IndexadorFalso.Falhou(indiceMantido: false);

        var resumo = await Criar().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal([Livro(1)], _indexador.Chamadas); // uma tentativa, mesmo continuando em falha
        Assert.Equal(new ResumoDaReindexacao(1, 0, 1, 0, 0, 0, false), resumo);
    }

    [Fact]
    public async Task Livro_com_indice_bom_que_falha_na_versao_nova_mantem_o_indice_e_conta_como_mantido()
    {
        _indice.Situacoes.Add(Desatualizado(1));
        _indexador.Resposta = _ => IndexadorFalso.Falhou(indiceMantido: true);

        var resumo = await Criar().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(new ResumoDaReindexacao(1, 0, 1, 1, 0, 0, false), resumo);
    }

    [Fact]
    public async Task Na_proxima_abertura_a_fila_tenta_de_novo_uma_vez_cada_livro_que_ainda_falha()
    {
        _indice.Situacoes.Add(Em(SituacaoTexto.ExtracaoFalhou, 1, null, null, causa: CausaDoIndice.PdfDanificado));
        _indexador.Resposta = _ => IndexadorFalso.Falhou(indiceMantido: false);

        await Criar().ExecutarAsync(null, CancellationToken.None); // 1a abertura
        await Criar().ExecutarAsync(null, CancellationToken.None); // 2a abertura: uma instancia nova da fila (outra abertura do app)

        Assert.Equal([Livro(1), Livro(1)], _indexador.Chamadas);
    }

    [Fact]
    public async Task Duas_filas_ao_mesmo_tempo_nao_se_atrapalham_e_cada_uma_tenta_o_livro_uma_vez()
    {
        _indice.Situacoes.AddRange([Desatualizado(1), Desatualizado(2)]);

        var resumos = await Task.WhenAll(
            Criar().ExecutarAsync(null, CancellationToken.None), Criar().ExecutarAsync(null, CancellationToken.None));

        Assert.All(resumos, r => Assert.Equal(new ResumoDaReindexacao(2, 2, 0, 0, 0, 0, false), r));
        Assert.Equal(4, _indexador.Chamadas.Count);
        Assert.Equal(2, _indexador.Chamadas.Count(c => c == Livro(1)));
    }

    // ---------- PDF ausente, erros, nunca derruba ----------

    [Theory]
    [InlineData("arquivo_ausente")]
    [InlineData("caminho_invalido")]
    [InlineData("livro_nao_encontrado")]
    public async Task Pdf_ausente_ou_sem_acesso_pula_o_livro_sem_contar_falha_e_a_fila_segue(string codigo)
    {
        _indice.Situacoes.AddRange([Desatualizado(1), Desatualizado(2)]);
        _indexador.Resposta = id => id == Livro(1) ? IndexadorFalso.Erro(new CodigoErro(codigo)) : IndexadorFalso.Reindexado();

        var resumo = await Criar().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal([Livro(1), Livro(2)], _indexador.Chamadas);
        Assert.Equal(new ResumoDaReindexacao(2, 1, 0, 0, 1, 0, false), resumo);
    }

    [Fact]
    public async Task Banco_que_recusa_gravar_conta_com_erro_e_a_fila_segue()
    {
        _indice.Situacoes.AddRange([Desatualizado(1), Desatualizado(2)]);
        _indexador.Resposta = id => id == Livro(1) ? IndexadorFalso.Erro(CodigosDeErro.Persistencia.FalhaAoGravar) : IndexadorFalso.Reindexado();

        var resumo = await Criar().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(new ResumoDaReindexacao(2, 1, 0, 0, 0, 1, false), resumo);
    }

    [Fact]
    public async Task Excecao_inesperada_em_um_livro_nao_derruba_a_fila()
    {
        _indice.Situacoes.AddRange([Desatualizado(1), Desatualizado(2)]);
        _indexador.Resposta = id => id == Livro(1) ? throw new InvalidOperationException("defeito") : IndexadorFalso.Reindexado();

        var resumo = await Criar().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(new ResumoDaReindexacao(2, 1, 0, 0, 0, 1, false), resumo);
    }

    [Fact]
    public async Task Banco_que_recusa_ler_a_fila_nao_reindexa_nada_e_nao_lanca()
    {
        _indice.Lancar = new FalhaDePersistenciaException("recusou");

        var resumo = await Criar().ExecutarAsync(null, CancellationToken.None);

        Assert.Empty(_indexador.Chamadas);
        Assert.Equal(1, resumo.ComErro);
    }

    // ---------- cancelamento ----------

    [Fact]
    public async Task Cancelar_no_meio_para_a_fila_e_nao_tenta_os_livros_seguintes()
    {
        _indice.Situacoes.AddRange([Desatualizado(1), Desatualizado(2), Desatualizado(3)]);
        using var cts = new CancellationTokenSource();
        _indexador.Resposta = id =>
        {
            if (id == Livro(2))
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            }

            return IndexadorFalso.Reindexado();
        };
        var progresso = new ProgressoSincrono<ProgressoDaReindexacao>();

        var resumo = await Criar().ExecutarAsync(progresso, cts.Token);

        Assert.Equal([Livro(1), Livro(2)], _indexador.Chamadas);
        Assert.True(resumo.Cancelada);
        Assert.Equal(1, resumo.Reindexados);
        Assert.Equal(FaseDaReindexacao.Cancelada, progresso.Relatos[^1].Fase);
    }

    [Fact]
    public async Task Token_ja_cancelado_nao_chama_o_indexador()
    {
        _indice.Situacoes.Add(Desatualizado(1));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var resumo = await Criar().ExecutarAsync(null, cts.Token);

        Assert.Empty(_indexador.Chamadas);
        Assert.True(resumo.Cancelada);
    }

    // ---------- backup / restauracao ----------

    [Fact]
    public async Task Backup_em_andamento_adia_a_fila_e_ela_continua_sozinha_quando_termina()
    {
        _indice.Situacoes.AddRange([Desatualizado(1), Desatualizado(2)]);
        var operacao = _coordenador.Iniciar(TipoDeOperacaoDeBackup.Backup).Valor;
        var progresso = new ProgressoSincrono<ProgressoDaReindexacao>();

        var fila = Criar().ExecutarAsync(progresso, CancellationToken.None);
        await Task.Delay(150);

        Assert.False(fila.IsCompleted);
        Assert.Empty(_indexador.Chamadas); // nada tentado durante o backup
        Assert.Contains(progresso.Relatos, r => r.Fase == FaseDaReindexacao.EsperandoOBackup);

        operacao.Concluir();
        var resumo = await fila.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal([Livro(1), Livro(2)], _indexador.Chamadas);
        Assert.Equal(new ResumoDaReindexacao(2, 2, 0, 0, 0, 0, false), resumo);
    }

    [Theory]
    [InlineData(TipoDeOperacaoDeBackup.Restauracao)]
    public async Task Preparo_de_restauracao_tambem_adia_e_cancelar_enquanto_espera_encerra_a_fila(TipoDeOperacaoDeBackup tipo)
    {
        _indice.Situacoes.Add(Desatualizado(1));
        using var operacao = _coordenador.Iniciar(tipo).Valor;
        using var cts = new CancellationTokenSource();

        var fila = Criar().ExecutarAsync(null, cts.Token);
        await Task.Delay(100);
        await cts.CancelAsync();
        var resumo = await fila.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Empty(_indexador.Chamadas);
        Assert.True(resumo.Cancelada);
    }

    [Fact]
    public async Task Restauracao_agendada_segura_a_fila_ate_o_app_reiniciar()
    {
        _indice.Situacoes.Add(Desatualizado(1));
        _coordenador.Iniciar(TipoDeOperacaoDeBackup.Restauracao).Valor.ConcluirAguardandoReinicio(Guid.NewGuid());
        using var cts = new CancellationTokenSource();

        var fila = Criar().ExecutarAsync(null, cts.Token);
        await Task.Delay(100);

        Assert.False(fila.IsCompleted);
        Assert.Empty(_indexador.Chamadas);
        await cts.CancelAsync();
        Assert.True((await fila.WaitAsync(TimeSpan.FromSeconds(10))).Cancelada);
    }

    [Fact]
    public async Task Recusa_da_guarda_depois_da_espera_e_adiamento_e_nao_falha_nem_gasta_a_tentativa()
    {
        // Um backup comecou entre a espera e a guarda: a primeira chamada volta recusada, a segunda passa. O livro continua sendo UM da fila.
        _indice.Situacoes.Add(Desatualizado(1));
        var chamadas = 0;
        _indexador.Resposta = _ => ++chamadas == 1 ? IndexadorFalso.Erro(CodigosDeErro.Backup.OperacaoBloqueada) : IndexadorFalso.Reindexado();

        var resumo = await Criar().ExecutarAsync(null, CancellationToken.None);

        Assert.Equal(2, chamadas);
        Assert.Equal(new ResumoDaReindexacao(1, 1, 0, 0, 0, 0, false), resumo);
    }

    [Fact]
    public async Task Com_a_guarda_de_verdade_o_backup_impede_o_indexador_interno_de_rodar()
    {
        _indice.Situacoes.Add(Desatualizado(1));
        var guardado = new ExtrairEIndexarLivroGuardado(_indexador, _coordenador);
        var operacao = _coordenador.Iniciar(TipoDeOperacaoDeBackup.Backup).Valor;

        var fila = Criar(guardado).ExecutarAsync(null, CancellationToken.None);
        await Task.Delay(100);
        Assert.Empty(_indexador.Chamadas);

        operacao.Concluir();
        await fila.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal([Livro(1)], _indexador.Chamadas);
    }

    // ---------- progresso observavel ----------

    [Fact]
    public async Task Progresso_conta_a_fila_o_livro_em_andamento_e_a_pagina()
    {
        _indice.Situacoes.AddRange([Desatualizado(1), Desatualizado(2)]);
        _indexador.AoIndexar = (_, p) => p?.Report(new ProgressoExtracao(10, 40));
        var progresso = new ProgressoSincrono<ProgressoDaReindexacao>();

        await Criar().ExecutarAsync(progresso, CancellationToken.None);

        Assert.Equal(FaseDaReindexacao.Procurando, progresso.Relatos[0].Fase);
        Assert.Contains(progresso.Relatos, r => r.Fase == FaseDaReindexacao.Reindexando && r.LivroAtual == Livro(2) && r.Feitos == 1 && r.TotalNaFila == 2);
        Assert.Contains(progresso.Relatos, r => r.PaginasProcessadas == 10 && r.TotalDePaginas == 40 && r.LivroAtual == Livro(1));
        Assert.Equal(new ProgressoDaReindexacao(FaseDaReindexacao.Concluida, 2, 2, null, 0, 0), progresso.Relatos[^1]);
    }

    [Fact]
    public void Dependencias_nulas_sao_recusadas()
    {
        var extrator = new ExtratorDePaginasRoteirizado();
        var log = NullLogger<ReindexarBiblioteca>.Instance;
        Assert.Throws<ArgumentNullException>(() => new ReindexarBiblioteca(null!, _indexador, extrator, _normalizador, _coordenador, TimeProvider.System, log));
        Assert.Throws<ArgumentNullException>(() => new ReindexarBiblioteca(_indice, null!, extrator, _normalizador, _coordenador, TimeProvider.System, log));
        Assert.Throws<ArgumentNullException>(() => new ReindexarBiblioteca(_indice, _indexador, null!, _normalizador, _coordenador, TimeProvider.System, log));
        Assert.Throws<ArgumentNullException>(() => new ReindexarBiblioteca(_indice, _indexador, extrator, null!, _coordenador, TimeProvider.System, log));
        Assert.Throws<ArgumentNullException>(() => new ReindexarBiblioteca(_indice, _indexador, extrator, _normalizador, null!, TimeProvider.System, log));
        Assert.Throws<ArgumentNullException>(() => new ReindexarBiblioteca(_indice, _indexador, extrator, _normalizador, _coordenador, null!, log));
        Assert.Throws<ArgumentNullException>(() => new ReindexarBiblioteca(_indice, _indexador, extrator, _normalizador, _coordenador, TimeProvider.System, null!));
    }

    // ---------- duplas ----------

    private sealed class IndiceFalso : IConsultasDoIndice
    {
        public List<SituacaoDoIndiceDoLivro> Situacoes { get; } = [];

        public Exception? Lancar { get; set; }

        public Task<PaginasEncontradas?> BuscarAsync(LivroId id, ConsultaFts consulta, int limiteDeOcorrencias, CancellationToken ct) =>
            throw new NotSupportedException("A reindexacao nao busca.");

        public Task<SituacaoDoIndiceDoLivro?> ObterSituacaoAsync(LivroId id, CancellationToken ct) =>
            Task.FromResult(Situacoes.FirstOrDefault(s => s.Id == id));

        public Task<IReadOnlyList<SituacaoDoIndiceDoLivro>> ListarSituacoesAsync(CancellationToken ct) =>
            Lancar is not null ? Task.FromException<IReadOnlyList<SituacaoDoIndiceDoLivro>>(Lancar) : Task.FromResult<IReadOnlyList<SituacaoDoIndiceDoLivro>>([.. Situacoes]);
    }

    private sealed class IndexadorFalso : IExtrairEIndexarLivro
    {
        private readonly object _trava = new();
        private int _simultaneos;

        public List<LivroId> Chamadas { get; } = [];

        public int MaximoSimultaneo { get; private set; }

        public Func<LivroId, Resultado<ResultadoDaIndexacao>> Resposta { get; set; } = _ => Reindexado();

        public Action<LivroId, IProgress<ProgressoExtracao>?>? AoIndexar { get; set; }

        public static Resultado<ResultadoDaIndexacao> Reindexado() =>
            Resultado<ResultadoDaIndexacao>.Ok(new ResultadoDaIndexacao(SituacaoTexto.Ok, 3, 0, 3, 0, false));

        public static Resultado<ResultadoDaIndexacao> Falhou(bool indiceMantido) =>
            Resultado<ResultadoDaIndexacao>.Ok(new ResultadoDaIndexacao(SituacaoTexto.ExtracaoFalhou, 0, 0, 3, 3, indiceMantido));

        public static Resultado<ResultadoDaIndexacao> Erro(CodigoErro codigo) => Resultado<ResultadoDaIndexacao>.Falha(CodigosDeErro.ErroPadrao(codigo));

        public async Task<Resultado<ResultadoDaIndexacao>> ExecutarAsync(LivroId id, IProgress<ProgressoExtracao>? progresso, CancellationToken ct)
        {
            lock (_trava)
            {
                Chamadas.Add(id);
                MaximoSimultaneo = Math.Max(MaximoSimultaneo, ++_simultaneos);
            }

            try
            {
                ct.ThrowIfCancellationRequested();
                AoIndexar?.Invoke(id, progresso);
                await Task.Yield();
                return Resposta(id);
            }
            finally
            {
                lock (_trava)
                {
                    _simultaneos--;
                }
            }
        }
    }
}

/// <summary>A guarda do coordenador sobre a reindexacao de um livro (E5-5): escrita estrutural, recusada em qualquer estado que nao seja ocioso.</summary>
public sealed class ExtrairEIndexarLivroGuardadoTests
{
    private readonly CoordenadorDeBackup _coordenador = new();
    private readonly InternoContador _interno = new();

    private ExtrairEIndexarLivroGuardado Criar() => new(_interno, _coordenador);

    [Fact]
    public async Task Ocioso_deixa_passar_e_repassa_progresso_e_token()
    {
        var progresso = new ProgressoSincrono<ProgressoExtracao>();
        using var cts = new CancellationTokenSource();

        var resultado = await Criar().ExecutarAsync(Id, progresso, cts.Token);

        Assert.True(resultado.Sucesso);
        Assert.Equal(1, _interno.Chamadas);
        Assert.Same(progresso, _interno.Progresso);
        Assert.Equal(cts.Token, _interno.Token);
    }

    [Theory]
    [InlineData(TipoDeOperacaoDeBackup.Backup)]
    [InlineData(TipoDeOperacaoDeBackup.Restauracao)]
    public async Task Backup_e_preparo_de_restauracao_recusam_sem_chamar_o_indexador(TipoDeOperacaoDeBackup tipo)
    {
        using var operacao = _coordenador.Iniciar(tipo).Valor;

        var resultado = await Criar().ExecutarAsync(Id, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, resultado.Erro.Codigo);
        Assert.Equal(0, _interno.Chamadas);
    }

    [Fact]
    public async Task Restauracao_agendada_recusa_e_ao_voltar_a_ocioso_passa_de_novo()
    {
        var operacao = _coordenador.Iniciar(TipoDeOperacaoDeBackup.Restauracao).Valor;
        var guid = Guid.NewGuid();
        operacao.ConcluirAguardandoReinicio(guid);
        Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, (await Criar().ExecutarAsync(Id, null, CancellationToken.None)).Erro.Codigo);

        Assert.True(_coordenador.DesistirDaRestauracaoAgendada(guid));
        Assert.True((await Criar().ExecutarAsync(Id, null, CancellationToken.None)).Sucesso);
        Assert.Equal(1, _interno.Chamadas);
    }

    [Fact]
    public void Dependencias_nulas_sao_recusadas()
    {
        Assert.Throws<ArgumentNullException>(() => new ExtrairEIndexarLivroGuardado(null!, _coordenador));
        Assert.Throws<ArgumentNullException>(() => new ExtrairEIndexarLivroGuardado(_interno, null!));
    }

    private static readonly LivroId Id = new(Guid.Parse("0197a0a0-0000-7000-8000-000000000001"));

    private sealed class InternoContador : IExtrairEIndexarLivro
    {
        public int Chamadas { get; private set; }

        public IProgress<ProgressoExtracao>? Progresso { get; private set; }

        public CancellationToken Token { get; private set; }

        public Task<Resultado<ResultadoDaIndexacao>> ExecutarAsync(LivroId id, IProgress<ProgressoExtracao>? progresso, CancellationToken ct)
        {
            Chamadas++;
            Progresso = progresso;
            Token = ct;
            return Task.FromResult(Resultado<ResultadoDaIndexacao>.Ok(new ResultadoDaIndexacao(SituacaoTexto.Ok, 1, 0, 1, 0, false)));
        }
    }
}
