using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Tests.Catalogo;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// Criterio do plano (E6-2): "Byte alterado recusado". Cada teste parte de um backup bom, adultera UMA coisa no arquivo final ja pronto
/// (ou forja um ZIP) e exige que o verificador recuse, sem escrever fora do temp do app e deixando o temp limpo.
/// </summary>
public sealed class VerificadorDeBackupTests : IDisposable
{
    private readonly AmbienteDeBackup _ambiente = new();
    private readonly string _trabalho;
    private string _bom = "";

    public VerificadorDeBackupTests()
    {
        _trabalho = Path.Combine(_ambiente.Raiz, "adulterados");
        Directory.CreateDirectory(_trabalho);
    }

    public void Dispose() => _ambiente.Dispose();

    private VerificadorDeBackup Verificador(OpcoesDoBackup? o = null) => new(_ambiente.Pastas, _ambiente.Banco, o ?? new OpcoesDoBackup());

    private async Task<string> CriarBomAsync()
    {
        for (var i = 0; i < 2; i++)
        {
            var livro = await _ambiente.SemearLivroAsync($"Livro {i}", tamanho: 60_000, semente: i + 1);
            _ambiente.Biblioteca.SemearDependentes(livro);
        }

        var r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Assert.True(r.Sucesso);
        _bom = r.Valor.CaminhoDoArquivo;
        return _bom;
    }

    private string Copia(string nome = "x.alexandria-backup")
    {
        var destino = Path.Combine(_trabalho, nome);
        File.Copy(_bom, destino, overwrite: true);
        return destino;
    }

    private async Task<RelatorioDeVerificacao> VerificarAsync(string arquivo, VerificadorDeBackup? v = null)
    {
        var r = await (v ?? Verificador()).ExecutarAsync(arquivo, null, CancellationToken.None);
        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        return r.Valor;
    }

    private async Task AssertRecusadoAsync(string arquivo, string trecho)
    {
        var rel = await VerificarAsync(arquivo);
        Assert.False(rel.Integro, "o pacote adulterado foi aceito");
        Assert.Contains(rel.Problemas, p => p.ToString().Contains(trecho, StringComparison.OrdinalIgnoreCase));
        Assert.All(rel.Problemas, p => Assert.DoesNotContain(_ambiente.Raiz, p.ToString()));
    }

    [Fact]
    public async Task Pacote_bom_e_integro_e_sem_alterar_nada()
    {
        await CriarBomAsync();
        var antes = AmbienteDeBackup.Sha256DoArquivo(_bom);

        var rel = await VerificarAsync(_bom);

        Assert.True(rel.Integro);
        Assert.Equal(4, rel.Entradas);
        Assert.True(rel.BytesVerificados > 120_000);
        Assert.Equal(antes, AmbienteDeBackup.Sha256DoArquivo(_bom));
    }

    [Fact]
    public async Task Byte_alterado_no_PDF_e_recusado()
    {
        await CriarBomAsync();
        var copia = Copia();
        var nome = ZipDeTeste.Ler(copia).First(e => e.Nome.EndsWith(".pdf", StringComparison.Ordinal)).Nome;
        var (inicio, _) = ZipDeTeste.LocalizarDados(copia, nome);
        ZipDeTeste.AlterarByte(copia, inicio + 5_000);

        await AssertRecusadoAsync(copia, "SHA-256");
    }

    [Fact]
    public async Task Byte_alterado_no_banco_e_recusado()
    {
        await CriarBomAsync();
        var copia = Copia();
        var (inicio, tam) = ZipDeTeste.LocalizarDados(copia, "alexandria.db");
        ZipDeTeste.AlterarByte(copia, inicio + tam / 2);

        var rel = await VerificarAsync(copia);

        Assert.False(rel.Integro);
        Assert.Contains(rel.Problemas, p => p.Entrada == "alexandria.db");
    }

    [Fact]
    public async Task Byte_alterado_no_manifesto_e_recusado()
    {
        await CriarBomAsync();
        var copia = Copia();
        var (inicio, tam) = ZipDeTeste.LocalizarDados(copia, "manifesto.json");
        ZipDeTeste.AlterarByte(copia, inicio + tam / 2);

        var rel = await VerificarAsync(copia);

        Assert.False(rel.Integro);
        Assert.Contains(rel.Problemas, p => p.Entrada == "manifesto.json");
    }

    [Fact]
    public async Task Todo_byte_do_arquivo_alterado_um_a_um_em_amostra_e_recusado()
    {
        await CriarBomAsync();
        var tamanho = new FileInfo(_bom).Length;
        var aleatorio = new Random(11);
        var aceitos = new List<long>();
        for (var i = 0; i < 40; i++)
        {
            var posicao = aleatorio.NextInt64(tamanho);
            var copia = Copia($"b{i}.alexandria-backup");
            ZipDeTeste.AlterarByte(copia, posicao);
            var rel = await VerificarAsync(copia);
            if (rel.Integro)
            {
                aceitos.Add(posicao);
            }

            File.Delete(copia);
        }

        // Bytes que o ZIP nao usa (data/hora, atributos, versao) nao carregam conteudo; os dados sim. Nenhum byte DE DADOS pode passar.
        var dados = ZipDeTeste.Ler(_bom).Select(e => ZipDeTeste.LocalizarDados(_bom, e.Nome)).ToList();
        Assert.DoesNotContain(aceitos, p => dados.Any(d => p >= d.Inicio && p < d.Inicio + d.Compactado));
    }

    [Fact]
    public async Task Entrada_removida_e_recusada()
    {
        await CriarBomAsync();
        var copia = Path.Combine(_trabalho, "removida.alexandria-backup");
        var entradas = ZipDeTeste.Ler(_bom);
        ZipDeTeste.Escrever(copia, entradas.Where(e => !e.Nome.EndsWith(".pdf", StringComparison.Ordinal)).Concat(entradas.Where(e => e.Nome.EndsWith(".pdf", StringComparison.Ordinal)).Skip(1)));

        await AssertRecusadoAsync(copia, "ausente do pacote");
    }

    [Fact]
    public async Task Entrada_extra_e_recusada()
    {
        await CriarBomAsync();
        var copia = Path.Combine(_trabalho, "extra.alexandria-backup");
        ZipDeTeste.Escrever(copia, ZipDeTeste.Ler(_bom).Append(new ZipDeTeste.EntradaLida("livros/zz/extra.pdf", [1, 2, 3], CompressionLevel.NoCompression)));

        await AssertRecusadoAsync(copia, "o manifesto nao a lista");
    }

    [Fact]
    public async Task Entrada_duplicada_e_recusada()
    {
        await CriarBomAsync();
        var copia = Path.Combine(_trabalho, "dup.alexandria-backup");
        var entradas = ZipDeTeste.Ler(_bom);
        ZipDeTeste.Escrever(copia, entradas.Append(entradas.First(e => e.Nome.EndsWith(".pdf", StringComparison.Ordinal))));

        await AssertRecusadoAsync(copia, "duplicada");
    }

    [Fact]
    public async Task Manifesto_duplicado_e_recusado()
    {
        await CriarBomAsync();
        var copia = Path.Combine(_trabalho, "mdup.alexandria-backup");
        var entradas = ZipDeTeste.Ler(_bom);
        ZipDeTeste.Escrever(copia, entradas.Append(entradas.First(e => e.Nome == "manifesto.json")));

        await AssertRecusadoAsync(copia, "duplicada");
    }

    [Fact]
    public async Task Pacote_sem_manifesto_e_recusado()
    {
        await CriarBomAsync();
        var copia = Path.Combine(_trabalho, "semm.alexandria-backup");
        ZipDeTeste.Escrever(copia, ZipDeTeste.Ler(_bom).Where(e => e.Nome != "manifesto.json"));

        await AssertRecusadoAsync(copia, "manifesto.json nao esta");
    }

    private string ComManifestoAlterado(Action<JsonNode> alterar, string nome)
    {
        var copia = Path.Combine(_trabalho, nome);
        var entradas = ZipDeTeste.Ler(_bom);
        var m = entradas.First(e => e.Nome == "manifesto.json");
        var json = JsonNode.Parse(m.Conteudo)!;
        alterar(json);
        ZipDeTeste.Escrever(copia, entradas.Select(e => e == m ? m with { Conteudo = Encoding.UTF8.GetBytes(json.ToJsonString()) } : e));
        return copia;
    }

    [Fact]
    public async Task Manifesto_de_outro_formato_e_recusado()
    {
        await CriarBomAsync();

        await AssertRecusadoAsync(ComManifestoAlterado(j => j["formato"] = 2, "f2.alexandria-backup"), "formato 2");
        await AssertRecusadoAsync(ComManifestoAlterado(j => j["formato"] = 0, "f0.alexandria-backup"), "formato 0");
    }

    [Fact]
    public async Task Manifesto_com_hash_ou_tamanho_trocado_e_recusado()
    {
        await CriarBomAsync();

        await AssertRecusadoAsync(ComManifestoAlterado(j => j["arquivos"]![1]!["sha256"] = new string('a', 64), "h.alexandria-backup"), "SHA-256");
        await AssertRecusadoAsync(ComManifestoAlterado(j => j["arquivos"]![1]!["tamanho"] = 7, "t.alexandria-backup"), "difere do manifesto");
    }

    [Fact]
    public async Task Manifesto_incompleto_ou_com_contagens_falsas_e_recusado()
    {
        await CriarBomAsync();

        await AssertRecusadoAsync(ComManifestoAlterado(j => ((JsonObject)j).Remove("arquivos"), "sa.alexandria-backup"), "arquivos");
        await AssertRecusadoAsync(ComManifestoAlterado(j => j["contagens"]!["livros"] = 99, "c.alexandria-backup"), "contagens");
        await AssertRecusadoAsync(ComManifestoAlterado(j => j["versaoEsquema"] = 1000, "v.alexandria-backup"), "user_version");
    }

    [Fact]
    public async Task Manifesto_que_nao_e_JSON_e_recusado()
    {
        await CriarBomAsync();
        var copia = Path.Combine(_trabalho, "lixo.alexandria-backup");
        var entradas = ZipDeTeste.Ler(_bom);
        ZipDeTeste.Escrever(copia, entradas.Select(e => e.Nome == "manifesto.json" ? e with { Conteudo = "isto nao e json"u8.ToArray() } : e));

        await AssertRecusadoAsync(copia, "manifesto");
    }

    [Fact]
    public async Task Manifesto_listando_caminho_hostil_e_recusado()
    {
        await CriarBomAsync();

        await AssertRecusadoAsync(ComManifestoAlterado(j => j["arquivos"]![1]!["caminho"] = "../../fora.pdf", "mh.alexandria-backup"), "inseguro");
    }

    [Fact]
    public async Task Zip_truncado_e_recusado_em_varios_cortes()
    {
        await CriarBomAsync();
        var tamanho = new FileInfo(_bom).Length;
        foreach (var novoTamanho in new[] { tamanho - 1, tamanho - 22, tamanho - 100, tamanho / 2, 30L })
        {
            var copia = Copia($"cortado{novoTamanho}.alexandria-backup");
            using (var f = new FileStream(copia, FileMode.Open, FileAccess.Write))
            {
                f.SetLength(novoTamanho);
            }

            var rel = await VerificarAsync(copia);
            Assert.False(rel.Integro, $"tamanho {novoTamanho}");
        }
    }

    [Fact]
    public async Task Diretorio_central_corrompido_e_recusado()
    {
        await CriarBomAsync();
        var copia = Copia();
        var bytes = File.ReadAllBytes(copia);
        var eocd = bytes.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x05, 0x06 });
        var inicioCd = BitConverter.ToUInt32(bytes, eocd + 16);
        bytes[inicioCd] ^= 0xFF; // assinatura da primeira entrada do diretorio central
        File.WriteAllBytes(copia, bytes);

        var rel = await VerificarAsync(copia);

        Assert.False(rel.Integro);
    }

    [Fact]
    public async Task Fim_do_diretorio_central_com_deslocamento_absurdo_e_recusado()
    {
        await CriarBomAsync();
        var copia = Copia();
        var bytes = File.ReadAllBytes(copia);
        var eocd = bytes.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x05, 0x06 });
        BitConverter.GetBytes(0x7FFFFFF0u).CopyTo(bytes, eocd + 16);
        File.WriteAllBytes(copia, bytes);

        Assert.False((await VerificarAsync(copia)).Integro);
    }

    [Fact]
    public async Task Arquivo_vazio_e_arquivo_que_nao_e_zip_sao_recusados()
    {
        var vazio = Path.Combine(_trabalho, "vazio.alexandria-backup");
        File.WriteAllBytes(vazio, []);
        var texto = Path.Combine(_trabalho, "texto.alexandria-backup");
        File.WriteAllText(texto, new string('x', 5000));
        var pequeno = Path.Combine(_trabalho, "pequeno.alexandria-backup");
        File.WriteAllBytes(pequeno, [0x50, 0x4B]);

        await AssertRecusadoAsync(vazio, "vazio");
        await AssertRecusadoAsync(texto, "ZIP");
        await AssertRecusadoAsync(pequeno, "ZIP");
    }

    [Fact]
    public async Task Arquivo_inexistente_e_falha_tipada_sem_caminho()
    {
        var r = await Verificador().ExecutarAsync(Path.Combine(_trabalho, "nao-existe.alexandria-backup"), null, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Backup.VerificacaoFalhou, r.Erro.Codigo);
        Assert.DoesNotContain(_ambiente.Raiz, r.Erro.Mensagem);
    }

    [Theory]
    [InlineData("../../fora.pdf")]
    [InlineData("livros/../../fora.pdf")]
    [InlineData("livros\\..\\..\\fora.pdf")]
    [InlineData("C:/Windows/fora.pdf")]
    [InlineData("/etc/fora.pdf")]
    [InlineData("livros/a/CON.pdf")]
    [InlineData("livros/a/b.pdf:fluxo")]
    public async Task Nome_de_entrada_hostil_e_recusado_e_nada_e_gravado_fora_do_temp(string hostil)
    {
        await CriarBomAsync();
        var copia = Path.Combine(_trabalho, "hostil.alexandria-backup");
        ZipDeTeste.Escrever(copia, ZipDeTeste.Ler(_bom).Append(new ZipDeTeste.EntradaLida(hostil, "x"u8.ToArray(), CompressionLevel.NoCompression)));
        var arvoreAntes = Directory.GetFileSystemEntries(_ambiente.Raiz, "*", SearchOption.AllDirectories).Length;

        var rel = await VerificarAsync(copia);

        Assert.False(rel.Integro);
        Assert.Contains(rel.Problemas, p => p.Descricao.Contains("inseguro"));
        Assert.DoesNotContain(rel.Problemas, p => p.Entrada is not null && p.Entrada.Contains("..", StringComparison.Ordinal)); // o nome hostil nunca e repetido
        Assert.Equal(arvoreAntes, Directory.GetFileSystemEntries(_ambiente.Raiz, "*", SearchOption.AllDirectories).Length);
        Assert.False(File.Exists(Path.Combine(_ambiente.Raiz, "fora.pdf")));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(_ambiente.Raiz)!, "fora.pdf")));
    }

    [Fact]
    public async Task ZIP_bomb_com_tamanho_declarado_gigante_e_recusada_sem_ler_nada()
    {
        await CriarBomAsync();
        var copia = Copia();
        // Declara ~4 GB para o banco, que tem poucos KB: razao de compressao impossivel.
        ZipDeTeste.AlterarCampoDoDiretorioCentral(copia, "alexandria.db", 24, 0xFFFFFFF0);

        await AssertRecusadoAsync(copia, "ZIP-bomb");
    }

    [Fact]
    public async Task Limite_do_total_descomprimido_e_aplicado()
    {
        await CriarBomAsync();

        var rel = await VerificarAsync(_bom, Verificador(new OpcoesDoBackup { LimiteDoTotalDescomprimidoEmBytes = 10_000 }));

        Assert.False(rel.Integro);
        Assert.Contains(rel.Problemas, p => p.Descricao.Contains("ZIP-bomb"));
    }

    [Fact]
    public async Task ZIP_bomb_real_com_manifesto_pequeno_nao_e_lida_alem_do_tamanho_do_manifesto()
    {
        await CriarBomAsync();
        // 300 MB de zeros em deflate (~300 KB); o manifesto diz que o banco tem so alguns bytes e o ZIP declara o tamanho real.
        const uint TamanhoReal = 300 * 1024 * 1024;
        byte[] comprimido;
        using (var memoria = new MemoryStream())
        {
            using (var d = new DeflateStream(memoria, CompressionLevel.Optimal, leaveOpen: true))
            {
                var bloco = new byte[1 << 20]; // em blocos: nao aloca 300 MB no processo de testes
                for (var i = 0; i < TamanhoReal / bloco.Length; i++)
                {
                    d.Write(bloco);
                }
            }

            comprimido = memoria.ToArray();
        }

        var entradas = ZipDeTeste.Ler(_bom);
        var manifesto = entradas.First(e => e.Nome == "manifesto.json");
        var json = JsonNode.Parse(manifesto.Conteudo)!;
        foreach (var a in json["arquivos"]!.AsArray())
        {
            if (a!["caminho"]!.GetValue<string>() == "alexandria.db")
            {
                a["tamanho"] = 100;
            }
        }

        var bytesManifesto = Encoding.UTF8.GetBytes(json.ToJsonString());
        var forjado = ZipDeTeste.Forjar(
            ("alexandria.db", comprimido, 8, (uint)comprimido.Length, TamanhoReal),
            ("manifesto.json", bytesManifesto, 0, (uint)bytesManifesto.Length, (uint)bytesManifesto.Length));
        // 300 MB / ~300 KB tem razao ~1000: abaixo do teto; o que protege e a leitura limitada ao manifesto + declarado != manifesto.
        var arquivo = Path.Combine(_trabalho, "bomba.alexandria-backup");
        File.WriteAllBytes(arquivo, forjado);

        var cronometro = System.Diagnostics.Stopwatch.StartNew();
        var rel = await VerificarAsync(arquivo);
        cronometro.Stop();

        Assert.False(rel.Integro);
        Assert.True(rel.BytesVerificados < 10 * 1024 * 1024, $"leu {rel.BytesVerificados} bytes");
        Assert.True(cronometro.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Tamanho_declarado_no_ZIP_menor_ou_maior_que_o_real_e_recusado()
    {
        await CriarBomAsync();
        var nome = ZipDeTeste.Ler(_bom).First(e => e.Nome.EndsWith(".pdf", StringComparison.Ordinal)).Nome;
        var maior = Copia("maior.alexandria-backup");
        ZipDeTeste.AlterarCampoDoDiretorioCentral(maior, nome, 24, 70_000);
        var menor = Copia("menor.alexandria-backup");
        ZipDeTeste.AlterarCampoDoDiretorioCentral(menor, nome, 24, 100);

        Assert.False((await VerificarAsync(maior)).Integro);
        Assert.False((await VerificarAsync(menor)).Integro);
    }

    [Fact]
    public async Task ZIP64_inconsistente_e_recusado()
    {
        await CriarBomAsync();
        var copia = Copia();
        // Sentinela ZIP64 (0xFFFFFFFF) sem o campo extra de ZIP64.
        ZipDeTeste.AlterarCampoDoDiretorioCentral(copia, "alexandria.db", 24, 0xFFFFFFFF);

        Assert.False((await VerificarAsync(copia)).Integro);
    }

    [Fact]
    public async Task Cancelar_a_verificacao_lanca_e_deixa_o_temp_limpo()
    {
        await CriarBomAsync();
        using var cts = new CancellationTokenSource();
        var progresso = new ProgressoSincrono<ProgressoBackup>(p =>
        {
            if (p.Atual >= 2)
            {
                cts.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Verificador().ExecutarAsync(_bom, progresso, cts.Token));

        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
    }

    [Fact]
    public async Task Disco_cheio_ao_extrair_o_banco_e_sem_espaco_e_temp_limpo()
    {
        await CriarBomAsync();
        var opcoes = new OpcoesDoBackup
        {
            CriarArquivoDaExtracao = c => new FluxoQueEncheODisco(new FileStream(c, FileMode.CreateNew, FileAccess.Write, FileShare.None), limite: 1000),
        };

        var r = await Verificador(opcoes).ExecutarAsync(_bom, null, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Backup.SemEspaco, r.Erro.Codigo);
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
    }

    [Fact]
    public async Task Pouco_espaco_no_temp_falha_antes_de_extrair()
    {
        await CriarBomAsync();
        var opcoes = new OpcoesDoBackup { ConsultarVolume = _ => new VolumeDoDestino(1000, "NTFS") };

        var r = await Verificador(opcoes).ExecutarAsync(_bom, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Backup.SemEspaco, r.Erro.Codigo);
    }

    [Fact]
    public async Task Pasta_temp_indisponivel_e_falha_tipada()
    {
        await CriarBomAsync();
        Directory.Delete(_ambiente.Pastas.Temporaria, recursive: true);
        File.WriteAllText(_ambiente.Pastas.Temporaria, "no lugar da pasta");
        try
        {
            var r = await Verificador().ExecutarAsync(_bom, null, CancellationToken.None);

            Assert.True(r.Falhou);
            Assert.Equal(CodigosDeErro.Backup.VerificacaoFalhou, r.Erro.Codigo);
            Assert.DoesNotContain(_ambiente.Raiz, r.Erro.Mensagem);
        }
        finally
        {
            File.Delete(_ambiente.Pastas.Temporaria);
            Directory.CreateDirectory(_ambiente.Pastas.Temporaria);
        }
    }

    [Fact]
    public async Task Banco_do_pacote_com_corrupcao_interna_e_recusado_pela_integridade()
    {
        await CriarBomAsync();
        // Pacote forjado de forma CONSISTENTE (hashes e tamanhos certos) em torno de um banco que nao e do ALEXANDRIA.
        var alheio = Path.Combine(_trabalho, "alheio.db");
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={alheio};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE x (a); INSERT INTO x VALUES (1)";
            cmd.ExecuteNonQuery();
        }

        var banco = File.ReadAllBytes(alheio);
        var entradas = ZipDeTeste.Ler(_bom);
        var m = entradas.First(e => e.Nome == "manifesto.json");
        var json = JsonNode.Parse(m.Conteudo)!;
        var item = json["arquivos"]!.AsArray().First(a => a!["caminho"]!.GetValue<string>() == "alexandria.db")!;
        item["tamanho"] = banco.Length;
        item["sha256"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(banco));
        var copia = Path.Combine(_trabalho, "banco-alheio.alexandria-backup");
        ZipDeTeste.Escrever(copia, entradas.Select(e => e.Nome switch
        {
            "alexandria.db" => e with { Conteudo = banco },
            "manifesto.json" => e with { Conteudo = Encoding.UTF8.GetBytes(json.ToJsonString()) },
            _ => e,
        }));

        await AssertRecusadoAsync(copia, "application_id");
    }
}
