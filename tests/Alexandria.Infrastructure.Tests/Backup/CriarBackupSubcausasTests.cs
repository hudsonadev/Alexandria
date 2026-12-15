using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// E6-5: os erros de backup que o codigo sozinho nao distingue (<c>backup_destino_invalido</c>, <c>backup_sem_espaco</c>) trazem uma SUBCAUSA tipada e,
/// quando o programa os conhece, os bytes necessarios e livres. O codigo e a mensagem continuam os mesmos (testes do E6-1 a E6-4 intactos) e o
/// detalhe nunca carrega caminho.
/// </summary>
public sealed class CriarBackupSubcausasTests : IDisposable
{
    private readonly AmbienteDeBackup _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    private async Task SemearAsync(int livros = 2)
    {
        for (var i = 0; i < livros; i++)
        {
            var livro = await _ambiente.SemearLivroAsync($"Livro {i}", tamanho: 40_000, semente: i + 1);
            _ambiente.Biblioteca.SemearDependentes(livro);
        }
    }

    private async Task<Resultado<InfoBackup>> ExecutarAsync(string? destino = null, OpcoesDoBackup? opcoes = null, IBancoDeDados? banco = null) =>
        await _ambiente.Criar(opcoes, banco).ExecutarAsync(destino ?? _ambiente.Destino, null, CancellationToken.None);

    private static DetalheDoErro Detalhe(Resultado<InfoBackup> r, CodigoErro codigo)
    {
        Assert.True(r.Falhou);
        Assert.Equal(codigo, r.Erro.Codigo);
        Assert.Equal(CodigosDeErro.MensagemPadrao(codigo), r.Erro.Mensagem); // a mensagem nao mudou
        var detalhe = r.Erro.ObterDetalhe();
        Assert.NotNull(detalhe);
        return detalhe;
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Pasta_nao_informada(string destino)
    {
        var d = Detalhe(await ExecutarAsync(destino), CodigosDeErro.Backup.DestinoInvalido);

        Assert.Equal(SubcausaDoErro.PastaNaoInformada, d.Subcausa);
        Assert.Null(d.BytesNecessarios);
        Assert.Null(d.BytesLivres);
    }

    [Theory]
    [InlineData("relativa\\pasta")]
    [InlineData("C:\\pasta\0invalida")]
    public async Task Caminho_relativo_ou_com_caractere_nulo(string destino)
    {
        var d = Detalhe(await ExecutarAsync(destino), CodigosDeErro.Backup.DestinoInvalido);

        Assert.Equal(SubcausaDoErro.CaminhoInvalido, d.Subcausa);
    }

    [Fact]
    public async Task Pasta_inexistente()
    {
        var d = Detalhe(await ExecutarAsync(Path.Combine(_ambiente.Raiz, "nao-existe")), CodigosDeErro.Backup.DestinoInvalido);

        Assert.Equal(SubcausaDoErro.PastaInexistente, d.Subcausa);
    }

    [Fact]
    public async Task Destino_que_e_um_arquivo_conta_como_pasta_inexistente()
    {
        var arquivo = Path.Combine(_ambiente.Raiz, "arquivo.txt");
        await File.WriteAllTextAsync(arquivo, "x");

        var d = Detalhe(await ExecutarAsync(arquivo), CodigosDeErro.Backup.DestinoInvalido);

        Assert.Equal(SubcausaDoErro.PastaInexistente, d.Subcausa);
    }

    [Theory]
    [InlineData("dados")]
    [InlineData("temp")]
    [InlineData(".")]
    public async Task Dentro_do_proprio_aplicativo(string subpasta)
    {
        var destino = Path.GetFullPath(Path.Combine(_ambiente.Pastas.Raiz, subpasta));

        var d = Detalhe(await ExecutarAsync(destino), CodigosDeErro.Backup.DestinoInvalido);

        Assert.Equal(SubcausaDoErro.DentroDoAplicativo, d.Subcausa);
    }

    [Fact]
    public async Task Sem_permissao_ao_criar_o_arquivo()
    {
        var opcoes = new OpcoesDoBackup { CriarSaida = _ => throw new UnauthorizedAccessException() };

        var d = Detalhe(await ExecutarAsync(opcoes: opcoes), CodigosDeErro.Backup.DestinoInvalido);

        Assert.Equal(SubcausaDoErro.SemPermissao, d.Subcausa);
    }

    [Fact]
    public async Task Pasta_que_sumiu_entre_a_conferencia_e_a_criacao_do_arquivo()
    {
        var opcoes = new OpcoesDoBackup { CriarSaida = _ => throw new DirectoryNotFoundException() };

        var d = Detalhe(await ExecutarAsync(opcoes: opcoes), CodigosDeErro.Backup.DestinoInvalido);

        Assert.Equal(SubcausaDoErro.PastaInexistente, d.Subcausa);
    }

    [Fact]
    public async Task Outra_recusa_do_destino_ao_criar_o_arquivo()
    {
        var opcoes = new OpcoesDoBackup { CriarSaida = _ => throw new IOException("recusado") };

        var d = Detalhe(await ExecutarAsync(opcoes: opcoes), CodigosDeErro.Backup.DestinoInvalido);

        Assert.Equal(SubcausaDoErro.DestinoRecusado, d.Subcausa);
    }

    [Fact]
    public async Task Fat32_recusa_pacote_grande_e_diz_o_tamanho_do_pacote()
    {
        await SemearAsync(2);
        var opcoes = new OpcoesDoBackup { LimiteDoArquivoNoFat32 = 50_000, ConsultarVolume = _ => new VolumeDoDestino(long.MaxValue, "FAT32") };

        var d = Detalhe(await ExecutarAsync(opcoes: opcoes), CodigosDeErro.Backup.DestinoInvalido);

        Assert.Equal(SubcausaDoErro.ArquivoGrandeDemaisParaOVolume, d.Subcausa);
        Assert.True(d.BytesNecessarios > 50_000);
    }

    [Fact]
    public async Task Arquivo_grande_demais_descoberto_durante_a_gravacao()
    {
        await SemearAsync(2);
        var opcoes = new OpcoesDoBackup
        {
            CriarSaida = caminho => new FluxoQueEncheODisco(new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None), limite: 60_000, hresult: unchecked((int)0x800700DF)),
        };

        var d = Detalhe(await ExecutarAsync(opcoes: opcoes), CodigosDeErro.Backup.DestinoInvalido);

        Assert.Equal(SubcausaDoErro.ArquivoGrandeDemaisParaOVolume, d.Subcausa);
    }

    [Fact]
    public async Task Sem_espaco_no_destino_traz_bytes_necessarios_e_livres()
    {
        await SemearAsync();
        var opcoes = new OpcoesDoBackup { ConsultarVolume = _ => new VolumeDoDestino(10_000, "NTFS") };

        var d = Detalhe(await ExecutarAsync(opcoes: opcoes), CodigosDeErro.Backup.SemEspaco);

        Assert.Equal(SubcausaDoErro.EspacoInsuficienteNoDestino, d.Subcausa);
        Assert.Equal(10_000, d.BytesLivres);
        Assert.True(d.BytesNecessarios > 10_000 + opcoes.MargemDeEspacoEmBytes - 1, "o necessario inclui o pacote e a margem");
    }

    [Fact]
    public async Task Disco_cheio_no_meio_da_gravacao_nao_inventa_numeros()
    {
        await SemearAsync(3);
        var opcoes = new OpcoesDoBackup
        {
            CriarSaida = caminho => new FluxoQueEncheODisco(new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None), limite: 60_000),
        };

        var d = Detalhe(await ExecutarAsync(opcoes: opcoes), CodigosDeErro.Backup.SemEspaco);

        Assert.Equal(SubcausaDoErro.DiscoCheioDuranteAGravacao, d.Subcausa);
        Assert.Null(d.BytesNecessarios);
        Assert.Null(d.BytesLivres);
    }

    [Fact]
    public async Task Disco_cheio_do_banco_no_snapshot_aponta_para_a_pasta_do_aplicativo()
    {
        var banco = new BancoFalso(_ambiente.Banco) { AoCriarSnapshot = () => throw new FalhaDePersistenciaException("cheio", new SqliteException("database or disk is full", 13)) };

        var d = Detalhe(await ExecutarAsync(banco: banco), CodigosDeErro.Backup.SemEspaco);

        Assert.Equal(SubcausaDoErro.EspacoInsuficienteNaPastaDoAplicativo, d.Subcausa);
    }

    [Fact]
    public void Erro_sem_detalhe_continua_valido_e_o_detalhe_e_opcional()
    {
        var simples = CodigosDeErro.ErroPadrao(CodigosDeErro.Backup.FalhaNoSnapshot);

        Assert.Null(simples.Detalhe);
        Assert.Null(simples.ObterDetalhe());
        Assert.False(new DetalheDoErro(SubcausaDoErro.PastaInexistente).PodeMostrarNaPasta);
        Assert.True(new DetalheDoErro(SubcausaDoErro.CopiaAnteriorPendente).PodeMostrarNaPasta);
    }
}
