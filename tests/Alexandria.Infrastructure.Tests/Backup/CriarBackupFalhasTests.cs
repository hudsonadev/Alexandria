using System.Security.AccessControl;
using System.Security.Principal;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>Em toda falha: erro tipado e claro, mensagem sem caminho, NADA na pasta de destino e nada no temp do app.</summary>
public sealed class CriarBackupFalhasTests : IDisposable
{
    private readonly AmbienteDeBackup _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    private async Task<Resultado<InfoBackup>> ExecutarAsync(string? destino = null, OpcoesDoBackup? opcoes = null, IBancoDeDados? banco = null, IProgress<ProgressoBackup>? progresso = null, CancellationToken ct = default) =>
        await _ambiente.Criar(opcoes, banco).ExecutarAsync(destino ?? _ambiente.Destino, progresso, ct);

    private void AssertFalhaLimpa(Resultado<InfoBackup> resultado, CodigoErro esperado, string? destino = null)
    {
        Assert.True(resultado.Falhou);
        Assert.Equal(esperado, resultado.Erro.Codigo);
        Assert.Equal(CodigosDeErro.MensagemPadrao(esperado), resultado.Erro.Mensagem);
        Assert.DoesNotContain(_ambiente.Raiz, resultado.Erro.Mensagem);
        Assert.DoesNotContain(@":\", resultado.Erro.Mensagem);
        AssertNadaSobrou(destino);
    }

    private void AssertNadaSobrou(string? destino = null)
    {
        destino ??= _ambiente.Destino;
        if (Directory.Exists(destino))
        {
            Assert.Empty(Directory.GetFileSystemEntries(destino));
        }

        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
    }

    private async Task SemearAsync(int livros = 2)
    {
        for (var i = 0; i < livros; i++)
        {
            var livro = await _ambiente.SemearLivroAsync($"Livro {i}", tamanho: 40_000, semente: i + 1);
            _ambiente.Biblioteca.SemearDependentes(livro);
        }
    }

    // ---------------------------------------------------------------- destino

    [Fact]
    public async Task Destino_inexistente_falha_com_destino_invalido_e_nao_cria_a_pasta()
    {
        var inexistente = Path.Combine(_ambiente.Raiz, "nao-existe", "mais-fundo");

        var resultado = await ExecutarAsync(inexistente);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.DestinoInvalido);
        Assert.False(Directory.Exists(inexistente));
        Assert.False(Directory.Exists(Path.Combine(_ambiente.Raiz, "nao-existe")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("relativa\\pasta")]
    [InlineData("C:\\pasta|invalida?")]
    [InlineData("\\\\servidor-que-nao-existe\\compartilhamento")]
    public async Task Destino_vazio_relativo_com_caractere_invalido_ou_inalcancavel_falha_sem_criar_nada(string destino)
    {
        var resultado = await ExecutarAsync(destino);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.DestinoInvalido);
    }

    [Fact]
    public async Task Destino_que_e_um_arquivo_falha()
    {
        var arquivo = Path.Combine(_ambiente.Raiz, "arquivo.txt");
        await File.WriteAllTextAsync(arquivo, "x");

        var resultado = await ExecutarAsync(arquivo);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.DestinoInvalido);
        Assert.Equal("x", await File.ReadAllTextAsync(arquivo));
    }

    [Theory]
    [InlineData("dados")]
    [InlineData("dados\\livros")]
    [InlineData("temp")]
    [InlineData("logs")]
    [InlineData(".")]
    public async Task Pasta_do_proprio_aplicativo_nunca_e_destino(string subpasta)
    {
        await SemearAsync(1);
        var destino = Path.GetFullPath(Path.Combine(_ambiente.Pastas.Raiz, subpasta));
        var antes = Directory.GetFileSystemEntries(destino, "*", SearchOption.AllDirectories).Order().ToList();

        var resultado = await ExecutarAsync(destino);

        Assert.True(resultado.Falhou);
        Assert.Equal(CodigosDeErro.Backup.DestinoInvalido, resultado.Erro.Codigo);
        Assert.Equal(antes, Directory.GetFileSystemEntries(destino, "*", SearchOption.AllDirectories).Order().ToList());
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task Destino_sem_permissao_de_escrita_falha_com_destino_invalido_e_nada_e_criado()
    {
        var protegida = Path.Combine(_ambiente.Raiz, "somente-leitura");
        Directory.CreateDirectory(protegida);
        var info = new DirectoryInfo(protegida);
        var usuario = WindowsIdentity.GetCurrent().User!;
        var regra = new FileSystemAccessRule(
            usuario, FileSystemRights.CreateFiles | FileSystemRights.WriteData | FileSystemRights.AppendData,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Deny);
        var seguranca = info.GetAccessControl();
        seguranca.AddAccessRule(regra);
        info.SetAccessControl(seguranca);
        try
        {
            var resultado = await ExecutarAsync(protegida);

            AssertFalhaLimpa(resultado, CodigosDeErro.Backup.DestinoInvalido, protegida);
        }
        finally
        {
            seguranca = info.GetAccessControl();
            seguranca.RemoveAccessRule(regra);
            info.SetAccessControl(seguranca);
        }
    }

    [Fact]
    public async Task Recusa_de_permissao_ao_criar_o_arquivo_e_destino_invalido()
    {
        var opcoes = new OpcoesDoBackup { CriarSaida = _ => throw new UnauthorizedAccessException() };

        var resultado = await ExecutarAsync(opcoes: opcoes);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.DestinoInvalido);
    }

    // ---------------------------------------------------------------- espaco

    [Fact]
    public async Task Espaco_livre_menor_que_o_pacote_falha_antes_de_gravar_e_nada_sobra()
    {
        await SemearAsync();
        var opcoes = new OpcoesDoBackup { ConsultarVolume = _ => new VolumeDoDestino(10_000, "NTFS") };

        var resultado = await ExecutarAsync(opcoes: opcoes);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.SemEspaco);
    }

    [Fact]
    public async Task Espaco_livre_igual_ao_tamanho_do_conteudo_ainda_falha_porque_falta_a_margem()
    {
        await SemearAsync(1);
        long necessario = 0;
        var sondagem = new OpcoesDoBackup
        {
            MargemDeEspacoEmBytes = 0,
            ConsultarVolume = _ => new VolumeDoDestino(long.MaxValue, "NTFS"),
        };
        var info = (await ExecutarAsync(opcoes: sondagem)).Valor;
        using (var p = new PacoteLidoDeFormaIndependente(info.CaminhoDoArquivo))
        {
            necessario = p.Entrada("alexandria.db").Length + p.Entrada(p.Nomes.Single(n => n.StartsWith("livros/", StringComparison.Ordinal))).Length;
        }

        File.Delete(info.CaminhoDoArquivo);
        var apertado = new OpcoesDoBackup { ConsultarVolume = _ => new VolumeDoDestino(necessario, "NTFS") };

        var resultado = await ExecutarAsync(opcoes: apertado);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.SemEspaco);
    }

    [Fact]
    public async Task Volume_de_espaco_desconhecido_nao_impede_o_backup()
    {
        var opcoes = new OpcoesDoBackup { ConsultarVolume = _ => new VolumeDoDestino(null, null) };

        var resultado = await ExecutarAsync(opcoes: opcoes);

        Assert.True(resultado.Sucesso);
    }

    [Fact]
    public async Task Disco_cheio_no_meio_da_gravacao_falha_com_sem_espaco_e_nao_deixa_lixo()
    {
        await SemearAsync(3);
        var opcoes = new OpcoesDoBackup
        {
            CriarSaida = caminho => new FluxoQueEncheODisco(new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None), limite: 60_000),
        };

        var resultado = await ExecutarAsync(opcoes: opcoes);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.SemEspaco);
    }

    [Fact]
    public async Task Disco_cheio_do_proprio_banco_no_snapshot_tambem_e_sem_espaco()
    {
        var banco = new BancoFalso(_ambiente.Banco) { AoCriarSnapshot = () => throw new FalhaDePersistenciaException("cheio", new SqliteException("database or disk is full", 13)) };

        var resultado = await ExecutarAsync(banco: banco);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.SemEspaco);
    }

    [Fact]
    public async Task Destino_FAT32_recusa_pacote_acima_do_limite_de_4_GB()
    {
        await SemearAsync(2);
        // O limite real (4 GB) sem gerar 4 GB: o teste baixa o limite, o codigo e o mesmo.
        var opcoes = new OpcoesDoBackup { LimiteDoArquivoNoFat32 = 50_000, ConsultarVolume = _ => new VolumeDoDestino(long.MaxValue, "FAT32") };

        var resultado = await ExecutarAsync(opcoes: opcoes);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.DestinoInvalido);
    }

    [Fact]
    public async Task Destino_exFAT_ou_NTFS_com_o_mesmo_tamanho_nao_e_recusado()
    {
        await SemearAsync(2);
        var opcoes = new OpcoesDoBackup { LimiteDoArquivoNoFat32 = 50_000, ConsultarVolume = _ => new VolumeDoDestino(long.MaxValue, "exFAT") };

        var resultado = await ExecutarAsync(opcoes: opcoes);

        Assert.True(resultado.Sucesso);
    }

    [Fact]
    public async Task Arquivo_grande_demais_para_o_volume_durante_a_gravacao_e_destino_invalido()
    {
        await SemearAsync(2);
        var opcoes = new OpcoesDoBackup
        {
            CriarSaida = caminho => new FluxoQueEncheODisco(new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None), limite: 60_000, hresult: unchecked((int)0x800700DF)),
        };

        var resultado = await ExecutarAsync(opcoes: opcoes);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.DestinoInvalido);
    }

    // ---------------------------------------------------------------- snapshot

    [Fact]
    public async Task Falha_do_snapshot_e_backup_falha_snapshot_e_nada_sobra()
    {
        await SemearAsync();
        var banco = new BancoFalso(_ambiente.Banco) { AoCriarSnapshot = () => throw new FalhaDePersistenciaException("banco ocupado", new SqliteException("busy", 5)) };

        var resultado = await ExecutarAsync(banco: banco);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.FalhaNoSnapshot);
    }

    [Fact]
    public async Task Snapshot_que_nao_passa_na_integridade_aborta_sem_gerar_backup_ruim()
    {
        await SemearAsync();
        var banco = new BancoFalso(_ambiente.Banco) { Integridade = new ResultadoDeIntegridade(["integrity_check: *** in database main ***"]) };

        var resultado = await ExecutarAsync(banco: banco);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.FalhaNoSnapshot);
    }

    [Fact]
    public async Task Banco_que_nao_e_do_ALEXANDRIA_nao_vira_backup()
    {
        // Banco "vivo" de outro programa: o snapshot sai, mas a identidade (application_id) reprova.
        var alheio = Path.Combine(_ambiente.Raiz, "alheio.db");
        using (var c = new SqliteConnection($"Data Source={alheio};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE x (a); INSERT INTO x VALUES (1)";
            cmd.ExecuteNonQuery();
        }

        var banco = new Alexandria.Infrastructure.Persistencia.BancoDeDadosSqlite(new Alexandria.Infrastructure.Persistencia.FabricaDeConexaoSqlite(alheio));
        var resultado = await ExecutarAsync(banco: banco);

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.FalhaNoSnapshot);
    }

    // ---------------------------------------------------------------- empacotamento

    [Fact]
    public async Task PDF_aberto_com_exclusividade_por_outro_programa_falha_ao_empacotar_e_nada_sobra()
    {
        await SemearAsync(2);
        var livros = await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None);
        var caminho = _ambiente.Biblioteca.Armazenamento.ResolverCaminho(livros[0].ArquivoRelativo).Valor;
        using var trava = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.None);

        var resultado = await ExecutarAsync();

        AssertFalhaLimpa(resultado, CodigosDeErro.Backup.FalhaAoEmpacotar);
    }

    [Fact]
    public async Task PDF_aberto_para_leitura_por_outro_leitor_nao_atrapalha()
    {
        await SemearAsync(2);
        var livros = await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None);
        var caminho = _ambiente.Biblioteca.Armazenamento.ResolverCaminho(livros[0].ArquivoRelativo).Valor;
        using var leitor = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read);

        var resultado = await ExecutarAsync();

        Assert.True(resultado.Sucesso);
        Assert.Empty(resultado.Valor.Ausentes);
    }

    [Fact]
    public async Task PDF_que_some_entre_o_planejamento_e_a_leitura_vira_ausente_sem_falhar()
    {
        await SemearAsync(3);
        var abertos = 0;
        var opcoes = new OpcoesDoBackup
        {
            AbrirPdf = caminho => ++abertos == 2
                ? throw new FileNotFoundException()
                : new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read),
        };

        var resultado = await ExecutarAsync(opcoes: opcoes);

        Assert.True(resultado.Sucesso);
        Assert.Single(resultado.Valor.Ausentes);
        Assert.Equal(2, resultado.Valor.PdfsNoPacote);
        ConferenciaDoPacote.ConferirContraOBancoVivo(_ambiente, resultado.Valor, Path.Combine(_ambiente.Raiz, "trabalho"), resultado.Valor.Ausentes.ToList());
    }

    [Fact]
    public async Task Livro_cujo_caminho_gravado_nao_e_seguro_vira_ausente_e_nunca_vira_entrada_do_ZIP()
    {
        await SemearAsync(2);
        var armazenamento = new ArmazenamentoQueRecusaUm(_ambiente.Biblioteca.Armazenamento);

        var resultado = await _ambiente.Criar(armazenamento: armazenamento).ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Single(resultado.Valor.Ausentes);
        Assert.Equal(1, resultado.Valor.PdfsNoPacote);
    }

    // ---------------------------------------------------------------- cancelamento (so o minimo; o formal e do E6-2)

    [Fact]
    public async Task Token_ja_cancelado_lanca_e_nao_cria_nada()
    {
        using var origem = new CancellationTokenSource();
        await origem.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ExecutarAsync(ct: origem.Token));

        AssertNadaSobrou();
    }

    [Fact]
    public async Task Cancelar_no_meio_do_empacotamento_lanca_e_apaga_o_temporario()
    {
        await SemearAsync(3);
        using var origem = new CancellationTokenSource();
        var progresso = new ProgressoSincrono<ProgressoBackup>(p =>
        {
            if (p.Etapa == EtapaDoBackup.Empacotando && p.Atual >= 2)
            {
                origem.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ExecutarAsync(progresso: progresso, ct: origem.Token));

        AssertNadaSobrou();
    }

    [Fact]
    public async Task Depois_de_uma_falha_um_novo_backup_funciona()
    {
        await SemearAsync();
        var falha = await ExecutarAsync(opcoes: new OpcoesDoBackup { ConsultarVolume = _ => new VolumeDoDestino(1, "NTFS") });
        AssertFalhaLimpa(falha, CodigosDeErro.Backup.SemEspaco);

        var certo = await ExecutarAsync();

        Assert.True(certo.Sucesso);
        Assert.Equal("ALEXANDRIA-2026-12-12-1530.alexandria-backup", certo.Valor.NomeDoArquivo);
    }
}

/// <summary>Fluxo que acusa "disco cheio" depois de <c>limite</c> bytes gravados, como o Windows faria.</summary>
internal sealed class FluxoQueEncheODisco : Stream
{
    private readonly Stream _interno;
    private readonly long _limite;
    private readonly int _hresult;
    private long _gravados;

    public FluxoQueEncheODisco(Stream interno, long limite, int hresult = unchecked((int)0x80070070))
    {
        _interno = interno;
        _limite = limite;
        _hresult = hresult;
    }

    public override bool CanRead => false;

    public override bool CanSeek => _interno.CanSeek;

    public override bool CanWrite => true;

    public override long Length => _interno.Length;

    public override long Position
    {
        get => _interno.Position;
        set => _interno.Position = value;
    }

    public override void Flush() => _interno.Flush();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => _interno.Seek(offset, origin);

    public override void SetLength(long value) => _interno.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_gravados + buffer.Length > _limite)
        {
            throw new IOException("Nao ha espaco suficiente no disco.", _hresult);
        }

        _interno.Write(buffer);
        _gravados += buffer.Length;
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Write(buffer.Span);
        return ValueTask.CompletedTask;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _interno.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Banco que delega no real, com ganchos para simular falhas do snapshot.</summary>
internal sealed class BancoFalso : IBancoDeDados
{
    private readonly IBancoDeDados _real;

    public BancoFalso(IBancoDeDados real) => _real = real;

    public Action? AoCriarSnapshot { get; set; }

    public Action? DepoisDoSnapshot { get; set; }

    public ResultadoDeIntegridade? Integridade { get; set; }

    public async Task CriarSnapshotAsync(string arquivoDestino, CancellationToken ct)
    {
        AoCriarSnapshot?.Invoke();
        await _real.CriarSnapshotAsync(arquivoDestino, ct);
        DepoisDoSnapshot?.Invoke();
    }

    public Task<ResultadoDeIntegridade> VerificarIntegridadeAsync(string arquivoBanco, CancellationToken ct) =>
        Integridade is { } fixa ? Task.FromResult(fixa) : _real.VerificarIntegridadeAsync(arquivoBanco, ct);

    public Task<InventarioDoBanco> LerInventarioAsync(string arquivoBanco, CancellationToken ct) => _real.LerInventarioAsync(arquivoBanco, ct);

    public Task<ContagensDoBackup> ContarEmUsoAsync(CancellationToken ct) => _real.ContarEmUsoAsync(ct);
}

/// <summary>Armazenamento que delega no real, mas nao consegue resolver o caminho do primeiro livro (como num rel_path adulterado).</summary>
internal sealed class ArmazenamentoQueRecusaUm : IArmazenamentoArquivos
{
    private readonly IArmazenamentoArquivos _real;
    private string? _recusado;

    public ArmazenamentoQueRecusaUm(IArmazenamentoArquivos real) => _real = real;

    public Resultado<string> ResolverCaminho(string caminhoRelativo)
    {
        _recusado ??= caminhoRelativo;
        return caminhoRelativo == _recusado
            ? Resultado<string>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.CaminhoInvalido))
            : _real.ResolverCaminho(caminhoRelativo);
    }

    public bool Existe(string caminhoRelativo) => _real.Existe(caminhoRelativo);

    public long EspacoLivreBytes() => _real.EspacoLivreBytes();

    public Task<Resultado> ValidarOrigemPdfAsync(string origem, CancellationToken ct) => _real.ValidarOrigemPdfAsync(origem, ct);

    public Task<Resultado<ArquivoEmStaging>> CopiarParaStagingAsync(string origem, IProgress<long>? bytes, CancellationToken ct) => _real.CopiarParaStagingAsync(origem, bytes, ct);

    public Task<Resultado<string>> ConfirmarAsync(ArquivoEmStaging staging, LivroId id, string nomeOriginal, CancellationToken ct) => _real.ConfirmarAsync(staging, id, nomeOriginal, ct);

    public Resultado<string> ResolverCaminhoDoStaging(ArquivoEmStaging staging) => _real.ResolverCaminhoDoStaging(staging);

    public Task DescartarStagingAsync(ArquivoEmStaging staging) => _real.DescartarStagingAsync(staging);

    public Task<int> LimparStagingOrfaoAsync(CancellationToken ct) => _real.LimparStagingOrfaoAsync(ct);

    public Task<Resultado> EnviarParaLixeiraAsync(string caminhoRelativo, CancellationToken ct) => _real.EnviarParaLixeiraAsync(caminhoRelativo, ct);

    public Task<Resultado> ApagarDefinitivamenteAsync(string caminhoRelativo, CancellationToken ct) => _real.ApagarDefinitivamenteAsync(caminhoRelativo, ct);
}
