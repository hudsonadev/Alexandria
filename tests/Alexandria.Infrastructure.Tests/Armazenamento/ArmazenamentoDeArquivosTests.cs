using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Tests.Fixtures;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

[SupportedOSPlatform("windows")]
public sealed class ArmazenamentoDeArquivosTests : IDisposable
{
    private readonly AmbienteDeArmazenamento _ambiente = new();

    private ArmazenamentoDeArquivos Armazenamento => _ambiente.Armazenamento;

    public void Dispose() => _ambiente.Dispose();

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static byte[] BytesAleatorios(int tamanho)
    {
        var bytes = new byte[tamanho];
        new Random(1234).NextBytes(bytes);
        return bytes;
    }

    // ---------- copia para o staging e hash numa passada ----------

    [Fact]
    public async Task Copia_para_o_staging_com_hash_igual_ao_sha256_independente()
    {
        var pdf = PdfsSinteticos.Obter("texto-simples.pdf").Bytes;

        var resultado = await _ambiente.CopiarAsync("a.pdf", pdf);

        Assert.True(resultado.Sucesso);
        Assert.Equal(Sha256(pdf), resultado.Valor.Hash.Hex);
        Assert.Equal(pdf.Length, resultado.Valor.TamanhoBytes);
        var staging = Assert.Single(_ambiente.ArquivosDeStaging());
        Assert.Equal(pdf, File.ReadAllBytes(staging));
        Assert.EndsWith(".part", staging);
    }

    [Fact]
    public async Task Arquivo_de_varios_blocos_confere_hash_conteudo_e_progresso_monotonico()
    {
        var bytes = BytesAleatorios((3 * 1024 * 1024) + 7);
        var origem = _ambiente.CriarOrigem("grande.pdf", bytes);
        var relatos = new List<long>();

        var resultado = await Armazenamento.CopiarParaStagingAsync(origem, new ProgressoSincrono(relatos.Add), CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(Sha256(bytes), resultado.Valor.Hash.Hex);
        Assert.Equal(bytes, File.ReadAllBytes(Assert.Single(_ambiente.ArquivosDeStaging())));
        Assert.True(relatos.Count > 1);
        Assert.Equal(relatos.Order().ToList(), relatos);
        Assert.Equal(bytes.Length, relatos[^1]);
    }

    [Fact]
    public async Task Arquivo_vazio_copia_com_hash_do_vazio()
    {
        var resultado = await _ambiente.CopiarAsync("vazio.pdf", []);

        Assert.True(resultado.Sucesso);
        Assert.Equal(Sha256([]), resultado.Valor.Hash.Hex);
        Assert.Equal(0, resultado.Valor.TamanhoBytes);
    }

    [Fact]
    public async Task Staging_nunca_fica_dentro_de_dados_livros()
    {
        await _ambiente.CopiarAsync("a.pdf", PdfsSinteticos.Obter("texto-simples.pdf").Bytes);

        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Livros));
        Assert.StartsWith(_ambiente.Pastas.Temporaria, Assert.Single(_ambiente.ArquivosDeStaging()));
    }

    [Fact]
    public async Task Origem_nao_e_alterada_pela_copia()
    {
        var bytes = BytesAleatorios(200_000);
        var origem = _ambiente.CriarOrigem("a.pdf", bytes);
        var antes = File.GetLastWriteTimeUtc(origem);

        await Armazenamento.CopiarParaStagingAsync(origem, null, CancellationToken.None);

        Assert.Equal(bytes, File.ReadAllBytes(origem));
        Assert.Equal(antes, File.GetLastWriteTimeUtc(origem));
    }

    // ---------- origens invalidas, erros tipados ----------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a.pdf")]
    [InlineData(@"..\a.pdf")]
    [InlineData(@"\a.pdf")]
    [InlineData("C:a.pdf")]
    [InlineData(@"\\servidor\compartilhamento\a.pdf")]
    [InlineData("//servidor/compartilhamento/a.pdf")]
    [InlineData(@"\\?\C:\a.pdf")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"\\.\CON")]
    [InlineData(@"C:\CON")]
    [InlineData(@"C:\pasta\NUL.pdf")]
    [InlineData(@"C:\pasta\COM1")]
    [InlineData(@"C:\pasta\a.pdf:segredo")]
    [InlineData(@"C:\pasta\a*.pdf")]
    [InlineData(@"C:\pasta\a?.pdf")]
    [InlineData("C:\\pasta\\a\0.pdf")]
    public async Task Origem_invalida_e_recusada_sem_tocar_o_disco(string origem)
    {
        var resultado = await Armazenamento.CopiarParaStagingAsync(origem, null, CancellationToken.None);

        Assert.True(resultado.Falhou);
        Assert.Equal(CodigosDeErro.Armazenamento.OrigemInvalida, resultado.Erro.Codigo);
        AmbienteDeArmazenamento.AssertSemCaminho(resultado.Erro, _ambiente.Raiz);
        Assert.Empty(_ambiente.ArquivosDeStaging());
    }

    [Fact]
    public async Task Origem_que_e_uma_pasta_e_invalida()
    {
        var resultado = await Armazenamento.CopiarParaStagingAsync(_ambiente.Origens, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.OrigemInvalida, resultado.Erro.Codigo);
    }

    [Fact]
    public async Task Origem_inexistente_tem_codigo_proprio_e_mensagem_sem_caminho()
    {
        var resultado = await Armazenamento.CopiarParaStagingAsync(Path.Combine(_ambiente.Origens, "nao-existe-xyz.pdf"), null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.OrigemInexistente, resultado.Erro.Codigo);
        AmbienteDeArmazenamento.AssertSemCaminho(resultado.Erro, _ambiente.Raiz, "nao-existe-xyz");
        Assert.Empty(_ambiente.ArquivosDeStaging());
    }

    [Fact]
    public async Task Origem_em_uso_por_outro_processo_tem_codigo_proprio()
    {
        var origem = _ambiente.CriarOrigem("em-uso.pdf", BytesAleatorios(1000));
        using var trava = new FileStream(origem, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var resultado = await Armazenamento.CopiarParaStagingAsync(origem, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.OrigemEmUso, resultado.Erro.Codigo);
        AmbienteDeArmazenamento.AssertSemCaminho(resultado.Erro, _ambiente.Raiz, "em-uso");
        Assert.Empty(_ambiente.ArquivosDeStaging());
    }

    [Fact]
    public async Task Origem_sem_permissao_de_leitura_tem_codigo_proprio()
    {
        var origem = _ambiente.CriarOrigem("sem-acesso.pdf", BytesAleatorios(1000));
        var info = new FileInfo(origem);
        var usuario = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        var original = info.GetAccessControl();
        var negada = info.GetAccessControl();
        negada.AddAccessRule(new FileSystemAccessRule(usuario, FileSystemRights.ReadData, AccessControlType.Deny));
        info.SetAccessControl(negada);
        try
        {
            var resultado = await Armazenamento.CopiarParaStagingAsync(origem, null, CancellationToken.None);

            Assert.Equal(CodigosDeErro.Armazenamento.OrigemSemPermissao, resultado.Erro.Codigo);
            AmbienteDeArmazenamento.AssertSemCaminho(resultado.Erro, _ambiente.Raiz, "sem-acesso");
            Assert.Empty(_ambiente.ArquivosDeStaging());
        }
        finally
        {
            info.SetAccessControl(original);
        }
    }

    [Fact]
    public async Task Sem_espaco_livre_recusa_e_nao_deixa_staging()
    {
        var bytes = BytesAleatorios(10_000);
        var origem = _ambiente.CriarOrigem("a.pdf", bytes);
        _ambiente.EspacoLivre = bytes.Length + (64L * 1024 * 1024) - 1; // falta 1 byte para tamanho + margem de 64 MB

        var resultado = await Armazenamento.CopiarParaStagingAsync(origem, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.EspacoInsuficiente, resultado.Erro.Codigo);
        Assert.Empty(_ambiente.ArquivosDeStaging());
    }

    [Fact]
    public async Task Espaco_exatamente_igual_a_tamanho_mais_margem_basta()
    {
        var bytes = BytesAleatorios(10_000);
        var origem = _ambiente.CriarOrigem("a.pdf", bytes);
        _ambiente.EspacoLivre = bytes.Length + (64L * 1024 * 1024);

        Assert.True((await Armazenamento.CopiarParaStagingAsync(origem, null, CancellationToken.None)).Sucesso);
    }

    [Fact]
    public async Task Espaco_livre_e_o_valor_do_provedor()
    {
        _ambiente.EspacoLivre = 12345;

        Assert.Equal(12345, Armazenamento.EspacoLivreBytes());
    }

    [Fact]
    public async Task Espaco_livre_padrao_consulta_o_volume_real()
    {
        var padrao = new ArmazenamentoDeArquivos(_ambiente.Pastas, _ambiente.Lixeira);

        Assert.True(padrao.EspacoLivreBytes() > 0);
    }

    // ---------- cancelamento ----------

    [Fact]
    public async Task Token_ja_cancelado_nao_cria_nada()
    {
        var origem = _ambiente.CriarOrigem("a.pdf", BytesAleatorios(1000));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Armazenamento.CopiarParaStagingAsync(origem, null, cts.Token));
        Assert.Empty(_ambiente.ArquivosDeStaging());
    }

    [Fact]
    public async Task Cancelamento_no_meio_da_copia_limpa_o_staging()
    {
        var origem = _ambiente.CriarOrigem("grande.pdf", BytesAleatorios(5 * 1024 * 1024));
        using var cts = new CancellationTokenSource();
        var progresso = new ProgressoSincrono(copiados =>
        {
            if (copiados >= 1024 * 1024)
            {
                cts.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Armazenamento.CopiarParaStagingAsync(origem, progresso, cts.Token));

        Assert.Empty(_ambiente.ArquivosDeStaging());
        Assert.True(File.Exists(origem));
    }

    [Fact]
    public async Task Cancelamento_ao_confirmar_descarta_o_staging_e_nao_cria_destino()
    {
        var staging = (await _ambiente.CopiarAsync("a.pdf", BytesAleatorios(5000))).Valor;
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Armazenamento.ConfirmarAsync(staging, LivroId.Novo(), "a.pdf", cts.Token));

        Assert.Empty(_ambiente.ArquivosDeStaging());
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Livros));
    }

    // ---------- confirmar (mover atomicamente) e caminho relativo ----------

    [Fact]
    public async Task Confirmar_move_o_staging_e_devolve_caminho_relativo_com_barra()
    {
        var bytes = PdfsSinteticos.Obter("texto-simples.pdf").Bytes;
        var staging = (await _ambiente.CopiarAsync("origem.pdf", bytes)).Valor;
        var id = LivroId.Novo();

        var resultado = await Armazenamento.ConfirmarAsync(staging, id, "Meu Livro.pdf", CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal($"livros/{id}/Meu Livro.pdf", resultado.Valor);
        Assert.True(Armazenamento.Existe(resultado.Valor));
        Assert.Equal(bytes, File.ReadAllBytes(Armazenamento.ResolverCaminho(resultado.Valor).Valor));
        Assert.Empty(_ambiente.ArquivosDeStaging());
    }

    [Fact]
    public async Task Confirmar_com_nome_original_hostil_sempre_fica_dentro_da_pasta_do_livro()
    {
        var nomes = new[]
        {
            @"..\..\..\evil.pdf", "../../evil.pdf", @"C:\Windows\evil.pdf", @"\\srv\share\evil.pdf", @"\\?\C:\evil.pdf",
            "CON", "NUL.pdf", "COM1.pdf", "LPT1", "AUX.txt", "evil.pdf.", "evil.pdf   ", "a:b.pdf", "a.pdf:ads",
            new string('x', 400) + ".pdf", "😀😀😀.pdf", "e\u0301.pdf", "\u00E9.pdf", "", "...", "a|b.pdf", "a\"b.pdf",
        };

        foreach (var nome in nomes)
        {
            var staging = (await _ambiente.CopiarAsync("o.pdf", BytesAleatorios(100))).Valor;
            var id = LivroId.Novo();

            var resultado = await Armazenamento.ConfirmarAsync(staging, id, nome, CancellationToken.None);

            Assert.True(resultado.Sucesso, $"Falhou para o nome de indice {Array.IndexOf(nomes, nome)}");
            var absoluto = Armazenamento.ResolverCaminho(resultado.Valor).Valor;
            Assert.Equal(Path.Combine(_ambiente.Pastas.Livros, id.ToString()), Path.GetDirectoryName(absoluto));
            Assert.True(File.Exists(absoluto));
        }

        var gravados = _ambiente.ArquivosGravados().ToList();
        Assert.Equal(nomes.Length, gravados.Count);
        Assert.All(gravados, g => Assert.StartsWith(_ambiente.Pastas.Livros + Path.DirectorySeparatorChar, g));
        Assert.Empty(Directory.GetFiles(_ambiente.Raiz));
        Assert.Empty(Directory.GetFiles(_ambiente.Pastas.Dados));
    }

    [Fact]
    public async Task Nome_nfc_e_nfd_geram_o_mesmo_rel_path()
    {
        var id = LivroId.Novo();
        var a = (await _ambiente.CopiarAsync("1.pdf", BytesAleatorios(10))).Valor;
        var b = (await _ambiente.CopiarAsync("2.pdf", BytesAleatorios(10))).Valor;

        var primeiro = await Armazenamento.ConfirmarAsync(a, id, "caf\u00E9.pdf", CancellationToken.None);
        var segundo = await Armazenamento.ConfirmarAsync(b, id, "cafe\u0301.pdf", CancellationToken.None);

        Assert.True(primeiro.Sucesso);
        Assert.Equal(CodigosDeErro.Armazenamento.DestinoJaExiste, segundo.Erro.Codigo);
    }

    [Fact]
    public async Task Colisao_de_rel_path_nao_sobrescreve_e_mantem_o_staging_para_o_chamador_decidir()
    {
        var id = LivroId.Novo();
        var primeiroBytes = BytesAleatorios(300);
        var primeiro = (await _ambiente.CopiarAsync("1.pdf", primeiroBytes)).Valor;
        var segundo = (await _ambiente.CopiarAsync("2.pdf", [1, 2, 3])).Valor;
        var rel = (await Armazenamento.ConfirmarAsync(primeiro, id, "mesmo.pdf", CancellationToken.None)).Valor;

        var colisao = await Armazenamento.ConfirmarAsync(segundo, id, "mesmo.pdf", CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.DestinoJaExiste, colisao.Erro.Codigo);
        AmbienteDeArmazenamento.AssertSemCaminho(colisao.Erro, _ambiente.Raiz);
        Assert.Equal(primeiroBytes, File.ReadAllBytes(Armazenamento.ResolverCaminho(rel).Valor));
        Assert.Single(_ambiente.ArquivosDeStaging());
        await Armazenamento.DescartarStagingAsync(segundo);
        Assert.Empty(_ambiente.ArquivosDeStaging());
    }

    [Fact]
    public async Task Colisao_ignora_diferenca_de_caixa_como_o_ntfs()
    {
        var id = LivroId.Novo();
        var a = (await _ambiente.CopiarAsync("1.pdf", BytesAleatorios(10))).Valor;
        var b = (await _ambiente.CopiarAsync("2.pdf", BytesAleatorios(10))).Valor;
        await Armazenamento.ConfirmarAsync(a, id, "Livro.pdf", CancellationToken.None);

        var colisao = await Armazenamento.ConfirmarAsync(b, id, "LIVRO.pdf", CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.DestinoJaExiste, colisao.Erro.Codigo);
    }

    [Fact]
    public async Task Confirmacoes_concorrentes_do_mesmo_destino_deixam_exatamente_uma_vencedora()
    {
        var id = LivroId.Novo();
        var stagings = new List<ArquivoEmStaging>();
        for (var i = 0; i < 8; i++)
        {
            stagings.Add((await _ambiente.CopiarAsync($"{i}.pdf", BytesAleatorios(50 + i))).Valor);
        }

        var resultados = await Task.WhenAll(stagings.Select(s => Armazenamento.ConfirmarAsync(s, id, "x.pdf", CancellationToken.None)));

        Assert.Equal(1, resultados.Count(r => r.Sucesso));
        Assert.All(resultados.Where(r => r.Falhou), r => Assert.Equal(CodigosDeErro.Armazenamento.DestinoJaExiste, r.Erro.Codigo));
        Assert.Single(Directory.GetFiles(Path.Combine(_ambiente.Pastas.Livros, id.ToString())));
    }

    [Fact]
    public async Task Confirmar_o_mesmo_staging_duas_vezes_falha_na_segunda()
    {
        var staging = (await _ambiente.CopiarAsync("a.pdf", BytesAleatorios(10))).Valor;
        await Armazenamento.ConfirmarAsync(staging, LivroId.Novo(), "a.pdf", CancellationToken.None);

        var segunda = await Armazenamento.ConfirmarAsync(staging, LivroId.Novo(), "a.pdf", CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.StagingInexistente, segunda.Erro.Codigo);
    }

    [Fact]
    public async Task Staging_forjado_ou_adulterado_e_recusado()
    {
        var real = (await _ambiente.CopiarAsync("a.pdf", BytesAleatorios(10))).Valor;
        var forjado = new ArquivoEmStaging(Guid.NewGuid(), real.Hash, 10);
        var tamanhoMentido = real with { TamanhoBytes = 11 };
        File.WriteAllBytes(Assert.Single(_ambiente.ArquivosDeStaging()), BytesAleatorios(99));

        foreach (var recusado in new[] { forjado, tamanhoMentido, real })
        {
            var resultado = await Armazenamento.ConfirmarAsync(recusado, LivroId.Novo(), "a.pdf", CancellationToken.None);
            Assert.Equal(CodigosDeErro.Armazenamento.StagingInexistente, resultado.Erro.Codigo);
        }

        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Livros));
    }

    [Fact]
    public async Task Confirmar_com_livro_default_e_defeito()
    {
        var staging = (await _ambiente.CopiarAsync("a.pdf", BytesAleatorios(10))).Valor;

        Assert.Throws<ArgumentException>(() => { _ = Armazenamento.ConfirmarAsync(staging, default, "a.pdf", CancellationToken.None); });
    }

    [Fact]
    public async Task Confirmar_recusa_pasta_do_livro_que_virou_junction()
    {
        var staging = (await _ambiente.CopiarAsync("a.pdf", BytesAleatorios(10))).Valor;
        var id = LivroId.Novo();
        var fora = Path.Combine(_ambiente.Raiz, "fora");
        Directory.CreateDirectory(fora);
        var atalho = Path.Combine(_ambiente.Pastas.Livros, id.ToString());
        CriarJunction(atalho, fora);
        try
        {
            var resultado = await Armazenamento.ConfirmarAsync(staging, id, "a.pdf", CancellationToken.None);

            Assert.Equal(CodigosDeErro.Armazenamento.PontoDeReanalise, resultado.Erro.Codigo);
            Assert.Empty(Directory.GetFiles(fora));
            Assert.Single(_ambiente.ArquivosDeStaging());
        }
        finally
        {
            Directory.Delete(atalho, recursive: false);
        }
    }

    // ---------- staging orfao e descarte ----------

    [Fact]
    public async Task Descartar_apaga_o_staging_e_e_idempotente()
    {
        var staging = (await _ambiente.CopiarAsync("a.pdf", BytesAleatorios(10))).Valor;

        await Armazenamento.DescartarStagingAsync(staging);
        await Armazenamento.DescartarStagingAsync(staging);

        Assert.Empty(_ambiente.ArquivosDeStaging());
    }

    [Fact]
    public async Task Limpeza_de_orfaos_remove_so_part_proprios_que_nao_estao_em_andamento()
    {
        var emAndamento = (await _ambiente.CopiarAsync("a.pdf", BytesAleatorios(10))).Valor;
        var orfao1 = Path.Combine(_ambiente.Pastas.Temporaria, $"import-{Guid.NewGuid():N}.part");
        var orfao2 = Path.Combine(_ambiente.Pastas.Temporaria, $"import-{Guid.NewGuid():N}.part");
        var alheio1 = Path.Combine(_ambiente.Pastas.Temporaria, "restauracao-xyz.part");
        var alheio2 = Path.Combine(_ambiente.Pastas.Temporaria, "notas.txt");
        var alheio3 = Path.Combine(_ambiente.Pastas.Temporaria, "import-nao-e-guid.part");
        foreach (var caminho in new[] { orfao1, orfao2, alheio1, alheio2, alheio3 })
        {
            File.WriteAllText(caminho, "x");
        }

        var removidos = await Armazenamento.LimparStagingOrfaoAsync(CancellationToken.None);

        Assert.Equal(2, removidos);
        Assert.False(File.Exists(orfao1));
        Assert.False(File.Exists(orfao2));
        Assert.True(File.Exists(alheio1) && File.Exists(alheio2) && File.Exists(alheio3));
        Assert.Equal(4, _ambiente.ArquivosDeStaging().Length);
        Assert.NotNull(emAndamento);
    }

    [Fact]
    public async Task Apos_reinicio_o_staging_da_execucao_anterior_e_orfao()
    {
        await _ambiente.CopiarAsync("a.pdf", BytesAleatorios(10));
        var novaExecucao = new ArmazenamentoDeArquivos(_ambiente.Pastas, _ambiente.Lixeira);

        var removidos = await novaExecucao.LimparStagingOrfaoAsync(CancellationToken.None);

        Assert.Equal(1, removidos);
        Assert.Empty(_ambiente.ArquivosDeStaging());
    }

    [Fact]
    public async Task Limpeza_sem_pasta_de_staging_devolve_zero()
    {
        Directory.Delete(_ambiente.Pastas.Temporaria);

        Assert.Equal(0, await Armazenamento.LimparStagingOrfaoAsync(CancellationToken.None));
    }

    // ---------- Lixeira e apagamento definitivo ----------

    private async Task<(string Rel, LivroId Id)> Importar(string nome, byte[] bytes)
    {
        var id = LivroId.Novo();
        var staging = (await _ambiente.CopiarAsync("o.pdf", bytes)).Valor;
        var confirmado = await Armazenamento.ConfirmarAsync(staging, id, nome, CancellationToken.None);
        return (confirmado.Valor, id);
    }

    [Fact]
    public async Task Enviar_para_a_lixeira_tira_o_pdf_da_pasta_sem_apagar_em_definitivo()
    {
        var bytes = BytesAleatorios(500);
        var (rel, id) = await Importar("a.pdf", bytes);

        var resultado = await Armazenamento.EnviarParaLixeiraAsync(rel, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.False(Armazenamento.Existe(rel));
        Assert.Equal(bytes, File.ReadAllBytes(Assert.Single(_ambiente.Lixeira.Itens)));
        Assert.False(Directory.Exists(Path.Combine(_ambiente.Pastas.Livros, id.ToString())));
    }

    [Fact]
    public async Task Lixeira_de_arquivo_ausente_tem_codigo_proprio_e_nao_chama_o_shell()
    {
        var rel = $"livros/{LivroId.Novo()}/a.pdf";

        var resultado = await Armazenamento.EnviarParaLixeiraAsync(rel, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.ArquivoAusente, resultado.Erro.Codigo);
        Assert.Empty(_ambiente.Lixeira.Chamadas);
    }

    [Fact]
    public async Task Lixeira_com_caminho_invalido_nao_chama_o_shell()
    {
        var resultado = await Armazenamento.EnviarParaLixeiraAsync(@"..\..\Windows\win.ini", CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.CaminhoInvalido, resultado.Erro.Codigo);
        Assert.Empty(_ambiente.Lixeira.Chamadas);
    }

    [Fact]
    public async Task Falha_da_lixeira_nao_cai_em_apagamento_definitivo()
    {
        var (rel, _) = await Importar("a.pdf", BytesAleatorios(10));
        _ambiente.Lixeira.Comportamento = _ => Resultado.Falha(new Erro(CodigosDeErro.Armazenamento.LixeiraIndisponivel, "indisponivel"));

        var resultado = await Armazenamento.EnviarParaLixeiraAsync(rel, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.LixeiraIndisponivel, resultado.Erro.Codigo);
        Assert.True(Armazenamento.Existe(rel));
    }

    [Fact]
    public async Task Lixeira_que_diz_ok_mas_deixa_o_arquivo_e_tratada_como_falha()
    {
        var (rel, _) = await Importar("a.pdf", BytesAleatorios(10));
        _ambiente.Lixeira.Comportamento = _ => Resultado.Ok();

        var resultado = await Armazenamento.EnviarParaLixeiraAsync(rel, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.LixeiraIndisponivel, resultado.Erro.Codigo);
        Assert.True(Armazenamento.Existe(rel));
    }

    [Fact]
    public async Task Lixeira_com_token_cancelado_lanca_antes_de_agir()
    {
        var (rel, _) = await Importar("a.pdf", BytesAleatorios(10));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Armazenamento.EnviarParaLixeiraAsync(rel, cts.Token));
        Assert.True(Armazenamento.Existe(rel));
    }

    [Fact]
    public async Task Apagamento_definitivo_remove_arquivo_e_pasta_vazia_e_e_idempotente()
    {
        var (rel, id) = await Importar("a.pdf", BytesAleatorios(10));

        var primeiro = await Armazenamento.ApagarDefinitivamenteAsync(rel, CancellationToken.None);
        var segundo = await Armazenamento.ApagarDefinitivamenteAsync(rel, CancellationToken.None);

        Assert.True(primeiro.Sucesso);
        Assert.True(segundo.Sucesso);
        Assert.False(Armazenamento.Existe(rel));
        Assert.False(Directory.Exists(Path.Combine(_ambiente.Pastas.Livros, id.ToString())));
        Assert.Empty(_ambiente.Lixeira.Chamadas);
    }

    [Fact]
    public async Task Apagamento_definitivo_de_caminho_invalido_e_recusado_e_nada_some()
    {
        var fora = Path.Combine(_ambiente.Raiz, "fora.txt");
        File.WriteAllText(fora, "x");

        var resultado = await Armazenamento.ApagarDefinitivamenteAsync(@"..\..\fora.txt", CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.CaminhoInvalido, resultado.Erro.Codigo);
        Assert.True(File.Exists(fora));
    }

    [Fact]
    public async Task Apagamento_definitivo_de_arquivo_aberto_devolve_falha_tipada_sem_caminho()
    {
        var (rel, _) = await Importar("a.pdf", BytesAleatorios(10));
        using var aberto = new FileStream(Armazenamento.ResolverCaminho(rel).Valor, FileMode.Open, FileAccess.Read, FileShare.None);

        var resultado = await Armazenamento.ApagarDefinitivamenteAsync(rel, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.FalhaDeEscrita, resultado.Erro.Codigo);
        AmbienteDeArmazenamento.AssertSemCaminho(resultado.Erro, _ambiente.Raiz);
    }

    // ---------- nada fora da raiz de testes ----------

    [Fact]
    public async Task Ciclo_completo_so_grava_dentro_da_raiz_de_testes()
    {
        var antes = Directory.GetFileSystemEntries(_ambiente.Raiz, "*", SearchOption.AllDirectories).Length;
        await Importar("../../escape.pdf", BytesAleatorios(10));

        var gravados = Directory.GetFileSystemEntries(Path.GetDirectoryName(_ambiente.Raiz)!, "escape*", SearchOption.TopDirectoryOnly);

        Assert.Empty(gravados);
        Assert.True(Directory.GetFileSystemEntries(_ambiente.Raiz, "*", SearchOption.AllDirectories).Length > antes);
    }

    private static void CriarJunction(string atalho, string alvo)
    {
        var info = new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add("/c");
        info.ArgumentList.Add("mklink");
        info.ArgumentList.Add("/J");
        info.ArgumentList.Add(atalho);
        info.ArgumentList.Add(alvo);
        using var processo = System.Diagnostics.Process.Start(info)!;
        processo.StandardOutput.ReadToEnd();
        processo.StandardError.ReadToEnd();
        processo.WaitForExit();
        Assert.Equal(0, processo.ExitCode);
    }
}
