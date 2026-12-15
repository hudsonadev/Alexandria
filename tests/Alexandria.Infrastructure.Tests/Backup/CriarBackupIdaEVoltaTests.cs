using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Tests.Catalogo;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// Criterio do E6-1 (plano 8.5, linha 7, "ida e volta"): a biblioteca de teste vira um pacote que e aberto SEM o codigo de producao e
/// confere com o banco vivo. A restauracao em si e dos incrementos E6-3/E6-4.
/// </summary>
public sealed class CriarBackupIdaEVoltaTests : IDisposable
{
    private readonly AmbienteDeBackup _ambiente = new();
    private readonly List<ProgressoBackup> _progresso = [];

    public void Dispose() => _ambiente.Dispose();

    private string Trabalho() => Path.Combine(_ambiente.Raiz, "trabalho", Guid.NewGuid().ToString("N"));

    private async Task SemearBibliotecaComDadosAsync(int livros)
    {
        for (var i = 0; i < livros; i++)
        {
            var livro = await _ambiente.SemearLivroAsync($"Livro {i}", tamanho: 30_000 + (i * 1_111), semente: i + 1, nomeOriginal: $"arquivo{i}.pdf");
            _ambiente.Biblioteca.SemearDependentes(livro, destaques: 3, notasSoltas: 2, marcadores: 2, paginas: 3);
        }
    }

    private Task<Alexandria.Domain.Resultado<InfoBackup>> ExecutarAsync(Alexandria.Infrastructure.Backup.OpcoesDoBackup? opcoes = null) =>
        _ambiente.Criar(opcoes).ExecutarAsync(_ambiente.Destino, new ProgressoSincrono<ProgressoBackup>(_progresso.Add), CancellationToken.None);

    [Fact]
    public async Task Biblioteca_com_tres_livros_marcadores_destaques_notas_e_posicao_vai_e_volta_identica()
    {
        await SemearBibliotecaComDadosAsync(3);
        _ambiente.EscreverArquivosQueNaoEntram();
        var hashDaConfiguracao = AmbienteDeBackup.Sha256DoArquivo(_ambiente.Pastas.ArquivoDeConfiguracao);

        var resultado = await ExecutarAsync();

        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor);
        var info = resultado.Valor;
        Assert.Equal(new ContagensDoBackup(3, 6, 9, 9), info.Contagens);
        Assert.Equal(3, info.PdfsNoPacote);
        Assert.Empty(info.Ausentes);
        Assert.False(info.TemAviso);
        ConferenciaDoPacote.ConferirContraOBancoVivo(_ambiente, info, Trabalho());

        // O backup nao mexe no que nao e dele: config.json igual, e o PDF solto continua la.
        Assert.Equal(hashDaConfiguracao, AmbienteDeBackup.Sha256DoArquivo(_ambiente.Pastas.ArquivoDeConfiguracao));
        Assert.Single(Directory.GetFiles(_ambiente.Pastas.Livros, "orfao.pdf", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Biblioteca_vazia_gera_pacote_valido_so_com_banco_e_manifesto()
    {
        var resultado = await ExecutarAsync();

        Assert.True(resultado.Sucesso);
        Assert.Equal(new ContagensDoBackup(0, 0, 0, 0), resultado.Valor.Contagens);
        Assert.Equal(0, resultado.Valor.PdfsNoPacote);
        ConferenciaDoPacote.ConferirContraOBancoVivo(_ambiente, resultado.Valor, Trabalho());
        using var pacote = new PacoteLidoDeFormaIndependente(resultado.Valor.CaminhoDoArquivo);
        Assert.Equal(["alexandria.db", "manifesto.json"], pacote.Nomes.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Um_livro_so()
    {
        await SemearBibliotecaComDadosAsync(1);

        var resultado = await ExecutarAsync();

        Assert.True(resultado.Sucesso);
        Assert.Equal(1, resultado.Valor.PdfsNoPacote);
        ConferenciaDoPacote.ConferirContraOBancoVivo(_ambiente, resultado.Valor, Trabalho());
    }

    [Fact]
    public async Task Nome_do_arquivo_segue_o_padrao_com_data_e_hora_e_extensao()
    {
        _ambiente.Relogio.Agora = new DateTimeOffset(2026, 3, 9, 7, 5, 59, TimeSpan.Zero);

        var resultado = await ExecutarAsync();

        Assert.Equal("ALEXANDRIA-2026-03-09-0705.alexandria-backup", resultado.Valor.NomeDoArquivo);
    }

    [Fact]
    public async Task Reexecutar_no_mesmo_minuto_nao_sobrescreve_e_usa_sufixo_deterministico()
    {
        var primeiro = (await ExecutarAsync()).Valor;
        var hashDoPrimeiro = AmbienteDeBackup.Sha256DoArquivo(primeiro.CaminhoDoArquivo);
        _ambiente.Relogio.Agora = _ambiente.Relogio.Agora.AddSeconds(5);
        var segundo = (await ExecutarAsync()).Valor;
        var terceiro = (await ExecutarAsync()).Valor;

        Assert.Equal("ALEXANDRIA-2026-12-12-1530.alexandria-backup", primeiro.NomeDoArquivo);
        Assert.Equal("ALEXANDRIA-2026-12-12-1530-2.alexandria-backup", segundo.NomeDoArquivo);
        Assert.Equal("ALEXANDRIA-2026-12-12-1530-3.alexandria-backup", terceiro.NomeDoArquivo);
        Assert.Equal(hashDoPrimeiro, AmbienteDeBackup.Sha256DoArquivo(primeiro.CaminhoDoArquivo));
        Assert.Equal(3, Directory.GetFiles(_ambiente.Destino).Length);
        Assert.All(new[] { primeiro, segundo, terceiro }, i => Assert.True(ConferenciaDoPacote.NomeSegueOPadrao(i.NomeDoArquivo)));
    }

    [Fact]
    public async Task Colisao_com_arquivo_alheio_de_mesmo_nome_tambem_nao_sobrescreve()
    {
        var alheio = Path.Combine(_ambiente.Destino, "ALEXANDRIA-2026-12-12-1530.alexandria-backup");
        await File.WriteAllTextAsync(alheio, "nao e meu");

        var resultado = await ExecutarAsync();

        Assert.Equal("ALEXANDRIA-2026-12-12-1530-2.alexandria-backup", resultado.Valor.NomeDoArquivo);
        Assert.Equal("nao e meu", await File.ReadAllTextAsync(alheio));
    }

    [Fact]
    public async Task PDF_ausente_no_disco_conclui_com_aviso_e_entra_em_ausentes_no_manifesto()
    {
        await SemearBibliotecaComDadosAsync(3);
        var livros = await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None);
        var sumido = livros.First();
        File.Delete(_ambiente.Biblioteca.Armazenamento.ResolverCaminho(sumido.ArquivoRelativo).Valor);

        var resultado = await ExecutarAsync();

        Assert.True(resultado.Sucesso);
        Assert.True(resultado.Valor.TemAviso);
        Assert.Equal([sumido.ArquivoRelativo], resultado.Valor.Ausentes);
        Assert.Equal(2, resultado.Valor.PdfsNoPacote);
        // O livro continua no banco do backup (as anotacoes sao protegidas mesmo sem o PDF).
        Assert.Equal(3, resultado.Valor.Contagens.Livros);
        ConferenciaDoPacote.ConferirContraOBancoVivo(_ambiente, resultado.Valor, Trabalho(), [sumido.ArquivoRelativo]);
    }

    [Fact]
    public async Task PDF_alterado_no_disco_entra_com_o_hash_real_e_vai_para_divergentes()
    {
        await SemearBibliotecaComDadosAsync(2);
        var livros = await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None);
        var alterado = livros.First();
        var caminho = _ambiente.Biblioteca.Armazenamento.ResolverCaminho(alterado.ArquivoRelativo).Valor;
        await File.AppendAllTextAsync(caminho, "bytes a mais");

        var resultado = await ExecutarAsync();

        Assert.True(resultado.Sucesso);
        Assert.Equal([alterado.ArquivoRelativo], resultado.Valor.Divergentes);
        Assert.True(resultado.Valor.TemAviso);
        using var pacote = new PacoteLidoDeFormaIndependente(resultado.Valor.CaminhoDoArquivo);
        Assert.Equal(AmbienteDeBackup.Sha256DoArquivo(caminho), pacote.Sha256(alterado.ArquivoRelativo));
        Assert.Equal([alterado.ArquivoRelativo], pacote.Manifesto.RootElement.GetProperty("divergentes").EnumerateArray().Select(d => d.GetString()));
    }

    [Fact]
    public async Task Nomes_com_unicode_espacos_e_muito_longos_viram_nomes_seguros_e_voltam_intactos()
    {
        var nomes = new[]
        {
            "relatório de leitura – edição nº 1 ção.pdf",
            "日本語の本 📚.pdf",
            "  espaços   internos  .pdf",
            new string('x', 300) + ".pdf",
            "CON.pdf",
            "..\\..\\fuga.pdf",
        };
        foreach (var (nome, i) in nomes.Select((n, i) => (n, i)))
        {
            await _ambiente.SemearLivroAsync($"Livro {i}", semente: 100 + i, nomeOriginal: nome);
        }

        var resultado = await ExecutarAsync();

        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor);
        Assert.Equal(nomes.Length, resultado.Valor.PdfsNoPacote);
        ConferenciaDoPacote.ConferirContraOBancoVivo(_ambiente, resultado.Valor, Trabalho());
        using var pacote = new PacoteLidoDeFormaIndependente(resultado.Valor.CaminhoDoArquivo);
        Assert.All(pacote.Nomes, n =>
        {
            Assert.DoesNotContain("..", n.Split('/'));
            Assert.False(Path.IsPathRooted(n), n);
            Assert.DoesNotContain('\\', n);
            Assert.DoesNotContain(':', n);
        });
    }

    [Fact]
    public async Task Pasta_de_dados_com_unicode_e_espacos_no_caminho()
    {
        // Banco, PDFs, temp e destino dentro de uma raiz com acento, ideograma e espaco (o LocalAppData de um usuario "João da Silva" e assim).
        var raiz = Path.Combine(_ambiente.Raiz, "áéí ção 日本 e espaços");
        var pastas = new Alexandria.Infrastructure.Armazenamento.PastasDoAplicativo(Path.Combine(raiz, "app"));
        pastas.GarantirCriadas();
        var fabrica = new Alexandria.Infrastructure.Persistencia.FabricaDeConexaoSqlite(pastas.ArquivoDoBanco);
        BancoTemporario.NovoMigrador(fabrica).Migrar();
        var armazenamento = new Alexandria.Infrastructure.Armazenamento.ArmazenamentoDeArquivos(
            pastas, new Alexandria.Infrastructure.Tests.Armazenamento.LixeiraFalsa(Path.Combine(raiz, "lixeira")));
        using (var c = fabrica.Abrir())
        {
            var livro = Semente.Livro(c, "Livro unicode");
            var relativo = $"livros/{livro}/relatório ção.pdf";
            var pdf = Path.Combine(pastas.Dados, relativo.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(pdf)!);
            File.WriteAllBytes(pdf, AmbienteDeBackup.BytesDePdf(40_000, 3));
            var arquivo = Semente.Arquivo(c, livro, relativo, AmbienteDeBackup.Sha256DoArquivo(pdf));
            var destaque = Semente.Destaque(c, livro);
            Semente.Nota(c, livro, destaqueId: destaque);
            Semente.Marcador(c, livro);
            Semente.Pagina(c, arquivo, 1, "capitu bentinho");
        }

        var destino = Path.Combine(raiz, "backups ção");
        Directory.CreateDirectory(destino);
        var criar = new Alexandria.Infrastructure.Backup.CriarBackup(
            pastas, new Alexandria.Infrastructure.Persistencia.BancoDeDadosSqlite(fabrica), armazenamento, _ambiente.Relogio, AmbienteDeBackup.VersaoDoApp);

        var resultado = await criar.ExecutarAsync(destino, null, CancellationToken.None);

        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor);
        Assert.Equal(1, resultado.Valor.PdfsNoPacote);
        ConferenciaDoPacote.ConferirContraOBancoVivo(fabrica.CaminhoDoBanco, armazenamento, destino, pastas.Temporaria, resultado.Valor, Trabalho());
    }

    [Fact]
    public async Task Pasta_de_destino_com_unicode_e_espacos()
    {
        var destino = Path.Combine(_ambiente.Raiz, "destino ção 日本 backups");
        Directory.CreateDirectory(destino);
        await SemearBibliotecaComDadosAsync(1);

        var resultado = await _ambiente.Criar().ExecutarAsync(destino, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(destino, Path.GetDirectoryName(resultado.Valor.CaminhoDoArquivo));
        Assert.Single(Directory.GetFiles(destino));
    }

    [Fact]
    public async Task Barra_final_e_caminho_nao_normalizado_no_destino_sao_aceitos()
    {
        var resultado = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino + Path.DirectorySeparatorChar + "." + Path.DirectorySeparatorChar, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(_ambiente.Destino, Path.GetDirectoryName(resultado.Valor.CaminhoDoArquivo));
    }

    [Fact]
    public async Task Progresso_e_monotonico_comeca_no_snapshot_e_termina_concluindo()
    {
        await SemearBibliotecaComDadosAsync(4);

        var resultado = await ExecutarAsync(new Alexandria.Infrastructure.Backup.OpcoesDoBackup { TamanhoDoBuffer = 4096, PassoDoProgressoEmBytes = 4096 });

        Assert.True(resultado.Sucesso);
        Assert.NotEmpty(_progresso);
        Assert.Equal(EtapaDoBackup.Snapshot, _progresso[0].Etapa);
        Assert.Equal(EtapaDoBackup.Concluindo, _progresso[^1].Etapa);
        Assert.Equal(_progresso[^1].Total, _progresso[^1].Atual);
        for (var i = 1; i < _progresso.Count; i++)
        {
            var antes = _progresso[i - 1];
            var agora = _progresso[i];
            Assert.True(agora.Etapa >= antes.Etapa, $"etapa recuou em {i}");
            if (agora.Etapa == antes.Etapa)
            {
                Assert.True(agora.BytesProcessados >= antes.BytesProcessados, $"bytes recuaram em {i}");
                Assert.True(agora.Atual >= antes.Atual, $"contagem recuou em {i}");
            }

            Assert.True(agora.Atual <= agora.Total);
            Assert.True(agora.BytesProcessados <= Math.Max(agora.BytesTotais, agora.BytesProcessados));
        }

        // "Empacotando N de M": 1 banco + 4 PDFs = 5 arquivos, e passa por todos os N.
        var empacotando = _progresso.Where(p => p.Etapa == EtapaDoBackup.Empacotando).ToList();
        Assert.All(empacotando, p => Assert.Equal(5, p.Total));
        Assert.Equal(Enumerable.Range(0, 6), empacotando.Select(p => p.Atual).Distinct().Order());
        Assert.Equal(empacotando[^1].BytesTotais, empacotando[^1].BytesProcessados);
        Assert.True(empacotando.Count > 6, "com bloco pequeno deveria haver progresso por bytes dentro dos arquivos");
    }

    [Fact]
    public async Task Banco_e_manifesto_vao_comprimidos_e_os_PDFs_armazenados_sem_recompressao()
    {
        await SemearBibliotecaComDadosAsync(2);

        var resultado = await ExecutarAsync();

        using var fluxo = File.OpenRead(resultado.Valor.CaminhoDoArquivo);
        var entradas = DiretorioCentralDoZip.Ler(fluxo).Entradas;
        Assert.Equal(DiretorioCentralDoZip.Deflate, entradas.Single(e => e.Nome == "alexandria.db").Metodo);
        Assert.Equal(DiretorioCentralDoZip.Deflate, entradas.Single(e => e.Nome == "manifesto.json").Metodo);
        Assert.All(entradas.Where(e => e.Nome.EndsWith(".pdf", StringComparison.Ordinal)), e =>
        {
            Assert.Equal(DiretorioCentralDoZip.Armazenado, e.Metodo);
            Assert.Equal(e.Original, e.Compactado);
        });
        Assert.True(entradas.Single(e => e.Nome == "alexandria.db").Compactado < entradas.Single(e => e.Nome == "alexandria.db").Original);
    }

    [Fact]
    public async Task Sem_observador_de_progresso_funciona()
    {
        var resultado = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
    }
}

/// <summary><see cref="IProgress{T}"/> sincrono (o Progress&lt;T&gt; posta em outro contexto e embaralha a ordem dos testes).</summary>
internal sealed class ProgressoSincrono<T> : IProgress<T>
{
    private readonly Action<T> _aoReportar;

    public ProgressoSincrono(Action<T> aoReportar) => _aoReportar = aoReportar;

    public void Report(T value) => _aoReportar(value);
}
