using Alexandria.Application.Backup;
using Alexandria.Application.Backup.Guardas;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Configuracao;
using Alexandria.Infrastructure.Tests.Amostra;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// Ponta a ponta do E6-5 no nivel Application + Infrastructure, SEM interface: a fachada (<see cref="ServicoDeBackup"/>) sobre o banco, o
/// disco, o config.json e o aviso de verdade. Os 16 livros reais entram por COPIAS (livros/ nunca e origem direta nem destino: o fixture e as
/// asserções conferem os SHA-256 contra tests/fixtures/amostra-manifesto.json antes e depois). O "reinicio" e simulado rodando a MESMA rotina de
/// recuperacao que a partida roda primeiro (a partida em si e provada em Desktop.Tests, Composicao). Nada fora de uma raiz temporaria.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class ServicoDeBackupPonteAPonteTests : IDisposable
{
    private readonly AmostraFixture _amostra;
    private readonly AmbienteDeBackup _a = new();

    public ServicoDeBackupPonteAPonteTests(AmostraFixture amostra) => _amostra = amostra;

    public void Dispose() => _a.Dispose();

    /// <summary>Uma "execucao do aplicativo": coordenador, guardas e fachada novos sobre os mesmos arquivos (config.json e avisos\ ficam em disco).</summary>
    private sealed record Sessao(CoordenadorDeBackup Coordenador, ServicoDeBackup Servico, ImportarUmLivroGuardado Importar, AtualizarNotaGuardado Nota);

    private Sessao NovaSessao()
    {
        var coordenador = new CoordenadorDeBackup();
        var servico = new ServicoDeBackup(
            _a.Criar(),
            RestauracaoDeTeste.Inspetor(_a),
            new RestaurarBackup(_a.Pastas, RestauracaoDeTeste.Preparar(_a), _a.Relogio),
            coordenador,
            new ConfiguracaoLocalEmArquivo(new ArquivoDeConfiguracaoLocal(_a.Pastas.ArquivoDeConfiguracao)),
            new AvisoDaRestauracaoEmArquivo(_a.Pastas.ArquivoDoAvisoDaRestauracao, _a.Relogio));
        return new Sessao(coordenador, servico, new ImportarUmLivroGuardado(_a.Biblioteca.Importar(), coordenador), new AtualizarNotaGuardado(new NotaFalsa(), coordenador));
    }

    private async Task ImportarAmostraAsync(Sessao s)
    {
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var copia = Path.Combine(_a.Biblioteca.Disco.Origens, entrada.Nome);
            File.Copy(Path.Combine(_amostra.Pasta, entrada.Nome), copia);
            var r = await s.Importar.ExecutarAsync(copia, CancellationToken.None);
            Assert.True(r.Sucesso, entrada.Nome + ": " + (r.Sucesso ? "" : r.Erro.Codigo.Valor));
            File.Delete(copia);
        }
    }

    private int LivrosNoBanco()
    {
        using var conexao = _a.Biblioteca.Fabrica.Abrir();
        return conexao.Escalar<int>("SELECT count(*) FROM book");
    }

    [FatoSeAmostra]
    public async Task Backup_dos_16_livros_pela_fachada_grava_o_ultimo_backup_e_a_restauracao_volta_apos_o_reinicio_simulado()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        var s = NovaSessao();
        await ImportarAmostraAsync(s);
        var livros = await _a.Biblioteca.Consultas.ListarAsync(CancellationToken.None);
        Assert.Equal(16, livros.Count);
        _a.Biblioteca.SemearDependentes(livros[0], destaques: 5, notasSoltas: 3, marcadores: 4, paginas: 20);

        // ---- backup pela fachada; no meio dele, importar e recusado (bloqueio) e anotar continua permitido
        var copiaExtra = Path.Combine(_a.Biblioteca.Disco.Origens, "extra-durante-o-backup.pdf");
        File.Copy(Path.Combine(_amostra.Pasta, _amostra.Manifesto.Arquivos[0].Nome), copiaExtra);
        CodigoErro? importacaoDuranteOBackup = null;
        CodigoErro? notaDuranteOBackup = null;
        EstadoDoBackup? estadoDuranteOBackup = null;
        var etapas = new List<EtapaDaOperacao>();
        var progresso = new ProgressoSincrono<ProgressoDaOperacao>(p =>
        {
            etapas.Add(p.Etapa);
            if (p.Etapa == EtapaDaOperacao.Empacotando && importacaoDuranteOBackup is null)
            {
                estadoDuranteOBackup = s.Servico.Estado;
                importacaoDuranteOBackup = s.Importar.ExecutarAsync(copiaExtra, CancellationToken.None).GetAwaiter().GetResult().Erro.Codigo;
                notaDuranteOBackup = s.Nota.ExecutarAsync(default, Guid.NewGuid(), "x", CancellationToken.None).GetAwaiter().GetResult().Erro.Codigo;
            }
        });

        var backup = await s.Servico.FazerBackupAsync(_a.Destino, progresso, CancellationToken.None);

        Assert.True(backup.Sucesso, backup.Sucesso ? "" : backup.Erro.Mensagem);
        Assert.Equal(EstadoDoBackup.FazendoBackup, estadoDuranteOBackup);
        Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, importacaoDuranteOBackup);
        Assert.Equal(NotaFalsa.Passou, notaDuranteOBackup);
        Assert.Equal(16, LivrosNoBanco()); // a importacao recusada nao entrou
        Assert.Equal(EtapaDaOperacao.Snapshot, etapas.First());
        Assert.Equal(EtapaDaOperacao.Concluindo, etapas.Last());
        Assert.Equal(etapas.Order(), etapas); // a etapa nunca volta
        Assert.Equal(EstadoDoBackup.Ocioso, s.Servico.Estado);

        // ---- ultimo backup e pasta lembrada gravados (so nome, nunca caminho de PDF)
        var ultimo = s.Servico.UltimoBackup;
        Assert.NotNull(ultimo);
        Assert.Equal(backup.Valor.NomeDoArquivo, ultimo.NomeDoArquivo);
        Assert.Equal(16, ultimo.Livros);
        Assert.False(ultimo.TemAviso);
        Assert.Equal(TimeSpan.Zero, ultimo.Em.Offset);
        Assert.Equal(_a.Destino, s.Servico.PastaLembrada);
        Assert.DoesNotContain(".pdf", File.ReadAllText(_a.Pastas.ArquivoDeConfiguracao), StringComparison.OrdinalIgnoreCase);

        // ---- liberou ao fim: importar o mesmo arquivo agora funciona (aceitando a duplicata) e e uma 17a copia
        var extra = await s.Importar.ExecutarAsync(copiaExtra, aceitarDuplicata: true, null, CancellationToken.None);
        Assert.True(extra.Sucesso, extra.Sucesso ? "" : extra.Erro.Mensagem);
        File.Delete(copiaExtra);
        Assert.Equal(17, LivrosNoBanco());

        // ---- inspecionar: backup x atuais
        var inspecao = await s.Servico.InspecionarAsync(backup.Valor.CaminhoDoArquivo, CancellationToken.None);
        Assert.True(inspecao.Sucesso);
        Assert.Equal(16, inspecao.Valor.Contagens.Livros);
        Assert.Equal(17, inspecao.Valor.ContagensAtuais!.Livros);

        // ---- restaurar pela fachada: agenda (diario), nada de dados\ muda e tudo o que grava passa a ser recusado
        var dadosAntes = RestauracaoDeTeste.Arvore(_a.Pastas.Dados);
        var agendada = await s.Servico.RestaurarAsync(backup.Valor.CaminhoDoArquivo, null, CancellationToken.None);
        Assert.True(agendada.Sucesso, agendada.Sucesso ? "" : agendada.Erro.Mensagem);
        Assert.Equal(EstadoDoBackup.AguardandoReinicio, s.Servico.Estado);
        Assert.Equal(16, agendada.Valor.Contagens.Livros);
        Assert.Equal(17, agendada.Valor.ContagensAtuais!.Livros);
        Assert.True(agendada.Valor.ExigeReinicio);
        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_a.Pastas.Dados), "dados\\");
        var area = Assert.Single(RestauracaoDeTeste.AreasDeRestauracao(_a));
        Assert.True(File.Exists(Path.Combine(area, "diario.json")));
        Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, (await s.Nota.ExecutarAsync(default, Guid.NewGuid(), "x", CancellationToken.None)).Erro.Codigo);
        Assert.Equal(CodigosDeErro.Backup.Ocupado, (await s.Servico.FazerBackupAsync(_a.Destino, null, CancellationToken.None)).Erro.Codigo);

        // ---- "reinicio" simulado: nova execucao do aplicativo. A recuperacao roda ANTES de qualquer abertura de banco, como na partida.
        SqliteConnection.ClearAllPools();
        var recuperacao = new RecuperacaoDeRestauracao(_a.Pastas, TimeProvider.System).Executar(new PosseFalsa(ehPrimeira: true));
        Assert.Equal(DesfechoDaRecuperacao.Restaurado, recuperacao.Desfecho);
        Assert.Equal(16, recuperacao.LivrosRestaurados);
        Assert.True(new AvisoDaRestauracaoEmArquivo(_a.Pastas.ArquivoDoAvisoDaRestauracao, _a.Relogio).Gravar(recuperacao)); // o que a partida faz logo apos
        var s2 = NovaSessao();

        // ---- os dados voltaram: 16 livros, PDFs identicos aos da amostra, sem sobras; config.json e aviso sobreviveram (estao fora de dados\)
        Assert.Equal(EstadoDoBackup.Ocioso, s2.Servico.Estado);
        Assert.Equal(16, LivrosNoBanco());
        var hashesRestaurados = Directory.GetFiles(_a.Pastas.Livros, "*.pdf", SearchOption.AllDirectories).Select(GuardaDaAmostra.CalcularSha256).Order(StringComparer.Ordinal);
        Assert.Equal(_amostra.Manifesto.Arquivos.Select(x => x.Sha256).Order(StringComparer.Ordinal), hashesRestaurados);
        Assert.Empty(RestauracaoDeTeste.AreasDeRestauracao(_a));
        Assert.False(Directory.Exists(Path.Combine(_a.Pastas.Raiz, "dados.anterior")));
        Assert.Equal(16, s2.Servico.UltimoBackup!.Livros);
        Assert.Equal(backup.Valor.NomeDoArquivo, s2.Servico.UltimoBackup.NomeDoArquivo);
        var aviso = s2.Servico.ObterAvisoDaRestauracao();
        Assert.NotNull(aviso);
        Assert.Equal(DesfechoDoAviso.Restaurado, aviso.Desfecho);
        Assert.Equal(16, aviso.LivrosRestaurados);
        Assert.Equal(backup.Valor.NomeDoArquivo, aviso.NomeDoBackup);
        Assert.Equal(NotaFalsa.Passou, (await s2.Nota.ExecutarAsync(default, Guid.NewGuid(), "x", CancellationToken.None)).Erro.Codigo); // tudo liberado de novo

        // ---- ver e dispensar: some, e nao volta numa nova execucao
        Assert.NotNull(s2.Servico.ObterAvisoDaRestauracao()); // ler nao consome
        s2.Servico.DispensarAvisoDaRestauracao();
        Assert.Null(NovaSessao().Servico.ObterAvisoDaRestauracao());

        // ---- e outro backup funciona sobre a biblioteca restaurada
        Assert.True((await s2.Servico.FazerBackupAsync(_a.Destino, null, CancellationToken.None)).Sucesso);
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    [Fact]
    public async Task Desistir_da_restauracao_agendada_volta_ao_normal_sem_tocar_em_dados()
    {
        var s = NovaSessao();
        var pacote = await RestauracaoDeTeste.CriarBackupBomAsync(_a, livros: 3);
        await _a.SemearLivroAsync("Depois do backup", 30_000, semente: 77);
        var dadosAntes = RestauracaoDeTeste.Arvore(_a.Pastas.Dados);
        var agendada = await s.Servico.RestaurarAsync(pacote, null, CancellationToken.None);
        Assert.True(agendada.Sucesso);
        Assert.Equal(EstadoDoBackup.AguardandoReinicio, s.Servico.Estado);
        Assert.Equal(agendada.Valor.Id, s.Servico.RestauracaoAgendadaAtual!.Id);

        var cancelada = await s.Servico.CancelarRestauracaoAgendadaAsync(agendada.Valor.Id, CancellationToken.None);

        Assert.True(cancelada.Sucesso);
        Assert.Equal(EstadoDoBackup.Ocioso, s.Servico.Estado);
        Assert.Null(s.Servico.RestauracaoAgendadaAtual);
        Assert.Empty(RestauracaoDeTeste.AreasDeRestauracao(_a));
        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_a.Pastas.Dados), "dados\\");
        Assert.Equal(NotaFalsa.Passou, (await s.Nota.ExecutarAsync(default, Guid.NewGuid(), "x", CancellationToken.None)).Erro.Codigo);
        // uma nova partida nao encontra nada a recuperar
        var recuperacao = new RecuperacaoDeRestauracao(_a.Pastas, TimeProvider.System).Executar(new PosseFalsa(true));
        Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, recuperacao.Desfecho);
        Assert.False(new AvisoDaRestauracaoEmArquivo(_a.Pastas.ArquivoDoAvisoDaRestauracao).Gravar(recuperacao));
    }

    [Fact]
    public async Task Backup_cancelado_no_meio_nao_grava_ultimo_backup_nao_deixa_arquivo_e_nao_prende_o_bloqueio()
    {
        var s = NovaSessao();
        await RestauracaoDeTeste.CriarBackupBomAsync(_a, livros: 2);
        var destino = Path.Combine(_a.Raiz, "destino-cancelado");
        Directory.CreateDirectory(destino);
        using var cts = new CancellationTokenSource();
        var progresso = new ProgressoSincrono<ProgressoDaOperacao>(p =>
        {
            if (p.Etapa == EtapaDaOperacao.Empacotando)
            {
                cts.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => s.Servico.FazerBackupAsync(destino, progresso, cts.Token));

        Assert.Equal(EstadoDoBackup.Ocioso, s.Servico.Estado);
        Assert.Null(s.Servico.UltimoBackup);
        Assert.Null(s.Servico.PastaLembrada);
        Assert.Empty(Directory.GetFileSystemEntries(destino));
        var livre = await s.Importar.ExecutarAsync(Path.Combine(_a.Biblioteca.Disco.Origens, "nao-existe.pdf"), CancellationToken.None);
        Assert.NotEqual(CodigosDeErro.Backup.OperacaoBloqueada, livre.Erro.Codigo); // chegou ao caso de uso de verdade (falhou por outro motivo)
    }

    [Fact]
    public async Task Backup_que_falha_por_destino_invalido_nao_grava_nada_e_libera()
    {
        var s = NovaSessao();
        await RestauracaoDeTeste.CriarBackupBomAsync(_a, livros: 1);

        var r = await s.Servico.FazerBackupAsync(Path.Combine(_a.Raiz, "pasta-que-nao-existe"), null, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.StartsWith("backup_", r.Erro.Codigo.Valor);
        Assert.Equal(EstadoDoBackup.Ocioso, s.Servico.Estado);
        Assert.Null(s.Servico.UltimoBackup);
        Assert.False(File.Exists(Path.Combine(_a.Raiz, "config.json.tmp")));
    }

    [Fact]
    public async Task Pasta_lembrada_que_sumiu_depois_do_backup_nao_e_erro()
    {
        var s = NovaSessao();
        await RestauracaoDeTeste.CriarBackupBomAsync(_a, livros: 1);
        var destino = Path.Combine(_a.Raiz, "destino-temporario");
        Directory.CreateDirectory(destino);
        Assert.True((await s.Servico.FazerBackupAsync(destino, null, CancellationToken.None)).Sucesso);
        Assert.Equal(destino, s.Servico.PastaLembrada);

        Directory.Delete(destino, recursive: true);

        Assert.Null(NovaSessao().Servico.PastaLembrada);
        Assert.NotNull(NovaSessao().Servico.UltimoBackup); // o registro do ultimo backup continua
    }

    [Fact]
    public async Task Config_corrompido_nao_derruba_o_servico_e_o_proximo_backup_regrava()
    {
        var s = NovaSessao();
        await RestauracaoDeTeste.CriarBackupBomAsync(_a, livros: 1);
        File.WriteAllText(_a.Pastas.ArquivoDeConfiguracao, "{ lixo");

        Assert.Null(s.Servico.UltimoBackup);
        Assert.Null(s.Servico.PastaLembrada);
        var r = await s.Servico.FazerBackupAsync(_a.Destino, null, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.NotNull(NovaSessao().Servico.UltimoBackup);
        Assert.Equal(_a.Destino, NovaSessao().Servico.PastaLembrada);
    }
}

/// <summary>Caso de uso de gravacao de mentira: so prova que a chamada passou pela guarda (devolve uma falha propria).</summary>
internal sealed class NotaFalsa : IAtualizarNota
{
    public static readonly CodigoErro Passou = new("interno_chamado");

    public Task<Resultado<NotaDoLivro>> ExecutarAsync(LivroId livro, Guid notaId, string corpo, CancellationToken ct) =>
        Task.FromResult(Resultado<NotaDoLivro>.Falha(new Erro(Passou, "passou")));
}
