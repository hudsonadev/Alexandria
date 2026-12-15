using System.Diagnostics;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// E6-2: .partial, verificacao profunda, renomeacao atomica e cancelamento. Em QUALQUER ponto de falha ou cancelamento injetado, a pasta
/// de destino fica sem .partial e sem final novo, e o temp do app limpo.
/// </summary>
public sealed class CriarBackupSeguroTests : IDisposable
{
    private readonly AmbienteDeBackup _ambiente = new();
    private readonly ITestOutputHelper _saida;

    public CriarBackupSeguroTests(ITestOutputHelper saida) => _saida = saida;

    public void Dispose() => _ambiente.Dispose();

    private async Task SemearAsync(int livros = 3)
    {
        for (var i = 0; i < livros; i++)
        {
            var livro = await _ambiente.SemearLivroAsync($"Livro {i}", tamanho: 40_000, semente: i + 1);
            _ambiente.Biblioteca.SemearDependentes(livro);
        }
    }

    private void AssertDestinoETempLimpos()
    {
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Destino));
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
    }

    private static OpcoesDoBackup Pequenas(OpcoesDoBackup? o = null) => o ?? new OpcoesDoBackup { TamanhoDoBuffer = 4096, PassoDoProgressoEmBytes = 4096 };

    // ---------------------------------------------------------------- .partial

    [Fact]
    public async Task Durante_a_escrita_o_partial_existe_com_exclusao_e_nao_existe_final()
    {
        await SemearAsync(2);
        var observado = false;
        var progresso = new ProgressoSincrono<ProgressoBackup>(p =>
        {
            if (p.Etapa != EtapaDoBackup.Empacotando || observado)
            {
                return;
            }

            observado = true;
            var arquivos = Directory.GetFiles(_ambiente.Destino);
            var parcial = Assert.Single(arquivos);
            Assert.Equal("ALEXANDRIA-2026-12-12-1530.alexandria-backup.partial", Path.GetFileName(parcial));
            Assert.Throws<IOException>(() => new FileStream(parcial, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        });

        var r = await _ambiente.Criar(Pequenas()).ExecutarAsync(_ambiente.Destino, progresso, CancellationToken.None);

        Assert.True(observado);
        Assert.True(r.Sucesso);
        Assert.Equal(["ALEXANDRIA-2026-12-12-1530.alexandria-backup"], Directory.GetFiles(_ambiente.Destino).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Final_existente_nunca_e_sobrescrito_e_partial_existente_tambem_e_pulado()
    {
        await SemearAsync(1);
        var alheio = Path.Combine(_ambiente.Destino, "ALEXANDRIA-2026-12-12-1530.alexandria-backup");
        File.WriteAllText(alheio, "backup antigo");
        File.WriteAllText(Path.Combine(_ambiente.Destino, "ALEXANDRIA-2026-12-12-1530-2.alexandria-backup.partial"), "em andamento");
        File.SetLastWriteTimeUtc(Path.Combine(_ambiente.Destino, "ALEXANDRIA-2026-12-12-1530-2.alexandria-backup.partial"), _ambiente.Relogio.Agora.UtcDateTime);

        var r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal("ALEXANDRIA-2026-12-12-1530-3.alexandria-backup", r.Valor.NomeDoArquivo);
        Assert.Equal("backup antigo", File.ReadAllText(alheio));
        Assert.Equal("em andamento", File.ReadAllText(Path.Combine(_ambiente.Destino, "ALEXANDRIA-2026-12-12-1530-2.alexandria-backup.partial")));
    }

    // ---------------------------------------------------------------- renomeacao

    [Fact]
    public async Task Renomeacao_e_atomica_o_final_aparece_so_por_Renamed_nunca_por_Created()
    {
        await SemearAsync(2);
        var eventos = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var observador = new FileSystemWatcher(_ambiente.Destino) { InternalBufferSize = 64 * 1024, EnableRaisingEvents = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size };
        observador.Created += (_, e) => eventos.Enqueue($"Created {e.Name}");
        observador.Renamed += (_, e) => eventos.Enqueue($"Renamed {e.OldName}->{e.Name}");

        var r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Assert.True(r.Sucesso);
        for (var i = 0; i < 40 && !eventos.Any(e => e.StartsWith("Renamed", StringComparison.Ordinal)); i++)
        {
            await Task.Delay(50);
        }

        await Task.Delay(200);
        var lista = eventos.ToList();
        _saida.WriteLine(string.Join(" | ", lista));
        Assert.Contains(lista, e => e == "Renamed ALEXANDRIA-2026-12-12-1530.alexandria-backup.partial->ALEXANDRIA-2026-12-12-1530.alexandria-backup");
        Assert.DoesNotContain(lista, e => e.StartsWith("Created", StringComparison.Ordinal) && !e.EndsWith(".partial", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Final_que_aparece_na_hora_da_renomeacao_faz_o_backup_usar_o_proximo_sufixo_sem_tocar_no_alheio()
    {
        await SemearAsync(1);
        var chamadas = 0;
        var opcoes = new OpcoesDoBackup
        {
            Mover = (o, d) =>
            {
                if (chamadas++ == 0)
                {
                    File.WriteAllText(d, "criado por outro processo");
                }

                File.Move(o, d, overwrite: false);
            },
        };

        var r = await _ambiente.Criar(opcoes).ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal("ALEXANDRIA-2026-12-12-1530-2.alexandria-backup", r.Valor.NomeDoArquivo);
        Assert.Equal("criado por outro processo", File.ReadAllText(Path.Combine(_ambiente.Destino, "ALEXANDRIA-2026-12-12-1530.alexandria-backup")));
        Assert.DoesNotContain(Directory.GetFiles(_ambiente.Destino), f => f.EndsWith(".partial", StringComparison.Ordinal));
        var rel = await new VerificadorDeBackup(_ambiente.Pastas, _ambiente.Banco).ExecutarAsync(r.Valor.CaminhoDoArquivo, null, CancellationToken.None);
        Assert.True(rel.Valor.Integro);
    }

    [Fact]
    public async Task Violacao_de_compartilhamento_na_renomeacao_e_repetida_e_depois_desiste_sem_deixar_nada()
    {
        await SemearAsync(1);
        var chamadas = 0;
        var passageira = new OpcoesDoBackup
        {
            PausaEntreTentativasDeRenomeacao = TimeSpan.FromMilliseconds(1),
            Mover = (o, d) =>
            {
                if (chamadas++ < 2)
                {
                    throw new IOException("em uso", unchecked((int)0x80070020));
                }

                File.Move(o, d, overwrite: false);
            },
        };
        var r = await _ambiente.Criar(passageira).ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Assert.True(r.Sucesso);
        Assert.Equal(3, chamadas);
        File.Delete(r.Valor.CaminhoDoArquivo);

        var permanente = new OpcoesDoBackup
        {
            PausaEntreTentativasDeRenomeacao = TimeSpan.FromMilliseconds(1),
            Mover = (_, _) => throw new IOException("em uso", unchecked((int)0x80070020)),
        };
        var falha = await _ambiente.Criar(permanente).ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        Assert.True(falha.Falhou);
        Assert.Equal(CodigosDeErro.Backup.FalhaAoEmpacotar, falha.Erro.Codigo);
        AssertDestinoETempLimpos();
    }

    [Fact]
    public async Task Cancelar_antes_da_renomeacao_lanca_e_nada_sobra()
    {
        await SemearAsync(2);
        using var cts = new CancellationTokenSource();
        var progresso = new ProgressoSincrono<ProgressoBackup>(p =>
        {
            if (p.Etapa == EtapaDoBackup.Concluindo)
            {
                cts.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _ambiente.Criar().ExecutarAsync(_ambiente.Destino, progresso, cts.Token));

        AssertDestinoETempLimpos();
    }

    [Fact]
    public async Task Cancelar_durante_a_renomeacao_com_Move_que_conclui_e_sucesso_e_o_backup_existe_integro()
    {
        await SemearAsync(2);
        using var cts = new CancellationTokenSource();
        var opcoes = new OpcoesDoBackup
        {
            Mover = (o, d) =>
            {
                cts.Cancel();
                File.Move(o, d, overwrite: false);
            },
        };

        var r = await _ambiente.Criar(opcoes).ExecutarAsync(_ambiente.Destino, null, cts.Token);

        Assert.True(r.Sucesso);
        Assert.True(File.Exists(r.Valor.CaminhoDoArquivo));
        Assert.DoesNotContain(Directory.GetFiles(_ambiente.Destino), f => f.EndsWith(".partial", StringComparison.Ordinal));
        var rel = await new VerificadorDeBackup(_ambiente.Pastas, _ambiente.Banco).ExecutarAsync(r.Valor.CaminhoDoArquivo, null, CancellationToken.None);
        Assert.True(rel.Valor.Integro);
    }

    [Fact]
    public async Task Cancelar_durante_a_renomeacao_com_Move_que_falha_lanca_na_proxima_tentativa_e_nada_sobra()
    {
        await SemearAsync(2);
        using var cts = new CancellationTokenSource();
        var opcoes = new OpcoesDoBackup
        {
            PausaEntreTentativasDeRenomeacao = TimeSpan.FromMilliseconds(1),
            Mover = (_, _) =>
            {
                cts.Cancel();
                throw new IOException("em uso", unchecked((int)0x80070020));
            },
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _ambiente.Criar(opcoes).ExecutarAsync(_ambiente.Destino, null, cts.Token));

        AssertDestinoETempLimpos();
    }

    [Fact]
    public async Task Cancelar_duas_vezes_e_depois_de_terminar_e_inofensivo()
    {
        await SemearAsync(2);
        using var cts = new CancellationTokenSource();
        var progresso = new ProgressoSincrono<ProgressoBackup>(p =>
        {
            if (p.Etapa == EtapaDoBackup.Verificando)
            {
                cts.Cancel();
                cts.Cancel();
            }
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _ambiente.Criar().ExecutarAsync(_ambiente.Destino, progresso, cts.Token));
        await cts.CancelAsync();
        AssertDestinoETempLimpos();

        using var depois = new CancellationTokenSource();
        var r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, depois.Token);
        depois.Cancel();
        depois.Cancel();

        Assert.True(r.Sucesso);
        Assert.True(File.Exists(r.Valor.CaminhoDoArquivo));
    }

    // ---------------------------------------------------------------- injecao em todos os pontos

    public static TheoryData<string> PontosDeCancelamento() =>
        ["antes-do-snapshot", "snapshot-iniciado", "durante-o-banco", "durante-o-primeiro-pdf", "durante-o-ultimo-pdf", "durante-o-manifesto",
         "verificacao-iniciada", "durante-a-verificacao", "verificacao-no-ultimo-pdf", "antes-da-renomeacao"];

    [Theory]
    [MemberData(nameof(PontosDeCancelamento))]
    public async Task Cancelar_em_cada_ponto_deixa_destino_e_temp_limpos(string ponto)
    {
        await SemearAsync(3);
        using var cts = new CancellationTokenSource();
        var banco = new BancoFalso(_ambiente.Banco);
        var total = 4; // banco + 3 PDFs
        var progresso = new ProgressoSincrono<ProgressoBackup>(p =>
        {
            var dispara = ponto switch
            {
                "antes-do-snapshot" => p is { Etapa: EtapaDoBackup.Snapshot, Atual: 0 },
                "durante-o-banco" => p is { Etapa: EtapaDoBackup.Empacotando, Atual: 0, BytesProcessados: > 0 },
                "durante-o-primeiro-pdf" => p is { Etapa: EtapaDoBackup.Empacotando, Atual: 1 },
                "durante-o-ultimo-pdf" => p is { Etapa: EtapaDoBackup.Empacotando } && p.Atual == total - 1,
                "durante-o-manifesto" => p is { Etapa: EtapaDoBackup.Empacotando } && p.Atual == total,
                "verificacao-iniciada" => p is { Etapa: EtapaDoBackup.Verificando, Atual: 0 },
                "durante-a-verificacao" => p is { Etapa: EtapaDoBackup.Verificando, Atual: 2 },
                "verificacao-no-ultimo-pdf" => p is { Etapa: EtapaDoBackup.Verificando } && p.Atual == total,
                "antes-da-renomeacao" => p.Etapa == EtapaDoBackup.Concluindo,
                _ => false,
            };
            if (dispara)
            {
                cts.Cancel();
            }
        });
        if (ponto == "snapshot-iniciado")
        {
            banco.AoCriarSnapshot = cts.Cancel;
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _ambiente.Criar(Pequenas(), banco).ExecutarAsync(_ambiente.Destino, progresso, cts.Token));

        AssertDestinoETempLimpos();
        // E um backup novo, logo depois, funciona (nada ficou preso).
        var certo = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Assert.True(certo.Sucesso);
        Assert.Equal("ALEXANDRIA-2026-12-12-1530.alexandria-backup", certo.Valor.NomeDoArquivo);
    }

    [Fact]
    public async Task Falha_de_gravacao_em_varios_pontos_do_pacote_deixa_destino_e_temp_limpos()
    {
        await SemearAsync(3);
        // Tamanho real do pacote, para varrer o arquivo todo (banco, PDFs, manifesto, diretorio central).
        var sondagem = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        var tamanho = sondagem.Valor.TamanhoEmBytes;
        File.Delete(sondagem.Valor.CaminhoDoArquivo);

        foreach (var limite in Enumerable.Range(0, 12).Select(i => i * tamanho / 12).Append(tamanho - 10))
        {
            var opcoes = new OpcoesDoBackup
            {
                CriarSaida = c => new FluxoQueEncheODisco(new FileStream(c, FileMode.CreateNew, FileAccess.Write, FileShare.None), limite),
            };

            var r = await _ambiente.Criar(opcoes).ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

            Assert.True(r.Falhou, $"limite {limite}");
            Assert.Equal(CodigosDeErro.Backup.SemEspaco, r.Erro.Codigo);
            AssertDestinoETempLimpos();
        }
    }

    [Fact]
    public async Task Falha_no_snapshot_e_na_renomeacao_deixam_destino_e_temp_limpos()
    {
        await SemearAsync(2);
        var banco = new BancoFalso(_ambiente.Banco) { AoCriarSnapshot = () => throw new InvalidOperationException("nao previsto") };
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ambiente.Criar(banco: banco).ExecutarAsync(_ambiente.Destino, null, CancellationToken.None));
        AssertDestinoETempLimpos();

        var opcoes = new OpcoesDoBackup { Mover = (_, _) => throw new UnauthorizedAccessException() };
        var r = await _ambiente.Criar(opcoes).ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Assert.Equal(CodigosDeErro.Backup.FalhaAoEmpacotar, r.Erro.Codigo);
        AssertDestinoETempLimpos();
    }

    // ---------------------------------------------------------------- verificacao dentro do backup

    [Fact]
    public async Task Pacote_corrompido_depois_de_gravado_e_recusado_antes_da_renomeacao()
    {
        await SemearAsync(3);
        var progresso = new ProgressoSincrono<ProgressoBackup>(p =>
        {
            // O .partial ja esta fechado e a verificacao ainda nao o abriu: simula um byte que mudou no disco.
            if (p is { Etapa: EtapaDoBackup.Verificando, Atual: 0 })
            {
                var parcial = Directory.GetFiles(_ambiente.Destino).Single();
                var pdf = ZipDeTeste.Ler(parcial).First(e => e.Nome.EndsWith(".pdf", StringComparison.Ordinal)).Nome;
                ZipDeTeste.AlterarByte(parcial, ZipDeTeste.LocalizarDados(parcial, pdf).Inicio + 100);
            }
        });

        var r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, progresso, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Backup.VerificacaoFalhou, r.Erro.Codigo);
        Assert.Contains("SHA-256", r.Erro.Mensagem);
        Assert.Contains("livros/", r.Erro.Mensagem);
        Assert.DoesNotContain(_ambiente.Raiz, r.Erro.Mensagem);
        Assert.DoesNotContain(@":\", r.Erro.Mensagem);
        AssertDestinoETempLimpos();
    }

    [Fact]
    public async Task Disco_cheio_na_extracao_temporaria_do_banco_e_sem_espaco_e_nada_sobra()
    {
        await SemearAsync(2);
        var opcoes = new OpcoesDoBackup
        {
            CriarArquivoDaExtracao = c => new FluxoQueEncheODisco(new FileStream(c, FileMode.CreateNew, FileAccess.Write, FileShare.None), limite: 2000),
        };

        var r = await _ambiente.Criar(opcoes).ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Backup.SemEspaco, r.Erro.Codigo);
        AssertDestinoETempLimpos();
    }

    [Fact]
    public async Task Pasta_temp_indisponivel_antes_do_backup_e_depois_do_empacotamento_falha_limpo()
    {
        await SemearAsync(2);
        var temp = _ambiente.Pastas.Temporaria;
        Directory.Delete(temp, recursive: true);
        File.WriteAllText(temp, "arquivo no lugar da pasta");
        try
        {
            var r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
            Assert.True(r.Falhou);
            Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Destino));
        }
        finally
        {
            File.Delete(temp);
            Directory.CreateDirectory(temp);
        }

        // So a verificacao encontra o temp indisponivel (o snapshot ja foi feito): troca a pasta ao entrar na etapa.
        var progresso = new ProgressoSincrono<ProgressoBackup>(p =>
        {
            if (p is { Etapa: EtapaDoBackup.Verificando, Atual: 0 })
            {
                Directory.Delete(temp, recursive: true);
                File.WriteAllText(temp, "arquivo no lugar da pasta");
            }
        });
        try
        {
            var r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, progresso, CancellationToken.None);
            Assert.True(r.Falhou);
            Assert.Equal(CodigosDeErro.Backup.VerificacaoFalhou, r.Erro.Codigo);
            Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Destino));
        }
        finally
        {
            File.Delete(temp);
            Directory.CreateDirectory(temp);
        }
    }

    [Fact]
    public async Task Progresso_inclui_Verificando_e_e_monotonico_na_ordem_das_etapas()
    {
        await SemearAsync(3);
        var eventos = new List<ProgressoBackup>();

        var r = await _ambiente.Criar(Pequenas()).ExecutarAsync(_ambiente.Destino, new ProgressoSincrono<ProgressoBackup>(eventos.Add), CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(
            [EtapaDoBackup.Snapshot, EtapaDoBackup.Empacotando, EtapaDoBackup.Verificando, EtapaDoBackup.Concluindo],
            eventos.Select(e => e.Etapa).Distinct().ToList());
        for (var i = 1; i < eventos.Count; i++)
        {
            Assert.True(eventos[i].Etapa >= eventos[i - 1].Etapa);
            if (eventos[i].Etapa == eventos[i - 1].Etapa)
            {
                Assert.True(eventos[i].Atual >= eventos[i - 1].Atual);
                Assert.True(eventos[i].BytesProcessados >= eventos[i - 1].BytesProcessados);
            }
        }

        var ver = eventos.Where(e => e.Etapa == EtapaDoBackup.Verificando).ToList();
        Assert.Equal(0, ver[0].Atual);
        Assert.Equal(ver[^1].Total, ver[^1].Atual);
        Assert.Equal(ver[^1].BytesTotais, ver[^1].BytesProcessados);
        Assert.True(ver.Count > 5);
    }

    // ---------------------------------------------------------------- concorrencia

    [Fact]
    public async Task Varios_backups_ao_mesmo_tempo_no_mesmo_destino_geram_arquivos_distintos_e_integros_sem_partial()
    {
        await SemearAsync(3);
        for (var rodada = 0; rodada < 3; rodada++)
        {
            var execucoes = Enumerable.Range(0, 4).Select(_ => Task.Run(() => _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None))).ToArray();
            var resultados = await Task.WhenAll(execucoes);

            Assert.All(resultados, r => Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor + r.Erro.Mensagem));
            var arquivos = Directory.GetFiles(_ambiente.Destino);
            Assert.Equal(4, arquivos.Length);
            Assert.Equal(4, resultados.Select(r => r.Valor.CaminhoDoArquivo).Distinct().Count());
            Assert.All(arquivos, a => Assert.EndsWith(".alexandria-backup", a, StringComparison.Ordinal));
            var verificador = new VerificadorDeBackup(_ambiente.Pastas, _ambiente.Banco);
            foreach (var a in arquivos)
            {
                Assert.True((await verificador.ExecutarAsync(a, null, CancellationToken.None)).Valor.Integro);
                File.Delete(a);
            }

            Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        }
    }

    [Fact]
    public async Task Backup_durante_escrita_continua_no_banco_sai_verificado()
    {
        await SemearAsync(2);
        var livros = await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None);
        var parar = false;
        var escritor = Task.Run(() =>
        {
            for (var i = 1; !Volatile.Read(ref parar); i++)
            {
                using var c = _ambiente.Biblioteca.AbrirBanco();
                using var tx = c.IniciarEscrita();
                Semente.Marcador(c, livros[0].Id.ToString(), 2000 + i);
                tx.Confirmar();
            }
        });
        await Task.Delay(50);

        var r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Volatile.Write(ref parar, true);
        await escritor;

        Assert.True(r.Sucesso);
        Assert.True((await new VerificadorDeBackup(_ambiente.Pastas, _ambiente.Banco).ExecutarAsync(r.Valor.CaminhoDoArquivo, null, CancellationToken.None)).Valor.Integro);
    }

    // ---------------------------------------------------------------- .partial orfao

    private string CriarOrfao(string nome, TimeSpan idade, string? pasta = null)
    {
        var caminho = Path.Combine(pasta ?? _ambiente.Destino, nome);
        File.WriteAllText(caminho, "resto de uma execucao morta");
        File.SetLastWriteTimeUtc(caminho, _ambiente.Relogio.Agora.UtcDateTime - idade); // o relogio do teste e fixo
        return caminho;
    }

    [Fact]
    public async Task Partial_orfao_antigo_do_proprio_app_e_removido_e_o_resto_nao_e_tocado()
    {
        await SemearAsync(1);
        var orfao = CriarOrfao("ALEXANDRIA-2026-12-10-0900.alexandria-backup.partial", TimeSpan.FromHours(3));
        var orfao2 = CriarOrfao("ALEXANDRIA-2026-12-10-0900-2.alexandria-backup.partial", TimeSpan.FromHours(3));
        var recente = CriarOrfao("ALEXANDRIA-2026-12-12-1500.alexandria-backup.partial", TimeSpan.FromMinutes(1));
        var alheio1 = CriarOrfao("ALEXANDRIA-meu-arquivo.partial", TimeSpan.FromDays(9));
        var alheio2 = CriarOrfao("relatorio.partial", TimeSpan.FromDays(9));
        var alheio3 = CriarOrfao("ALEXANDRIA-2026-12-10-0900.alexandria-backup.partial.bak", TimeSpan.FromDays(9));
        var final = CriarOrfao("ALEXANDRIA-2026-12-10-0800.alexandria-backup", TimeSpan.FromDays(9));
        var pastaHomonima = Path.Combine(_ambiente.Destino, "ALEXANDRIA-2026-12-10-0700.alexandria-backup.partial");
        Directory.CreateDirectory(pastaHomonima);
        File.WriteAllText(Path.Combine(pastaHomonima, "dentro.txt"), "x");
        var emUso = CriarOrfao("ALEXANDRIA-2026-12-10-0600.alexandria-backup.partial", TimeSpan.FromHours(5));
        var outraPasta = Directory.CreateDirectory(Path.Combine(_ambiente.Raiz, "outra")).FullName;
        var emOutraPasta = CriarOrfao("ALEXANDRIA-2026-12-10-0900.alexandria-backup.partial", TimeSpan.FromHours(3), outraPasta);

        Resultado<InfoBackup> r;
        using (new FileStream(emUso, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        }

        Assert.True(r.Sucesso);
        Assert.False(File.Exists(orfao));
        Assert.False(File.Exists(orfao2));
        Assert.All(new[] { recente, alheio1, alheio2, alheio3, final, emUso, emOutraPasta }, f => Assert.True(File.Exists(f), f));
        Assert.True(File.Exists(Path.Combine(pastaHomonima, "dentro.txt")));
    }

    [Fact]
    public async Task Partial_de_backup_vivo_nunca_e_removido_por_outro_backup()
    {
        await SemearAsync(2);
        string? lido = null;
        var interno = Task<Resultado<InfoBackup>>.CompletedTask;
        var progresso = new ProgressoSincrono<ProgressoBackup>(p =>
        {
            if (p.Etapa == EtapaDoBackup.Empacotando && lido is null)
            {
                lido = Directory.GetFiles(_ambiente.Destino).Single();
                File.SetLastWriteTimeUtc(lido, _ambiente.Relogio.Agora.UtcDateTime.AddHours(-5)); // parece velho, mas esta aberto com exclusao
                var outro = _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None).GetAwaiter().GetResult();
                Assert.True(outro.Sucesso);
                Assert.True(File.Exists(lido));
            }
        });
        _ = interno;

        var r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, progresso, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(2, Directory.GetFiles(_ambiente.Destino).Length);
        Assert.DoesNotContain(Directory.GetFiles(_ambiente.Destino), f => f.EndsWith(".partial", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- custo da verificacao

    [Fact]
    public async Task Custo_da_verificacao_com_100_MB()
    {
        var origem = Path.Combine(_ambiente.Biblioteca.Disco.Origens, "grande.pdf");
        AmbienteDeBackup.EscreverPdfSintetico(origem, 100L * 1024 * 1024, 5);
        var livro = await _ambiente.SemearLivroDeArquivoAsync(origem, "Grande");
        _ambiente.Biblioteca.SemearDependentes(livro);
        File.Delete(origem);
        var eventos = new List<(ProgressoBackup P, long Ms)>();
        var relogio = Stopwatch.StartNew();

        var total = Stopwatch.StartNew();
        var r = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, new ProgressoSincrono<ProgressoBackup>(p => eventos.Add((p, relogio.ElapsedMilliseconds))), CancellationToken.None);
        total.Stop();

        Assert.True(r.Sucesso);
        var inicio = eventos.First(e => e.P.Etapa == EtapaDoBackup.Verificando).Ms;
        var fim = eventos.First(e => e.P.Etapa == EtapaDoBackup.Concluindo).Ms;
        var mb = eventos.Last(e => e.P.Etapa == EtapaDoBackup.Verificando).P.BytesTotais / 1024.0 / 1024;
        _saida.WriteLine($"VERIFICACAO 100 MB: {mb:F1} MB em {fim - inicio} ms = {mb / ((fim - inicio) / 1000.0):F0} MB/s; backup inteiro {total.ElapsedMilliseconds} ms");
    }
}
