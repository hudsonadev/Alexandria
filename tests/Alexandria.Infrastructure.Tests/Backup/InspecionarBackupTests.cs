using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Tests.Catalogo;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// Inspecao rapida do backup (E6-3, passo 1 da restauracao): o que a tela "atual x backup" recebe e as recusas tipadas. A inspecao so le o
/// diretorio central e o manifesto, nunca grava e nunca toca em dados\.
/// </summary>
public sealed class InspecionarBackupTests : IDisposable
{
    private readonly AmbienteDeBackup _ambiente = new();
    private readonly string _trabalho;
    private string _bom = "";

    public InspecionarBackupTests()
    {
        _trabalho = Path.Combine(_ambiente.Raiz, "adulterados");
        Directory.CreateDirectory(_trabalho);
    }

    public void Dispose() => _ambiente.Dispose();

    private async Task<string> CriarBomAsync(int livros = 3)
    {
        _bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente, livros);
        return _bom;
    }

    private string Destino(string nome) => Path.Combine(_trabalho, nome);

    private Task<Resultado<InfoBackup>> InspecionarAsync(string arquivo, OpcoesDoBackup? opcoes = null, int? versaoDoApp = null) =>
        RestauracaoDeTeste.Inspetor(_ambiente, opcoes, versaoDoApp: versaoDoApp).ExecutarAsync(arquivo, CancellationToken.None);

    private async Task AssertRecusadoAsync(string arquivo, Alexandria.Domain.CodigoErro codigo, string? trechoDoDetalhe = null, int? versaoDoApp = null)
    {
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);

        var r = await InspecionarAsync(arquivo, versaoDoApp: versaoDoApp);

        Assert.True(r.Falhou, "o arquivo deveria ter sido recusado");
        Assert.Equal(codigo, r.Erro.Codigo);
        Assert.StartsWith(CodigosDeErro.MensagemPadrao(codigo), r.Erro.Mensagem, StringComparison.Ordinal);
        if (trechoDoDetalhe is not null)
        {
            Assert.Contains(trechoDoDetalhe, r.Erro.Mensagem, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(_ambiente.Raiz, r.Erro.Mensagem);
        Assert.DoesNotContain(@":\", r.Erro.Mensagem);
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
    }

    // ---------------------------------------------------------------- o que a tela recebe

    [Fact]
    public async Task Pacote_bom_expoe_o_manifesto_o_tamanho_e_as_contagens_atuais()
    {
        await CriarBomAsync();
        var antes = AmbienteDeBackup.Sha256DoArquivo(_bom);

        var r = await InspecionarAsync(_bom);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        var info = r.Valor;
        Assert.Equal(_bom, info.CaminhoDoArquivo);
        Assert.Equal(new FileInfo(_bom).Length, info.TamanhoEmBytes);
        Assert.Equal(_ambiente.Relogio.Agora, info.CriadoEm);
        Assert.Equal(1, info.VersaoDoFormato);
        Assert.Equal(AmbienteDeBackup.VersaoDoApp, info.VersaoDoApp);
        Assert.Equal(RestauracaoDeTeste.Scripts.Count, info.VersaoDoEsquema);
        Assert.Equal(RestauracaoDeTeste.Scripts.Count, info.VersaoDoEsquemaDoApp);
        Assert.False(info.ExigeMigracao);
        Assert.Equal(3, info.PdfsNoPacote);
        Assert.Empty(info.Ausentes);
        Assert.Empty(info.Divergentes);
        Assert.False(info.TemAviso);
        Assert.Equal(3, info.Contagens.Livros);
        Assert.True(info.Contagens.Destaques > 0 && info.Contagens.Notas > 0 && info.Contagens.Marcadores > 0);
        Assert.Equal(info.Contagens, info.ContagensAtuais);
        Assert.Equal(antes, AmbienteDeBackup.Sha256DoArquivo(_bom));
    }

    [Fact]
    public async Task Contagens_atuais_acompanham_a_biblioteca_e_as_do_backup_ficam_fixas()
    {
        await CriarBomAsync();
        var livro = await _ambiente.SemearLivroAsync("Chegou depois");
        _ambiente.Biblioteca.SemearDependentes(livro, destaques: 4, notasSoltas: 2, marcadores: 3);

        var info = (await InspecionarAsync(_bom)).Valor;

        Assert.Equal(3, info.Contagens.Livros);
        Assert.Equal(4, info.ContagensAtuais!.Livros);
        Assert.True(info.ContagensAtuais.Destaques > info.Contagens.Destaques);
        Assert.True(info.ContagensAtuais.Notas > info.Contagens.Notas);
    }

    [Fact]
    public async Task Ausentes_e_divergentes_do_manifesto_chegam_a_tela()
    {
        for (var i = 0; i < 3; i++)
        {
            _ambiente.Biblioteca.SemearDependentes(await _ambiente.SemearLivroAsync($"Livro {i}", semente: i + 1));
        }

        var livros = await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None);
        var sumido = livros[0];
        var alterado = livros[1];
        File.Delete(_ambiente.Biblioteca.Armazenamento.ResolverCaminho(sumido.ArquivoRelativo).Valor);
        await File.AppendAllTextAsync(_ambiente.Biblioteca.Armazenamento.ResolverCaminho(alterado.ArquivoRelativo).Valor, "mais bytes");
        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        var r = await InspecionarAsync(backup.Valor.CaminhoDoArquivo);

        Assert.True(r.Sucesso);
        Assert.Equal([sumido.ArquivoRelativo], r.Valor.Ausentes);
        Assert.Equal([alterado.ArquivoRelativo], r.Valor.Divergentes);
        Assert.True(r.Valor.TemAviso);
        Assert.Equal(2, r.Valor.PdfsNoPacote);
        Assert.Equal(3, r.Valor.Contagens.Livros);
    }

    [Fact]
    public async Task Backup_de_esquema_mais_antigo_e_aceito_e_marcado_para_migrar()
    {
        await CriarBomAsync();

        var r = await InspecionarAsync(_bom, versaoDoApp: RestauracaoDeTeste.Versao + 1);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal(RestauracaoDeTeste.Versao, r.Valor.VersaoDoEsquema);
        Assert.Equal(RestauracaoDeTeste.Versao + 1, r.Valor.VersaoDoEsquemaDoApp);
        Assert.True(r.Valor.ExigeMigracao);
    }

    [Fact]
    public async Task Banco_em_uso_que_nao_responde_nao_derruba_a_inspecao_so_deixa_as_atuais_nulas()
    {
        await CriarBomAsync();
        var inspetor = RestauracaoDeTeste.Inspetor(_ambiente, banco: new BancoQueNaoConta(_ambiente.Banco));

        var r = await inspetor.ExecutarAsync(_bom, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Null(r.Valor.ContagensAtuais);
        Assert.Equal(3, r.Valor.Contagens.Livros);
    }

    // ---------------------------------------------------------------- barata e sem efeitos

    [Fact]
    public async Task Inspecao_le_so_o_diretorio_central_e_o_manifesto_nunca_os_PDFs()
    {
        for (var i = 0; i < 3; i++)
        {
            var origem = Path.Combine(_ambiente.Biblioteca.Disco.Origens, $"g{i}.pdf");
            AmbienteDeBackup.EscreverPdfSintetico(origem, 6L * 1024 * 1024, semente: i + 1);
            _ambiente.Biblioteca.SemearDependentes(await _ambiente.SemearLivroDeArquivoAsync(origem, $"Grande {i}", $"g{i}.pdf"));
            File.Delete(origem);
        }

        var backup = (await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None)).Valor;
        FluxoQueConta? fluxo = null;
        var opcoes = new OpcoesDoBackup
        {
            AbrirPacote = c => fluxo = new FluxoQueConta(new FileStream(c, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan)),
        };

        var r = await InspecionarAsync(backup.CaminhoDoArquivo, opcoes);

        Assert.True(r.Sucesso);
        Assert.True(backup.TamanhoEmBytes > 18L * 1024 * 1024);
        Assert.True(fluxo!.BytesLidos < 256 * 1024, $"a inspecao leu {fluxo.BytesLidos} bytes de um pacote de {backup.TamanhoEmBytes}");
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
    }

    [Fact]
    public async Task Inspecao_nao_grava_nada_nem_em_dados_nem_em_temp_nem_no_pacote()
    {
        await CriarBomAsync();
        var raizAntes = RestauracaoDeTeste.Arvore(_ambiente.Raiz);

        for (var i = 0; i < 3; i++)
        {
            Assert.True((await InspecionarAsync(_bom)).Sucesso);
        }

        RestauracaoDeTeste.AssertIgual(raizAntes, RestauracaoDeTeste.Arvore(_ambiente.Raiz), "a raiz do aplicativo");
    }

    [Fact]
    public async Task Cancelamento_lanca_e_nada_e_gravado()
    {
        await CriarBomAsync();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RestauracaoDeTeste.Inspetor(_ambiente).ExecutarAsync(_bom, cts.Token));

        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
    }

    // ---------------------------------------------------------------- recusas tipadas

    [Fact]
    public async Task Arquivo_inexistente_ou_caminho_relativo_e_inacessivel()
    {
        await AssertRecusadoAsync(Destino("nao-existe.alexandria-backup"), CodigosDeErro.Restauracao.ArquivoInacessivel, "nao foi encontrado");
        await AssertRecusadoAsync("backup.alexandria-backup", CodigosDeErro.Restauracao.ArquivoInacessivel);
        await AssertRecusadoAsync("", CodigosDeErro.Restauracao.ArquivoInacessivel);
    }

    [Fact]
    public async Task Arquivo_vazio_tem_codigo_proprio()
    {
        var vazio = Destino("vazio.alexandria-backup");
        File.WriteAllBytes(vazio, []);

        await AssertRecusadoAsync(vazio, CodigosDeErro.Restauracao.ArquivoVazio);
    }

    [Fact]
    public async Task Arquivo_que_nao_e_zip_ou_esta_truncado_nao_e_backup()
    {
        await CriarBomAsync();
        var texto = Destino("texto.alexandria-backup");
        File.WriteAllText(texto, "isto e uma carta, nao um backup");
        var pdf = Destino("livro.alexandria-backup");
        File.WriteAllBytes(pdf, AmbienteDeBackup.BytesDePdf(50_000, 3));
        var truncado = Destino("truncado.alexandria-backup");
        File.WriteAllBytes(truncado, File.ReadAllBytes(_bom).AsSpan(0, (int)(new FileInfo(_bom).Length / 2)).ToArray());
        var banco = Destino("so-o-banco.alexandria-backup");
        File.Copy(_ambiente.Pastas.ArquivoDoBanco, banco);

        await AssertRecusadoAsync(texto, CodigosDeErro.Restauracao.NaoEBackup);
        await AssertRecusadoAsync(pdf, CodigosDeErro.Restauracao.NaoEBackup);
        await AssertRecusadoAsync(truncado, CodigosDeErro.Restauracao.NaoEBackup);
        await AssertRecusadoAsync(banco, CodigosDeErro.Restauracao.NaoEBackup);
    }

    [Fact]
    public async Task Zip_qualquer_sem_manifesto_e_manifesto_invalido()
    {
        await CriarBomAsync();
        var semManifesto = RestauracaoDeTeste.Reescrever(_bom, Destino("sem.alexandria-backup"), entradas: e => [.. e.Where(x => x.Nome != "manifesto.json")]);
        var naoJson = RestauracaoDeTeste.Reescrever(
            _bom, Destino("lixo.alexandria-backup"), entradas: e => [.. e.Select(x => x.Nome == "manifesto.json" ? x with { Conteudo = "nao e json"u8.ToArray() } : x)]);
        var semCampo = RestauracaoDeTeste.Reescrever(_bom, Destino("campo.alexandria-backup"), manifesto: j => ((JsonObject)j).Remove("contagens"));
        var semVersao = RestauracaoDeTeste.Reescrever(_bom, Destino("versao.alexandria-backup"), manifesto: j => j["versaoEsquema"] = 0);
        var dataRuim = RestauracaoDeTeste.Reescrever(_bom, Destino("data.alexandria-backup"), manifesto: j => j["criadoEm"] = "ontem");
        var negativa = RestauracaoDeTeste.Reescrever(_bom, Destino("neg.alexandria-backup"), manifesto: j => j["contagens"]!["livros"] = -1);

        await AssertRecusadoAsync(semManifesto, CodigosDeErro.Restauracao.ManifestoInvalido, "manifesto.json nao esta");
        await AssertRecusadoAsync(naoJson, CodigosDeErro.Restauracao.ManifestoInvalido);
        await AssertRecusadoAsync(semCampo, CodigosDeErro.Restauracao.ManifestoInvalido, "contagens");
        await AssertRecusadoAsync(semVersao, CodigosDeErro.Restauracao.ManifestoInvalido, "versaoEsquema");
        await AssertRecusadoAsync(dataRuim, CodigosDeErro.Restauracao.ManifestoInvalido, "criadoEm");
        await AssertRecusadoAsync(negativa, CodigosDeErro.Restauracao.ManifestoInvalido, "contagens");
    }

    [Fact]
    public async Task Manifesto_com_byte_alterado_e_recusado_pelo_CRC()
    {
        await CriarBomAsync();
        var copia = Destino("crc.alexandria-backup");
        File.Copy(_bom, copia);
        var (inicio, tam) = ZipDeTeste.LocalizarDados(copia, "manifesto.json");
        ZipDeTeste.AlterarByte(copia, inicio + tam / 2);

        await AssertRecusadoAsync(copia, CodigosDeErro.Restauracao.ManifestoInvalido);
    }

    [Fact]
    public async Task Formato_desconhecido_tem_codigo_proprio()
    {
        await CriarBomAsync();

        await AssertRecusadoAsync(RestauracaoDeTeste.Reescrever(_bom, Destino("f2.alexandria-backup"), manifesto: j => j["formato"] = 2), CodigosDeErro.Restauracao.FormatoDesconhecido, "formato 2");
        await AssertRecusadoAsync(RestauracaoDeTeste.Reescrever(_bom, Destino("f0.alexandria-backup"), manifesto: j => j["formato"] = 0), CodigosDeErro.Restauracao.FormatoDesconhecido);
    }

    [Fact]
    public async Task Esquema_mais_novo_que_o_do_aplicativo_e_recusado_com_a_mensagem_certa()
    {
        await CriarBomAsync();
        var novo = RestauracaoDeTeste.Reescrever(_bom, Destino("novo.alexandria-backup"), manifesto: j => j["versaoEsquema"] = RestauracaoDeTeste.Versao + 1);

        await AssertRecusadoAsync(novo, CodigosDeErro.Restauracao.BackupMaisNovo, $"esquema {RestauracaoDeTeste.Versao + 1}");
        var r = await InspecionarAsync(novo);
        Assert.Contains("versao mais nova do ALEXANDRIA", r.Erro.Mensagem, StringComparison.Ordinal);
        // Com o aplicativo conhecendo o esquema seguinte, o mesmo arquivo passa.
        Assert.True((await InspecionarAsync(novo, versaoDoApp: RestauracaoDeTeste.Versao + 1)).Sucesso);
    }

    [Fact]
    public async Task Nome_de_entrada_hostil_e_pacote_hostil_e_o_nome_nunca_e_repetido()
    {
        await CriarBomAsync();
        var hostil = RestauracaoDeTeste.Reescrever(
            _bom, Destino("hostil.alexandria-backup"),
            entradas: e => [.. e, new ZipDeTeste.EntradaLida("../../fora-da-pasta.pdf", "x"u8.ToArray(), CompressionLevel.NoCompression)]);

        await AssertRecusadoAsync(hostil, CodigosDeErro.Restauracao.PacoteHostil, "inseguro");
        var r = await InspecionarAsync(hostil);
        Assert.DoesNotContain("fora-da-pasta", r.Erro.Mensagem, StringComparison.Ordinal);
        Assert.DoesNotContain("..", r.Erro.Mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ZIP_bomb_declarada_e_pacote_hostil_sem_ler_dados()
    {
        await CriarBomAsync();
        var copia = Destino("bomba.alexandria-backup");
        File.Copy(_bom, copia);
        ZipDeTeste.AlterarCampoDoDiretorioCentral(copia, "alexandria.db", 24, 0xFFFFFFF0);

        await AssertRecusadoAsync(copia, CodigosDeErro.Restauracao.PacoteHostil, "ZIP-bomb");
        var limite = await InspecionarAsync(_bom, new OpcoesDoBackup { LimiteDoTotalDescomprimidoEmBytes = 10_000 });
        Assert.Equal(CodigosDeErro.Restauracao.PacoteHostil, limite.Erro.Codigo);
        var entradas = await InspecionarAsync(_bom, new OpcoesDoBackup { LimiteDeEntradas = 2 });
        Assert.Equal(CodigosDeErro.Restauracao.PacoteHostil, entradas.Erro.Codigo);
    }

    [Fact]
    public async Task Entradas_a_mais_ou_a_menos_que_o_manifesto_e_pacote_corrompido()
    {
        await CriarBomAsync();
        var aMenos = RestauracaoDeTeste.Reescrever(_bom, Destino("menos.alexandria-backup"), entradas: e => [.. e.Where(x => x.Nome != RestauracaoDeTeste.PrimeiroPdf(_bom))]);
        var aMais = RestauracaoDeTeste.Reescrever(
            _bom, Destino("mais.alexandria-backup"),
            entradas: e => [.. e, new ZipDeTeste.EntradaLida($"livros/{RestauracaoDeTeste.UmGuid()}/extra.pdf", "x"u8.ToArray(), CompressionLevel.NoCompression)]);

        await AssertRecusadoAsync(aMenos, CodigosDeErro.Restauracao.PacoteCorrompido, "ausente do pacote");
        await AssertRecusadoAsync(aMais, CodigosDeErro.Restauracao.PacoteCorrompido, "manifesto nao a lista");
    }

    [Fact]
    public async Task Tamanho_do_manifesto_diferente_do_declarado_no_ZIP_e_recusado_sem_ler_dados()
    {
        await CriarBomAsync();
        var copia = Destino("tamanho.alexandria-backup");
        File.Copy(_bom, copia);
        ZipDeTeste.AlterarCampoDoDiretorioCentral(copia, RestauracaoDeTeste.PrimeiroPdf(_bom), 24, 100);

        await AssertRecusadoAsync(copia, CodigosDeErro.Restauracao.PacoteCorrompido, "difere do manifesto");
    }
}

/// <summary>Banco que delega no real, mas cuja contagem do banco em uso falha (o arquivo de backup nao depende disso).</summary>
internal sealed class BancoQueNaoConta : IBancoDeDados
{
    private readonly IBancoDeDados _real;

    public BancoQueNaoConta(IBancoDeDados real) => _real = real;

    public Task CriarSnapshotAsync(string arquivoDestino, CancellationToken ct) => _real.CriarSnapshotAsync(arquivoDestino, ct);

    public Task<ResultadoDeIntegridade> VerificarIntegridadeAsync(string arquivoBanco, CancellationToken ct) => _real.VerificarIntegridadeAsync(arquivoBanco, ct);

    public Task<InventarioDoBanco> LerInventarioAsync(string arquivoBanco, CancellationToken ct) => _real.LerInventarioAsync(arquivoBanco, ct);

    public Task<ContagensDoBackup> ContarEmUsoAsync(CancellationToken ct) => throw new FalhaDePersistenciaException("banco indisponivel (teste)");
}
