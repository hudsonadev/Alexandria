using Alexandria.Application.Backup;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Amostra;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>Reiniciador de teste: registra o pedido; pode falhar como o real falharia (nao conseguiu iniciar o novo processo).</summary>
internal sealed class ReiniciadorFalso(bool falha = false) : IReiniciadorDoApp
{
    public int Pedidos { get; private set; }

    public Resultado Reiniciar()
    {
        Pedidos++;
        return falha ? Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.NaoAgendada)) : Resultado.Ok();
    }
}

/// <summary>Preparo de mentira que devolve uma area arbitraria (para provar que a restauracao confere onde a area esta).</summary>
internal sealed class PrepararFalso(Func<RestauracaoPreparada> area) : IPrepararRestauracao
{
    public Task<Resultado<RestauracaoPreparada>> ExecutarAsync(string arquivoBackup, IProgress<ProgressoDaRestauracao>? progresso, CancellationToken ct) =>
        Task.FromResult(Resultado<RestauracaoPreparada>.Ok(area()));
}

/// <summary>
/// "Pedir a restauracao" (E6-4): prepara, grava o diario e devolve "reinicie para concluir"; nao troca nada, nao toca em dados\.
/// </summary>
public sealed class RestaurarBackupTests : IDisposable
{
    private readonly AmbienteDeBackup _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    private async Task<string> BackupAsync()
    {
        var caminho = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente, livros: 2, tamanhoDoPdf: 30_000);
        var extra = await _ambiente.SemearLivroAsync("Depois do backup", 20_000, semente: 50);
        _ambiente.Biblioteca.SemearDependentes(extra);
        return caminho;
    }

    private RestaurarBackup Restaurar(OpcoesDaRecuperacao? opcoes = null) =>
        new(_ambiente.Pastas, RestauracaoDeTeste.Preparar(_ambiente), _ambiente.Relogio, opcoes ?? new OpcoesDaRecuperacao());

    private string AreaDoId(Guid id) => Path.Combine(_ambiente.Pastas.Temporaria, "restauracao-" + id.ToString("N"));

    [Fact]
    public async Task Agenda_grava_o_diario_pronto_para_trocar_e_nao_toca_em_dados_nem_na_configuracao()
    {
        var backup = await BackupAsync();
        _ambiente.EscreverArquivosQueNaoEntram();
        var dados = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);
        var config = File.ReadAllText(_ambiente.Pastas.ArquivoDeConfiguracao);

        var r = await Restaurar().ExecutarAsync(backup, null, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.True(r.Valor.ExigeReinicio);
        Assert.Equal(Path.GetFileName(backup), r.Valor.NomeDoBackup);
        Assert.Equal(2, r.Valor.Contagens.Livros);
        Assert.Equal(3, r.Valor.ContagensAtuais!.Livros);
        RestauracaoDeTeste.AssertIgual(dados, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
        Assert.Equal(config, File.ReadAllText(_ambiente.Pastas.ArquivoDeConfiguracao));
        Assert.False(Directory.Exists(Path.Combine(_ambiente.Pastas.Raiz, "dados.anterior")));
        var area = AreaDoId(r.Valor.Id);
        var leitura = ArquivoDoDiario.Ler(area, r.Valor.Id, naRaizDoApp: false);
        var diario = leitura.Diario!;
        Assert.Equal(EstadoDoDiario.ProntoParaTrocar, diario.Estado);
        Assert.Equal(r.Valor.Contagens, diario.Contagens);
        Assert.Equal(_ambiente.Relogio.Agora, diario.CriadoEm);
        Assert.Equal(Path.GetFileName(backup), diario.BackupDeOrigem);
        Assert.Equal(RestauracaoDeTeste.Versao, diario.VersaoDoEsquema);
        Assert.Equal(2, diario.Pdfs.Count);
        Assert.Equal(AmbienteDeBackup.Sha256DoArquivo(Path.Combine(area, "dados", "alexandria.db")), diario.Banco.Sha256);
        Assert.All(diario.Pdfs, p =>
        {
            Assert.False(Path.IsPathRooted(p.Caminho));
            Assert.Equal(AmbienteDeBackup.Sha256DoArquivo(Path.Combine(area, "dados", p.Caminho.Replace('/', Path.DirectorySeparatorChar))), p.Sha256);
        });
        // O texto do diario em disco so tem caminhos relativos e nenhum caminho do usuario.
        var texto = File.ReadAllText(Path.Combine(area, "diario.json"));
        Assert.DoesNotContain(_ambiente.Raiz, texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@":\", texto);
    }

    [Fact]
    public async Task Pedir_de_novo_a_mais_nova_vence_e_a_anterior_ainda_nao_iniciada_e_descartada()
    {
        var backup = await BackupAsync();
        var primeira = (await Restaurar().ExecutarAsync(backup, null, CancellationToken.None)).Valor;
        _ambiente.Relogio.Agora = _ambiente.Relogio.Agora.AddMinutes(5);

        var segunda = (await Restaurar().ExecutarAsync(backup, null, CancellationToken.None)).Valor;

        Assert.NotEqual(primeira.Id, segunda.Id);
        Assert.False(Directory.Exists(AreaDoId(primeira.Id)));
        Assert.True(File.Exists(Path.Combine(AreaDoId(segunda.Id), "diario.json")));
        Assert.Single(Directory.GetDirectories(_ambiente.Pastas.Temporaria));
    }

    [Fact]
    public async Task Pedido_que_falha_no_preparo_nao_leva_embora_o_pedido_anterior_que_estava_valendo()
    {
        var backup = await BackupAsync();
        var primeira = (await Restaurar().ExecutarAsync(backup, null, CancellationToken.None)).Valor;
        var estragado = Path.Combine(_ambiente.Destino, "estragado.alexandria-backup");
        File.WriteAllBytes(estragado, [1, 2, 3, 4]);

        var r = await Restaurar().ExecutarAsync(estragado, null, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.True(File.Exists(Path.Combine(AreaDoId(primeira.Id), "diario.json")));
    }

    [Fact]
    public async Task Diario_que_nao_grava_da_restauracao_nao_agendada_e_apaga_a_area()
    {
        var backup = await BackupAsync();
        var opcoes = new OpcoesDaRecuperacao { CriarTemporarioDoDiario = caminho => new FluxoQueFalhaComDiscoCheio(File.Create(caminho)) };

        var r = await Restaurar(opcoes).ExecutarAsync(backup, null, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.NaoAgendada, r.Erro.Codigo);
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        Assert.Empty(Directory.GetDirectories(_ambiente.Pastas.Raiz, "restauracao-*"));
    }

    [Fact]
    public async Task Cancelamento_durante_o_preparo_nao_deixa_area_nem_diario()
    {
        var backup = await BackupAsync();
        using var cancelamento = new CancellationTokenSource();
        var progresso = new Progress<ProgressoDaRestauracao>(_ => cancelamento.Cancel());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Restaurar().ExecutarAsync(backup, new SincronoProgress(() => cancelamento.Cancel()), cancelamento.Token));

        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        _ = progresso;
    }

    private sealed class SincronoProgress(Action aoReportar) : IProgress<ProgressoDaRestauracao>
    {
        public void Report(ProgressoDaRestauracao value) => aoReportar();
    }

    [Fact]
    public async Task Area_devolvida_fora_do_lugar_esperado_e_recusada_e_nada_e_gravado_la()
    {
        var backup = await BackupAsync();
        var real = (await RestauracaoDeTeste.Preparar(_ambiente).ExecutarAsync(backup, null, CancellationToken.None)).Valor;
        var fora = Path.Combine(_ambiente.Biblioteca.Disco.Origens, "restauracao-" + real.Id.ToString("N"));
        Directory.CreateDirectory(fora);
        var forjada = real with { PastaDaArea = fora };
        var restaurar = new RestaurarBackup(_ambiente.Pastas, new PrepararFalso(() => forjada), _ambiente.Relogio, new OpcoesDaRecuperacao());

        var r = await restaurar.ExecutarAsync(backup, null, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.NaoAgendada, r.Erro.Codigo);
        Assert.False(File.Exists(Path.Combine(fora, "diario.json")));
    }

    [Fact]
    public async Task Cancelar_a_agendada_apaga_area_e_diario_e_nao_mexe_em_dados()
    {
        var backup = await BackupAsync();
        var dados = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);
        var restaurar = Restaurar();
        var agendada = (await restaurar.ExecutarAsync(backup, null, CancellationToken.None)).Valor;

        var r = await restaurar.CancelarAgendadaAsync(agendada.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        RestauracaoDeTeste.AssertIgual(dados, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
        Assert.True((await restaurar.CancelarAgendadaAsync(agendada.Id, CancellationToken.None)).Sucesso); // idempotente
        Assert.True((await restaurar.CancelarAgendadaAsync(Guid.NewGuid(), CancellationToken.None)).Sucesso);
    }

    [Fact]
    public async Task Cancelar_nao_apaga_uma_restauracao_que_ja_comecou_a_trocar()
    {
        var backup = await BackupAsync();
        var restaurar = Restaurar();
        var agendada = (await restaurar.ExecutarAsync(backup, null, CancellationToken.None)).Valor;
        var area = AreaDoId(agendada.Id);
        var diario = ArquivoDoDiario.Ler(area, agendada.Id, false).Diario!;
        ArquivoDoDiario.Gravar(area, diario with { Estado = EstadoDoDiario.Trocando }, ArquivoDoDiario.CriarTemporarioPadrao, null);

        var r = await restaurar.CancelarAgendadaAsync(agendada.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.True(File.Exists(Path.Combine(area, "diario.json")));
    }

    [Fact]
    public async Task Reiniciador_que_falha_deixa_a_restauracao_agendada_e_a_proxima_partida_conclui()
    {
        var backup = await BackupAsync();
        var restaurar = Restaurar();
        var reiniciador = new ReiniciadorFalso(falha: true);
        var agendada = await restaurar.ExecutarAsync(backup, null, CancellationToken.None);
        var reinicio = reiniciador.Reiniciar();

        Assert.True(reinicio.Falhou);
        Assert.Equal(1, reiniciador.Pedidos);
        Assert.True(File.Exists(Path.Combine(AreaDoId(agendada.Valor.Id), "diario.json"))); // continua agendada
        SqliteConnection.ClearAllPools();

        // O gestor fecha e abre o aplicativo: a recuperacao da proxima partida conclui.
        var recuperacao = new RecuperacaoDeRestauracao(_ambiente.Pastas, TimeProvider.System).Executar(new PosseFalsa(true));

        Assert.Equal(DesfechoDaRecuperacao.Restaurado, recuperacao.Desfecho);
        Assert.Equal(2, recuperacao.LivrosRestaurados);
        using var c = _ambiente.Biblioteca.AbrirBanco();
        Assert.Equal(2L, PacoteLidoDeFormaIndependente.Escalar(c, "SELECT count(*) FROM book"));
    }
}

/// <summary>
/// A volta completa (E6-4): biblioteca A (os 16 livros reais, por COPIA) -> backup -> modifica (importa outro livro, remove um, cria
/// destaque e nota) -> pede a restauracao -> "reinicia" (a recuperacao da proxima partida) -> os dados voltam EXATAMENTE (contagens,
/// despejo logico de cada tabela, SHA-256 de cada PDF); o livro posterior some, o removido volta; dados.anterior, diario e area somem.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class RestauracaoCompletaDaAmostraTests : IDisposable
{
    private readonly AmostraFixture _amostra;
    private readonly AmbienteDeBackup _ambiente = new();

    private readonly Xunit.Abstractions.ITestOutputHelper _saida;

    public RestauracaoCompletaDaAmostraTests(AmostraFixture amostra, Xunit.Abstractions.ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    public void Dispose() => _ambiente.Dispose();

    private static Dictionary<string, List<string>> Despejo(SqliteConnection c) =>
        PacoteLidoDeFormaIndependente.TabelasDeDados.ToDictionary(t => t, t => PacoteLidoDeFormaIndependente.Despejar(c, t));

    private Dictionary<string, string> HashesDosPdfs() =>
        Directory.GetFiles(_ambiente.Pastas.Livros, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != "orfao.pdf") // o PDF solto (fora do banco) nao entra no backup e some na restauracao
            .ToDictionary(f => Path.GetRelativePath(_ambiente.Pastas.Livros, f).Replace('\\', '/'), AmbienteDeBackup.Sha256DoArquivo);

    [FatoSeAmostra]
    public async Task Biblioteca_de_16_livros_volta_exatamente_depois_de_modificada_e_reiniciada()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), _ambiente.Pastas.Raiz, StringComparison.OrdinalIgnoreCase);

        // Biblioteca A: os 16 livros (copias), com destaques, notas e marcadores.
        var importar = _ambiente.Biblioteca.Importar();
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var copia = Path.Combine(_ambiente.Biblioteca.Disco.Origens, entrada.Nome);
            File.Copy(Path.Combine(_amostra.Pasta, entrada.Nome), copia);
            Assert.True((await importar.ExecutarAsync(copia, CancellationToken.None)).Sucesso, entrada.Nome);
            File.Delete(copia);
        }

        var livros = await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None);
        Assert.Equal(16, livros.Count);
        _ambiente.Biblioteca.SemearDependentes(livros[0], destaques: 5, notasSoltas: 3, marcadores: 4, paginas: 20);
        _ambiente.Biblioteca.SemearDependentes(livros[1], destaques: 2, notasSoltas: 1, marcadores: 1, paginas: 5);
        _ambiente.EscreverArquivosQueNaoEntram();
        var config = File.ReadAllText(_ambiente.Pastas.ArquivoDeConfiguracao);

        var contagensA = await _ambiente.Banco.ContarEmUsoAsync(CancellationToken.None);
        Dictionary<string, List<string>> despejoA;
        using (var c = _ambiente.Biblioteca.AbrirBanco())
        {
            despejoA = Despejo(c);
        }

        var pdfsA = HashesDosPdfs();
        Assert.Equal(16, pdfsA.Count);
        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Assert.True(backup.Sucesso);

        // Modificacoes depois do backup: um livro a mais, um a menos (com o PDF) e destaque/nota novos.
        var posterior = await _ambiente.SemearLivroAsync("Livro posterior ao backup", 40_000, semente: 123, nomeOriginal: "Posterior.pdf");
        _ambiente.Biblioteca.SemearDependentes(posterior, destaques: 2, notasSoltas: 2, marcadores: 1, paginas: 3);
        var removido = livros[^1];
        var remocao = await _ambiente.Biblioteca.Remover().ExecutarAsync(removido.Id, ModoRemocao.ApagarTambemOPdf, CancellationToken.None);
        Assert.True(remocao.Sucesso, remocao.Sucesso ? "" : remocao.Erro.Mensagem);
        _ambiente.Biblioteca.SemearDependentes(livros[2], destaques: 3, notasSoltas: 3, marcadores: 2, paginas: 8);
        var contagensDepois = await _ambiente.Banco.ContarEmUsoAsync(CancellationToken.None);
        Assert.NotEqual(contagensA, contagensDepois);
        Assert.NotEqual(pdfsA, HashesDosPdfs());

        // Pede a restauracao.
        var restaurar = new RestaurarBackup(_ambiente.Pastas, RestauracaoDeTeste.Preparar(_ambiente), _ambiente.Relogio, new OpcoesDaRecuperacao());
        var agendada = await restaurar.ExecutarAsync(backup.Valor.CaminhoDoArquivo, null, CancellationToken.None);
        Assert.True(agendada.Sucesso, agendada.Sucesso ? "" : agendada.Erro.Mensagem);
        Assert.Equal(contagensA, agendada.Valor.Contagens);
        Assert.Equal(contagensDepois, agendada.Valor.ContagensAtuais);

        // "Reinicia": o processo antigo solta tudo (nada de conexao aberta) e a recuperacao da proxima partida roda.
        SqliteConnection.ClearAllPools();
        var recuperacao = new RecuperacaoDeRestauracao(_ambiente.Pastas, TimeProvider.System).Executar(new PosseFalsa(true));

        foreach (var evento in recuperacao.EventosOuVazio)
        {
            _saida.WriteLine("evento: " + evento.Texto);
        }

        Assert.Equal(DesfechoDaRecuperacao.Restaurado, recuperacao.Desfecho);
        Assert.Equal(16, recuperacao.LivrosRestaurados);
        Assert.Equal(contagensA, recuperacao.Contagens);

        // Os dados voltaram EXATAMENTE.
        Assert.Equal(contagensA, await _ambiente.Banco.ContarEmUsoAsync(CancellationToken.None));
        using (var c = _ambiente.Biblioteca.AbrirBanco())
        {
            var despejoDepois = Despejo(c);
            foreach (var tabela in PacoteLidoDeFormaIndependente.TabelasDeDados)
            {
                Assert.True(despejoA[tabela].SequenceEqual(despejoDepois[tabela]), $"tabela {tabela} difere da biblioteca A");
            }

            Assert.Equal(0L, PacoteLidoDeFormaIndependente.Escalar(c, $"SELECT count(*) FROM book WHERE id = '{posterior.Id.Valor}'"));
            Assert.Equal(1L, PacoteLidoDeFormaIndependente.Escalar(c, $"SELECT count(*) FROM book WHERE id = '{removido.Id.Valor}'"));
            Assert.Empty(VerificadorDeBanco.QuickCheck(c));
            Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
        }

        Assert.Equal(pdfsA, HashesDosPdfs());
        Assert.Equal(
            _amostra.Manifesto.Arquivos.Select(a => a.Sha256).Order(StringComparer.Ordinal),
            HashesDosPdfs().Values.Order(StringComparer.Ordinal));
        Assert.False(Directory.Exists(Path.Combine(_ambiente.Pastas.Raiz, "dados.anterior")));
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        Assert.Empty(Directory.GetDirectories(_ambiente.Pastas.Raiz, "restauracao-*"));
        Assert.Equal(config, File.ReadAllText(_ambiente.Pastas.ArquivoDeConfiguracao));

        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }
}

/// <summary>Custo medido (nao assercao de tempo) da recuperacao com um PDF de 100 MB: revalidacao (hash) e troca.</summary>
public sealed class CustoDaRecuperacaoTests : IDisposable
{
    private readonly Xunit.Abstractions.ITestOutputHelper _saida;
    private readonly AmbienteDeBackup _ambiente = new();

    public CustoDaRecuperacaoTests(Xunit.Abstractions.ITestOutputHelper saida) => _saida = saida;

    public void Dispose() => _ambiente.Dispose();

    [Fact]
    public async Task Um_PDF_de_100_MB_e_revalidado_e_trocado_e_o_custo_fica_registrado()
    {
        var origem = Path.Combine(_ambiente.Biblioteca.Disco.Origens, "grande.pdf");
        AmbienteDeBackup.EscreverPdfSintetico(origem, 100L * 1024 * 1024, semente: 9);
        _ambiente.Biblioteca.SemearDependentes(await _ambiente.SemearLivroDeArquivoAsync(origem, "Grande", "grande.pdf"));
        File.Delete(origem);
        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        var agendada = await new RestaurarBackup(_ambiente.Pastas, RestauracaoDeTeste.Preparar(_ambiente), _ambiente.Relogio, new OpcoesDaRecuperacao())
            .ExecutarAsync(backup.Valor.CaminhoDoArquivo, null, CancellationToken.None);
        Assert.True(agendada.Sucesso);
        SqliteConnection.ClearAllPools();

        var relogio = System.Diagnostics.Stopwatch.StartNew();
        var r = new RecuperacaoDeRestauracao(_ambiente.Pastas, TimeProvider.System).Executar(new PosseFalsa(true));
        relogio.Stop();

        foreach (var e in r.EventosOuVazio)
        {
            _saida.WriteLine("evento: " + e.Texto);
        }

        _saida.WriteLine($"recuperacao completa (revalidar + trocar + conferir + limpar) com 100 MB: {relogio.ElapsedMilliseconds} ms");
        Assert.Equal(DesfechoDaRecuperacao.Restaurado, r.Desfecho);
    }
}
