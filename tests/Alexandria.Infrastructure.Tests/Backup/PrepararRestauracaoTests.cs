using System.Diagnostics;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// Preparo da restauracao (E6-3, ARCHITECTURE 5.5 passo 2): area separada no volume dos dados, extracao em fluxo conferida por hash, banco
/// verificado e migrado so na copia, cancelamento e falha que apagam tudo, e a politica de areas orfas. O que cada ataque ou adulteracao
/// produz esta em <see cref="ZipMaliciosoRecusadoTests"/>.
/// </summary>
public sealed class PrepararRestauracaoTests : IDisposable
{
    private readonly AmbienteDeBackup _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    private static OpcoesDoBackup OpcoesPequenas(Func<string, Stream>? extracao = null) => new()
    {
        TamanhoDoBuffer = 4096,
        PassoDoProgressoEmBytes = 1,
        CriarArquivoDaExtracao = extracao ?? (c => new FileStream(c, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.SequentialScan)),
    };

    private Task<Resultado<RestauracaoPreparada>> PrepararAsync(
        string pacote, OpcoesDoBackup? opcoes = null, IReadOnlyList<ScriptDeMigracao>? scripts = null, IProgress<ProgressoDaRestauracao>? progresso = null, CancellationToken ct = default) =>
        RestauracaoDeTeste.Preparar(_ambiente, opcoes, scripts).ExecutarAsync(pacote, progresso, ct);

    private void AssertNadaSobrou()
    {
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        Assert.Empty(RestauracaoDeTeste.AreasDeRestauracao(_ambiente));
    }

    private static List<string> Colunas(Microsoft.Data.Sqlite.SqliteConnection c, string sql)
    {
        using var comando = c.CreateCommand();
        comando.CommandText = sql;
        using var leitor = comando.ExecuteReader();
        var r = new List<string>();
        while (leitor.Read())
        {
            r.Add(Convert.ToString(leitor.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return r;
    }

    /// <summary>A area preparada tem banco e PDFs identicos aos do banco vivo e dos PDFs originais (hash), abre no SQLite e tem as mesmas contagens.</summary>
    private void AssertAreaIdenticaAoVivo(RestauracaoPreparada p, IReadOnlyCollection<string>? ausentes = null)
    {
        ausentes ??= [];
        // So o que e esperado, nada mais (sem marcador, sem -wal/-shm/-journal).
        var esperados = p.Arquivos.Select(a => a.CaminhoRelativo).Order(StringComparer.Ordinal).ToList();
        var naArea = Directory.EnumerateFiles(p.PastaDeDados, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(p.PastaDeDados, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(esperados, naArea);
        Assert.Equal(["dados"], new DirectoryInfo(p.PastaDaArea).EnumerateFileSystemInfos().Select(i => i.Name).ToList());

        foreach (var arquivo in p.Arquivos.Where(a => a.CaminhoRelativo != "alexandria.db"))
        {
            var noDisco = Path.Combine(p.PastaDeDados, arquivo.CaminhoRelativo.Replace('/', Path.DirectorySeparatorChar));
            var original = Path.Combine(_ambiente.Pastas.Dados, arquivo.CaminhoRelativo.Replace('/', Path.DirectorySeparatorChar));
            Assert.Equal(AmbienteDeBackup.Sha256DoArquivo(original), AmbienteDeBackup.Sha256DoArquivo(noDisco));
            Assert.Equal(arquivo.Sha256, AmbienteDeBackup.Sha256DoArquivo(noDisco));
            Assert.Equal(arquivo.TamanhoEmBytes, new FileInfo(noDisco).Length);
        }

        var bancoDaArea = Path.Combine(p.PastaDeDados, "alexandria.db");
        Assert.Equal(AmbienteDeBackup.Sha256DoArquivo(bancoDaArea), p.Arquivos.Single(a => a.CaminhoRelativo == "alexandria.db").Sha256);
        Assert.All(ausentes, a => Assert.False(File.Exists(Path.Combine(p.PastaDeDados, a.Replace('/', Path.DirectorySeparatorChar)))));

        using var vivo = PacoteLidoDeFormaIndependente.AbrirPuro(_ambiente.Pastas.ArquivoDoBanco, somenteLeitura: true);
        using var copia = PacoteLidoDeFormaIndependente.AbrirPuro(bancoDaArea, somenteLeitura: true);
        Assert.Equal("ok", Colunas(copia, "PRAGMA integrity_check").Single());
        Assert.Empty(Colunas(copia, "PRAGMA foreign_key_check"));
        Assert.Equal(0x414C4558, PacoteLidoDeFormaIndependente.Escalar(copia, "PRAGMA application_id"));
        Assert.Equal(p.VersaoDoEsquemaPreparada, PacoteLidoDeFormaIndependente.Escalar(copia, "PRAGMA user_version"));
        foreach (var (campo, tabela) in new[] { (p.Contagens.Livros, "book"), (p.Contagens.Marcadores, "bookmark"), (p.Contagens.Destaques, "highlight"), (p.Contagens.Notas, "note") })
        {
            Assert.Equal(campo, PacoteLidoDeFormaIndependente.Escalar(copia, $"SELECT count(*) FROM {tabela}"));
        }

        if (!p.Migrado)
        {
            foreach (var tabela in PacoteLidoDeFormaIndependente.TabelasDeDados)
            {
                Assert.Equal(PacoteLidoDeFormaIndependente.Despejar(vivo, tabela), PacoteLidoDeFormaIndependente.Despejar(copia, tabela));
            }
        }
    }

    // ---------------------------------------------------------------- o caminho feliz

    [Fact]
    public async Task Preparo_de_pacote_bom_deixa_area_identica_a_biblioteca_e_dados_intactos()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        File.WriteAllText(_ambiente.Pastas.ArquivoDeConfiguracao, "{ \"pastaDeBackup\": \"D:\\\\segredo\" }");
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);
        var configAntes = File.ReadAllText(_ambiente.Pastas.ArquivoDeConfiguracao);
        var pacoteAntes = AmbienteDeBackup.Sha256DoArquivo(bom);

        var r = await PrepararAsync(bom);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        var p = r.Valor;
        Assert.StartsWith(_ambiente.Pastas.Temporaria + Path.DirectorySeparatorChar, p.PastaDaArea, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("restauracao-" + p.Id.ToString("N"), Path.GetFileName(p.PastaDaArea));
        Assert.Equal(Path.Combine(p.PastaDaArea, "dados"), p.PastaDeDados);
        Assert.False(p.AreaNaRaizDoApp);
        Assert.Equal(VolumeDoWindows.Identificar(_ambiente.Pastas.Dados), VolumeDoWindows.Identificar(p.PastaDeDados));
        Assert.False(p.Migrado);
        Assert.Equal(RestauracaoDeTeste.Versao, p.VersaoDoEsquemaDoBackup);
        Assert.Equal(RestauracaoDeTeste.Versao, p.VersaoDoEsquemaPreparada);
        Assert.Equal(new ContagensDoBackup(3, p.Contagens.Marcadores, p.Contagens.Destaques, p.Contagens.Notas), p.Contagens);
        Assert.Equal(p.Backup.Contagens, p.Contagens);
        Assert.Equal(p.Contagens, p.Backup.ContagensAtuais);
        Assert.Empty(p.Ausentes);
        Assert.Equal(4, p.Arquivos.Count);
        Assert.True(p.BytesExtraidos > 180_000);
        Assert.Equal(_ambiente.Relogio.Agora, p.PreparadoEm);
        // Intocados: dados\, config.json, o pacote (antes de o teste abrir o banco vivo para comparar, o que em WAL deixa -wal/-shm).
        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
        Assert.Equal(configAntes, File.ReadAllText(_ambiente.Pastas.ArquivoDeConfiguracao));
        Assert.Equal(pacoteAntes, AmbienteDeBackup.Sha256DoArquivo(bom));
        AssertAreaIdenticaAoVivo(p);
        Assert.Equal([p.PastaDaArea], Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        Directory.Delete(p.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task Preparo_de_biblioteca_vazia_e_de_um_livro_funciona()
    {
        var vazio = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        var r0 = await PrepararAsync(vazio.Valor.CaminhoDoArquivo);
        Assert.True(r0.Sucesso, r0.Sucesso ? "" : r0.Erro.Mensagem);
        Assert.Equal(new ContagensDoBackup(0, 0, 0, 0), r0.Valor.Contagens);
        Assert.Single(r0.Valor.Arquivos);
        AssertAreaIdenticaAoVivo(r0.Valor);
        Directory.Delete(r0.Valor.PastaDaArea, recursive: true);

        var livro = await _ambiente.SemearLivroAsync("Unico", 30_000);
        _ambiente.Biblioteca.SemearDependentes(livro);
        _ambiente.Relogio.Agora = _ambiente.Relogio.Agora.AddMinutes(1);
        var um = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        var r1 = await PrepararAsync(um.Valor.CaminhoDoArquivo);
        Assert.True(r1.Sucesso, r1.Sucesso ? "" : r1.Erro.Mensagem);
        Assert.Equal(1, r1.Valor.Contagens.Livros);
        Assert.Equal(2, r1.Valor.Arquivos.Count);
        AssertAreaIdenticaAoVivo(r1.Valor);
        Directory.Delete(r1.Valor.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task Nomes_com_unicode_e_espacos_voltam_para_a_area_com_o_mesmo_nome()
    {
        var nomes = new[] { "relatório de leitura – edição nº 1 ção.pdf", "  Com espacos   .pdf", "日本語の本.pdf", "A" + new string('b', 120) + ".pdf" };
        for (var i = 0; i < nomes.Length; i++)
        {
            _ambiente.Biblioteca.SemearDependentes(await _ambiente.SemearLivroAsync($"L{i}", 20_000, i + 1, nomes[i]));
        }

        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        var r = await PrepararAsync(backup.Valor.CaminhoDoArquivo);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal(5, r.Valor.Arquivos.Count);
        AssertAreaIdenticaAoVivo(r.Valor);
        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task Progresso_e_monotonico_e_passa_pelas_quatro_etapas_com_bytes_reais()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var eventos = new List<ProgressoDaRestauracao>();

        var r = await PrepararAsync(bom, OpcoesPequenas(), progresso: new ProgressoSincrono<ProgressoDaRestauracao>(eventos.Add));

        Assert.True(r.Sucesso);
        Assert.Equal(
            [EtapaDaRestauracao.Inspecionando, EtapaDaRestauracao.VerificandoBanco, EtapaDaRestauracao.Extraindo, EtapaDaRestauracao.Conferindo],
            eventos.Select(e => e.Etapa).Distinct().ToList());
        for (var i = 1; i < eventos.Count; i++)
        {
            Assert.True(eventos[i].Etapa >= eventos[i - 1].Etapa);
            if (eventos[i].Etapa == eventos[i - 1].Etapa)
            {
                Assert.True(eventos[i].Atual >= eventos[i - 1].Atual);
                Assert.True(eventos[i].BytesProcessados >= eventos[i - 1].BytesProcessados);
            }

            Assert.True(eventos[i].BytesProcessados <= Math.Max(eventos[i].BytesTotais, 0));
        }

        var extraindo = eventos.Where(e => e.Etapa == EtapaDaRestauracao.Extraindo).ToList();
        Assert.Equal(3, extraindo[^1].Atual);
        Assert.Equal(3, extraindo[^1].Total);
        Assert.Equal(3 * 60_000, extraindo[^1].BytesTotais);
        Assert.Equal(extraindo[^1].BytesTotais, extraindo[^1].BytesProcessados);
        Assert.True(extraindo.Count > 10, "o progresso deveria ter varios passos");
        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }

    // ---------------------------------------------------------------- esquema

    [Fact]
    public async Task Esquema_mais_antigo_e_migrado_so_na_copia_e_nada_se_perde()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var vivoAntes = AmbienteDeBackup.Sha256DoArquivo(_ambiente.Pastas.ArquivoDoBanco);
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);
        var scripts = RestauracaoDeTeste.ScriptsComVersaoSeguinte();
        var inspecao = await RestauracaoDeTeste.Inspetor(_ambiente, versaoDoApp: RestauracaoDeTeste.Versao + 1).ExecutarAsync(bom, CancellationToken.None);

        var r = await PrepararAsync(bom, scripts: scripts);

        Assert.True(inspecao.Valor.ExigeMigracao);
        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        var p = r.Valor;
        Assert.True(p.Migrado);
        Assert.True(p.Backup.ExigeMigracao);
        Assert.Equal(RestauracaoDeTeste.Versao, p.VersaoDoEsquemaDoBackup);
        Assert.Equal(RestauracaoDeTeste.Versao + 1, p.VersaoDoEsquemaPreparada);
        AssertAreaIdenticaAoVivo(p);
        using (var copia = PacoteLidoDeFormaIndependente.AbrirPuro(Path.Combine(p.PastaDeDados, "alexandria.db"), somenteLeitura: true))
        {
            Assert.Equal(RestauracaoDeTeste.Versao + 1, PacoteLidoDeFormaIndependente.Escalar(copia, "PRAGMA user_version"));
            Assert.Equal(1, PacoteLidoDeFormaIndependente.Escalar(copia, "SELECT count(*) FROM teste_v2"));
            Assert.Equal(Enumerable.Range(1, RestauracaoDeTeste.Versao + 1).Select(v => v.ToString()).ToList(), Colunas(copia, "SELECT version FROM schema_migration ORDER BY version"));
            Assert.Equal("delete", Colunas(copia, "PRAGMA journal_mode").Single());
        }

        // O banco em uso NAO foi migrado nem tocado; o conteudo preservado e o mesmo.
        Assert.Equal(vivoAntes, AmbienteDeBackup.Sha256DoArquivo(_ambiente.Pastas.ArquivoDoBanco));
        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
        using (var vivo = PacoteLidoDeFormaIndependente.AbrirPuro(_ambiente.Pastas.ArquivoDoBanco, somenteLeitura: true))
        using (var copia = PacoteLidoDeFormaIndependente.AbrirPuro(Path.Combine(p.PastaDeDados, "alexandria.db"), somenteLeitura: true))
        {
            Assert.Equal(RestauracaoDeTeste.Versao, PacoteLidoDeFormaIndependente.Escalar(vivo, "PRAGMA user_version"));
            foreach (var tabela in new[] { "book", "book_file", "reading_progress", "bookmark", "highlight", "note", "document_page" })
            {
                Assert.Equal(PacoteLidoDeFormaIndependente.Despejar(vivo, tabela), PacoteLidoDeFormaIndependente.Despejar(copia, tabela));
            }
        }

        Directory.Delete(p.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task Migracao_que_perde_dados_e_recusada_e_a_area_some()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);

        var r = await PrepararAsync(bom, scripts: RestauracaoDeTeste.ScriptsComVersaoSeguinte("DELETE FROM bookmark;"));

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.MigracaoFalhou, r.Erro.Codigo);
        Assert.Contains("contagens", r.Erro.Mensagem, StringComparison.Ordinal);
        AssertNadaSobrou();
    }

    [Fact]
    public async Task Migracao_cujo_script_falha_e_recusada_e_a_area_some()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);

        var r = await PrepararAsync(bom, scripts: RestauracaoDeTeste.ScriptsComVersaoSeguinte("INSERT INTO tabela_que_nao_existe VALUES (1);"));

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.MigracaoFalhou, r.Erro.Codigo);
        Assert.DoesNotContain(_ambiente.Raiz, r.Erro.Mensagem);
        AssertNadaSobrou();
        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
    }

    [Fact]
    public async Task Migracao_que_apaga_a_lista_de_PDFs_e_recusada()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);

        // Apaga o inventario de arquivos mas deixa as contagens: so a comparacao do inventario pega.
        var r = await PrepararAsync(bom, scripts: RestauracaoDeTeste.ScriptsComVersaoSeguinte("UPDATE book_file SET size_bytes = size_bytes + 1;"));

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.MigracaoFalhou, r.Erro.Codigo);
        AssertNadaSobrou();
    }

    [Fact]
    public async Task Esquema_mais_novo_e_recusado_antes_de_extrair_qualquer_byte()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var novo = RestauracaoDeTeste.Reescrever(bom, Path.Combine(_ambiente.Raiz, "novo.alexandria-backup"), manifesto: j => j["versaoEsquema"] = RestauracaoDeTeste.Versao + 4);
        var criados = 0;

        var r = await PrepararAsync(novo, OpcoesPequenas(c =>
        {
            criados++;
            return new FileStream(c, FileMode.CreateNew);
        }));

        Assert.Equal(CodigosDeErro.Restauracao.BackupMaisNovo, r.Erro.Codigo);
        Assert.Equal(0, criados);
        AssertNadaSobrou();
    }

    // ---------------------------------------------------------------- PDFs

    [Fact]
    public async Task Livro_ausente_registrado_no_manifesto_e_aceito_com_aviso_e_o_resto_vem()
    {
        for (var i = 0; i < 3; i++)
        {
            _ambiente.Biblioteca.SemearDependentes(await _ambiente.SemearLivroAsync($"Livro {i}", semente: i + 1));
        }

        var sumido = (await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None))[0];
        File.Delete(_ambiente.Biblioteca.Armazenamento.ResolverCaminho(sumido.ArquivoRelativo).Valor);
        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        var r = await PrepararAsync(backup.Valor.CaminhoDoArquivo);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal([sumido.ArquivoRelativo], r.Valor.Ausentes);
        Assert.Equal(3, r.Valor.Contagens.Livros);
        Assert.Equal(3, r.Valor.Arquivos.Count); // banco + 2 PDFs
        AssertAreaIdenticaAoVivo(r.Valor, [sumido.ArquivoRelativo]);
        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task PDF_divergente_do_hash_do_banco_vem_como_estava_no_backup()
    {
        for (var i = 0; i < 2; i++)
        {
            _ambiente.Biblioteca.SemearDependentes(await _ambiente.SemearLivroAsync($"Livro {i}", semente: i + 1));
        }

        var alterado = (await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None))[0];
        await File.AppendAllTextAsync(_ambiente.Biblioteca.Armazenamento.ResolverCaminho(alterado.ArquivoRelativo).Valor, "bytes a mais");
        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        var r = await PrepararAsync(backup.Valor.CaminhoDoArquivo);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal([alterado.ArquivoRelativo], r.Valor.Backup.Divergentes);
        AssertAreaIdenticaAoVivo(r.Valor);
        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }

    // ---------------------------------------------------------------- espaco, volume e pasta

    [Fact]
    public async Task Pouco_espaco_livre_recusa_antes_de_criar_a_area_ou_extrair()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var criados = 0;
        var opcoes = new OpcoesDoBackup
        {
            ConsultarVolume = _ => new VolumeDoDestino(100_000, "NTFS"), // o pacote precisa de ~190 KB + margem
            CriarArquivoDaExtracao = c =>
            {
                criados++;
                return new FileStream(c, FileMode.CreateNew);
            },
        };

        var r = await PrepararAsync(bom, opcoes);

        Assert.Equal(CodigosDeErro.Restauracao.SemEspaco, r.Erro.Codigo);
        Assert.Equal(CodigosDeErro.MensagemPadrao(CodigosDeErro.Restauracao.SemEspaco), r.Erro.Mensagem);
        Assert.Equal(0, criados);
        var detalhe = r.Erro.ObterDetalhe()!; // T-1: a tela diz "precisa de cerca de X e ha Y livres"
        Assert.Equal(SubcausaDoErro.EspacoInsuficienteParaPrepararRestauracao, detalhe.Subcausa);
        Assert.Equal(100_000, detalhe.BytesLivres);
        Assert.True(detalhe.BytesNecessarios > 100_000);
        AssertNadaSobrou();
    }

    [Fact]
    public async Task Espaco_livre_so_para_o_pacote_mas_sem_a_margem_tambem_recusa()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var total = ZipDeTeste.Ler(bom).Where(e => e.Nome != "manifesto.json").Sum(e => (long)e.Conteudo.Length);

        var sem = await PrepararAsync(bom, new OpcoesDoBackup { ConsultarVolume = _ => new VolumeDoDestino(total + 1000, "NTFS") });
        var com = await PrepararAsync(bom, new OpcoesDoBackup { ConsultarVolume = _ => new VolumeDoDestino(total + 17L * 1024 * 1024, "NTFS") });

        Assert.Equal(CodigosDeErro.Restauracao.SemEspaco, sem.Erro.Codigo);
        Assert.True(com.Sucesso);
        Directory.Delete(com.Valor.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task Migrar_exige_folga_de_mais_uma_copia_do_banco()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var info = ZipDeTeste.Ler(bom);
        var total = info.Where(e => e.Nome != "manifesto.json").Sum(e => (long)e.Conteudo.Length);
        var banco = info.First(e => e.Nome == "alexandria.db").Conteudo.Length;
        var opcoes = new OpcoesDoBackup { ConsultarVolume = _ => new VolumeDoDestino(total + 16L * 1024 * 1024 + banco / 2, "NTFS") };

        var semMigracao = await PrepararAsync(bom, opcoes);
        var comMigracao = await PrepararAsync(bom, opcoes, RestauracaoDeTeste.ScriptsComVersaoSeguinte());

        Assert.True(semMigracao.Sucesso);
        Assert.Equal(CodigosDeErro.Restauracao.SemEspaco, comMigracao.Erro.Codigo);
        Directory.Delete(semMigracao.Valor.PastaDaArea, recursive: true);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(500, false)]
    [InlineData(30_000, false)]
    [InlineData(30_000, true)]
    public async Task Disco_cheio_durante_a_extracao_e_sem_espaco_e_a_area_some(int limite, bool soNosPdfs)
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);

        var r = await PrepararAsync(bom, OpcoesPequenas(c =>
        {
            var arquivo = new FileStream(c, FileMode.CreateNew, FileAccess.Write);
            return soNosPdfs && !c.EndsWith(".pdf", StringComparison.Ordinal) ? arquivo : new FluxoQueEncheODisco(arquivo, limite);
        }));

        Assert.True(r.Falhou, "com tantos bytes de limite o disco deveria encher");
        Assert.Equal(CodigosDeErro.Restauracao.SemEspaco, r.Erro.Codigo);
        var detalhe = r.Erro.ObterDetalhe()!;
        Assert.Equal(SubcausaDoErro.DiscoCheioDuranteAGravacao, detalhe.Subcausa);
        Assert.Null(detalhe.BytesNecessarios); // no meio da gravacao ninguem sabe os numeros
        Assert.Null(detalhe.BytesLivres);
        AssertNadaSobrou();
    }

    [Fact]
    public async Task Temp_em_outro_volume_usa_pasta_irma_de_dados_na_raiz_do_app()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var dados = _ambiente.Pastas.Dados;
        var temp = _ambiente.Pastas.Temporaria;
        var opcoes = new OpcoesDoBackup { IdentificarVolume = c => c.StartsWith(temp, StringComparison.OrdinalIgnoreCase) ? "VOLUME-DO-TEMP" : "VOLUME-DOS-DADOS" };

        var r = await PrepararAsync(bom, opcoes);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.True(r.Valor.AreaNaRaizDoApp);
        Assert.Equal(_ambiente.Pastas.Raiz, Path.GetDirectoryName(r.Valor.PastaDaArea));
        Assert.Equal(Path.GetDirectoryName(dados), Path.GetDirectoryName(r.Valor.PastaDaArea)); // irma de dados\
        Assert.Empty(Directory.GetFileSystemEntries(temp));
        AssertAreaIdenticaAoVivo(r.Valor);
        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task Sem_nenhuma_pasta_no_volume_dos_dados_recusa_sem_criar_nada()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var dados = _ambiente.Pastas.Dados;
        var opcoes = new OpcoesDoBackup { IdentificarVolume = c => c.StartsWith(dados, StringComparison.OrdinalIgnoreCase) ? "VOLUME-DOS-DADOS" : "OUTRO-VOLUME" };
        var antes = RestauracaoDeTeste.Arvore(_ambiente.Raiz);

        var r = await PrepararAsync(bom, opcoes);

        Assert.Equal(CodigosDeErro.Restauracao.FalhaNaArea, r.Erro.Codigo);
        Assert.Contains("mesmo volume", r.Erro.Mensagem, StringComparison.Ordinal);
        RestauracaoDeTeste.AssertIgual(antes, RestauracaoDeTeste.Arvore(_ambiente.Raiz), "a raiz do aplicativo");
        AssertNadaSobrou();
    }

    [Fact]
    public async Task Volume_dos_dados_desconhecido_recusa()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);

        var r = await PrepararAsync(bom, new OpcoesDoBackup { IdentificarVolume = _ => null });

        Assert.Equal(CodigosDeErro.Restauracao.FalhaNaArea, r.Erro.Codigo);
        AssertNadaSobrou();
    }

    [Fact]
    public async Task Dados_atras_de_uma_junction_e_recusado()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var real = Path.Combine(_ambiente.Raiz, "dados-de-verdade");
        Directory.Move(_ambiente.Pastas.Dados, real);
        RestauracaoDeTeste.CriarJunction(_ambiente.Pastas.Dados, real);
        try
        {
            var r = await PrepararAsync(bom);

            Assert.Equal(CodigosDeErro.Restauracao.FalhaNaArea, r.Erro.Codigo);
            AssertNadaSobrou();
        }
        finally
        {
            Directory.Delete(_ambiente.Pastas.Dados); // so a junction
            Directory.Move(real, _ambiente.Pastas.Dados);
        }
    }

    [Fact]
    public void Identificador_de_volume_do_Windows_e_o_mesmo_para_pastas_do_mesmo_disco_e_funciona_para_caminho_inexistente()
    {
        var a = VolumeDoWindows.Identificar(_ambiente.Pastas.Dados);
        var b = VolumeDoWindows.Identificar(_ambiente.Pastas.Temporaria);
        var inexistente = VolumeDoWindows.Identificar(Path.Combine(_ambiente.Raiz, "nao", "existe", "ainda"));

        Assert.NotNull(a);
        Assert.Equal(a, b);
        Assert.Equal(a, inexistente);
        Assert.StartsWith(@"\\?\VOLUME{", a, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pasta_temp_indisponivel_e_falha_tipada_sem_caminho()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        Directory.Delete(_ambiente.Pastas.Temporaria, recursive: true);
        File.WriteAllText(_ambiente.Pastas.Temporaria, "no lugar da pasta");
        try
        {
            var r = await PrepararAsync(bom);

            Assert.Equal(CodigosDeErro.Restauracao.FalhaNaArea, r.Erro.Codigo);
            Assert.DoesNotContain(_ambiente.Raiz, r.Erro.Mensagem);
        }
        finally
        {
            File.Delete(_ambiente.Pastas.Temporaria);
            Directory.CreateDirectory(_ambiente.Pastas.Temporaria);
        }
    }

    // ---------------------------------------------------------------- cancelamento e falha em N pontos

    [Fact]
    public async Task Cancelar_antes_de_comecar_lanca_e_nao_cria_nada()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PrepararAsync(bom, ct: cts.Token));

        AssertNadaSobrou();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancelar_em_QUALQUER_ponto_do_progresso_apaga_a_area_inteira_e_nao_toca_nos_dados(bool comMigracao)
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente, livros: 2, tamanhoDoPdf: 20_000);
        var scripts = comMigracao ? RestauracaoDeTeste.ScriptsComVersaoSeguinte() : null;
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);
        var total = 0;
        var amostra = await PrepararAsync(bom, OpcoesPequenas(), scripts, new ProgressoSincrono<ProgressoDaRestauracao>(_ => total++));
        Directory.Delete(amostra.Valor.PastaDaArea, recursive: true);
        Assert.True(total > 40, $"poucos pontos de progresso para provar o cancelamento: {total}");

        for (var ponto = 1; ponto <= total; ponto++)
        {
            using var cts = new CancellationTokenSource();
            var vistos = 0;
            var alvo = ponto;
            var progresso = new ProgressoSincrono<ProgressoDaRestauracao>(_ =>
            {
                if (++vistos == alvo)
                {
                    cts.Cancel();
                }
            });

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PrepararAsync(bom, OpcoesPequenas(), scripts, progresso, cts.Token));

            AssertNadaSobrou();
        }

        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
        Assert.True((await _ambiente.Banco.VerificarIntegridadeAsync(_ambiente.Pastas.ArquivoDoBanco, CancellationToken.None)).Integro);
    }

    [Fact]
    public async Task Cancelar_no_meio_de_uma_gravacao_apaga_a_area()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente, livros: 2, tamanhoDoPdf: 20_000);
        var contagem = new ContadorDeGravacoes();
        await PrepararAsync(bom, OpcoesPequenas(contagem.Criar()));
        var totalDeGravacoes = contagem.Total;
        foreach (var d in RestauracaoDeTeste.AreasDeRestauracao(_ambiente))
        {
            Directory.Delete(d, recursive: true);
        }

        Assert.True(totalDeGravacoes > 20);
        for (var n = 1; n <= totalDeGravacoes; n += 3)
        {
            using var cts = new CancellationTokenSource();
            var ponto = n;
            var gancho = new ContadorDeGravacoes { AoGravar = i => { if (i == ponto) { cts.Cancel(); } } };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PrepararAsync(bom, OpcoesPequenas(gancho.Criar()), ct: cts.Token));

            AssertNadaSobrou();
        }
    }

    [Fact]
    public async Task Falha_de_gravacao_em_QUALQUER_ponto_e_falha_na_area_e_a_area_some()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente, livros: 2, tamanhoDoPdf: 20_000);
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);
        var contagem = new ContadorDeGravacoes();
        var amostra = await PrepararAsync(bom, OpcoesPequenas(contagem.Criar()));
        Directory.Delete(amostra.Valor.PastaDaArea, recursive: true);
        Assert.True(contagem.Total > 20);

        for (var n = 1; n <= contagem.Total; n++)
        {
            var falha = new ContadorDeGravacoes { FalharNa = n };

            var r = await PrepararAsync(bom, OpcoesPequenas(falha.Criar()));

            Assert.True(r.Falhou, $"a falha na gravacao {n} nao foi notada");
            Assert.Equal(CodigosDeErro.Restauracao.FalhaNaArea, r.Erro.Codigo);
            Assert.DoesNotContain(_ambiente.Raiz, r.Erro.Mensagem);
            AssertNadaSobrou();
        }

        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
    }

    [Fact]
    public async Task Falha_ao_criar_o_arquivo_de_um_livro_tambem_apaga_tudo()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var criados = 0;

        var r = await PrepararAsync(bom, new OpcoesDoBackup
        {
            CriarArquivoDaExtracao = c => ++criados == 3 ? throw new UnauthorizedAccessException("sem permissao (teste)") : new FileStream(c, FileMode.CreateNew),
        });

        Assert.Equal(CodigosDeErro.Restauracao.FalhaNaArea, r.Erro.Codigo);
        Assert.Equal(3, criados);
        AssertNadaSobrou();
    }

    [Fact]
    public async Task Falha_de_leitura_do_pacote_no_meio_da_extracao_e_arquivo_inacessivel()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente, livros: 2, tamanhoDoPdf: 40_000);
        var criados = 0;
        var pacoteSumiu = false;

        // O pacote "some" (disco USB desconectado) depois de a inspecao ter lido o diretorio central e o manifesto e do banco ter sido extraido.
        var r = await PrepararAsync(bom, new OpcoesDoBackup
        {
            TamanhoDoBuffer = 4096,
            AbrirPacote = c => new FluxoQueFalhaNaLeitura(new FileStream(c, FileMode.Open, FileAccess.Read, FileShare.Read), () => pacoteSumiu),
            CriarArquivoDaExtracao = c =>
            {
                pacoteSumiu = ++criados >= 2;
                return new FileStream(c, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            },
        });

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.ArquivoInacessivel, r.Erro.Codigo);
        Assert.DoesNotContain(_ambiente.Raiz, r.Erro.Mensagem);
        AssertNadaSobrou();
    }

    // ---------------------------------------------------------------- concorrencia

    [Fact]
    public async Task Preparo_enquanto_o_app_grava_no_banco_vivo_nao_atrapalha_nenhum_dos_dois()
    {
        for (var i = 0; i < 3; i++)
        {
            var origem = Path.Combine(_ambiente.Biblioteca.Disco.Origens, $"g{i}.pdf");
            AmbienteDeBackup.EscreverPdfSintetico(origem, 12L * 1024 * 1024, semente: i + 1);
            _ambiente.Biblioteca.SemearDependentes(await _ambiente.SemearLivroDeArquivoAsync(origem, $"Livro {i}", $"g{i}.pdf"));
            File.Delete(origem);
        }

        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        var livroDoEscritor = (await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None))[0];
        var parar = false;
        var commits = 0;
        var piorEspera = 0.0;
        Exception? falhaDoEscritor = null;
        var escritor = Task.Run(() =>
        {
            try
            {
                for (var i = 1; !Volatile.Read(ref parar); i++)
                {
                    var inicio = Stopwatch.GetTimestamp();
                    using var c = _ambiente.Biblioteca.AbrirBanco();
                    using (var tx = c.IniciarEscrita())
                    {
                        var id = livroDoEscritor.Id.ToString();
                        Semente.Marcador(c, id, 1000 + i);
                        Semente.Nota(c, id, 1000 + i, Semente.Destaque(c, id, 1000 + i));
                        tx.Confirmar();
                    }

                    piorEspera = Math.Max(piorEspera, Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
                    Interlocked.Increment(ref commits);
                }
            }
            catch (Exception e)
            {
                falhaDoEscritor = e;
            }
        });
        await Task.Delay(100);
        var commitsAntes = Volatile.Read(ref commits);

        // Segura o preparo no meio da extracao ate o escritor ter gravado varias vezes: a sobreposicao e garantida, nao questao de sorte.
        var opcoes = new OpcoesDoBackup
        {
            CriarArquivoDaExtracao = c =>
            {
                SpinWait.SpinUntil(() => Volatile.Read(ref commits) - commitsAntes >= 5, TimeSpan.FromSeconds(20));
                return new FileStream(c, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            },
        };
        var r = await PrepararAsync(backup.Valor.CaminhoDoArquivo, opcoes);
        var commitsDurante = Volatile.Read(ref commits) - commitsAntes;
        Volatile.Write(ref parar, true);
        await escritor;

        Assert.Null(falhaDoEscritor);
        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.True(commitsDurante > 3, $"o escritor so gravou {commitsDurante} vezes durante o preparo");
        Assert.True(piorEspera < 2000, $"uma gravacao esperou {piorEspera:F0} ms");
        // A area e o instante do BACKUP, nao o do banco vivo (que cresceu).
        Assert.Equal(3, r.Valor.Contagens.Livros);
        Assert.Equal(backup.Valor.Contagens, r.Valor.Contagens);
        Assert.True(r.Valor.Backup.ContagensAtuais!.Marcadores >= r.Valor.Contagens.Marcadores);
        using (var copia = PacoteLidoDeFormaIndependente.AbrirPuro(Path.Combine(r.Valor.PastaDeDados, "alexandria.db"), somenteLeitura: true))
        {
            Assert.Equal("ok", Colunas(copia, "PRAGMA integrity_check").Single());
        }

        Assert.True((await _ambiente.Banco.VerificarIntegridadeAsync(_ambiente.Pastas.ArquivoDoBanco, CancellationToken.None)).Integro);
        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task Dois_preparos_ao_mesmo_tempo_usam_areas_distintas_e_nao_se_atrapalham()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);

        var a = PrepararAsync(bom);
        var b = PrepararAsync(bom);
        var c = PrepararAsync(bom);
        var todos = await Task.WhenAll(a, b, c);

        Assert.All(todos, r => Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem));
        Assert.Equal(3, todos.Select(r => r.Valor.Id).Distinct().Count());
        Assert.Equal(3, todos.Select(r => r.Valor.PastaDaArea).Distinct().Count());
        Assert.Equal(3, Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria).Length);
        foreach (var r in todos)
        {
            AssertAreaIdenticaAoVivo(r.Valor);
        }

        foreach (var r in todos)
        {
            Directory.Delete(r.Valor.PastaDaArea, recursive: true);
        }
    }

    [Fact]
    public async Task Cancelar_um_preparo_nao_toca_na_area_do_outro_que_esta_em_andamento_nem_a_varredura_de_orfas()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente, livros: 3, tamanhoDoPdf: 200_000);
        var emAndamento = new TaskCompletionSource();
        var seguir = new TaskCompletionSource();
        var opcoesDoOutro = new OpcoesDoBackup
        {
            CriarArquivoDaExtracao = c =>
            {
                emAndamento.TrySetResult();
                seguir.Task.Wait(TimeSpan.FromSeconds(30)); // segura o primeiro preparo no meio da extracao
                return new FileStream(c, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            },
        };
        var outro = PrepararAsync(bom, opcoesDoOutro);
        await emAndamento.Task;
        Assert.Single(RestauracaoDeTeste.AreasDeRestauracao(_ambiente));
        // Dez horas depois (relogio do teste): so o marcador em uso protege a area do primeiro da varredura do segundo.
        _ambiente.Relogio.Agora = _ambiente.Relogio.Agora.AddHours(10);
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            PrepararAsync(bom, progresso: new ProgressoSincrono<ProgressoDaRestauracao>(p =>
            {
                if (p.Etapa == EtapaDaRestauracao.Extraindo)
                {
                    cts.Cancel();
                }
            }), ct: cts.Token));
        Assert.Single(RestauracaoDeTeste.AreasDeRestauracao(_ambiente)); // so a do primeiro continua la

        seguir.SetResult();
        var r = await outro;
        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        AssertAreaIdenticaAoVivo(r.Valor);
        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }

    // ---------------------------------------------------------------- areas orfas

    private static readonly string[] Hexa = ["0123456789abcdef0123456789abcdef", "fedcba9876543210fedcba9876543210", "aaaaaaaaaaaaaaaabbbbbbbbbbbbbbbb", "11111111111111112222222222222222", "33333333333333334444444444444444", "55555555555555556666666666666666"];

    private string CriarAreaOrfa(string pasta, string hexa, TimeSpan idade, bool marcador = false, bool diario = false, bool extra = false, string? nome = null)
    {
        var area = Path.Combine(pasta, nome ?? "restauracao-" + hexa);
        Directory.CreateDirectory(Path.Combine(area, "dados", "livros", "x"));
        File.WriteAllText(Path.Combine(area, "dados", "alexandria.db"), "banco incompleto");
        File.WriteAllText(Path.Combine(area, "dados", "livros", "x", "a.pdf"), "pdf incompleto");
        if (marcador)
        {
            File.WriteAllText(Path.Combine(area, PrepararRestauracao.NomeDoMarcadorDeUso), "");
        }

        if (diario)
        {
            File.WriteAllText(Path.Combine(area, PrepararRestauracao.NomeDoDiario), "{\"estado\":\"pronto-para-trocar\"}");
        }

        if (extra)
        {
            File.WriteAllText(Path.Combine(area, "anotacoes-do-usuario.txt"), "nao e meu");
        }

        var quando = _ambiente.Relogio.Agora.UtcDateTime - idade;
        foreach (var item in Directory.EnumerateFileSystemEntries(area, "*", SearchOption.AllDirectories).OrderByDescending(p => p.Length))
        {
            if (Directory.Exists(item))
            {
                Directory.SetLastWriteTimeUtc(item, quando);
            }
            else
            {
                File.SetLastWriteTimeUtc(item, quando);
            }
        }

        Directory.SetLastWriteTimeUtc(area, quando);
        return area;
    }

    [Fact]
    public void Area_orfa_antiga_sem_diario_e_removida_em_temp_e_na_raiz_e_o_resto_fica()
    {
        var velha = TimeSpan.FromHours(3);
        var temp = _ambiente.Pastas.Temporaria;
        var raiz = _ambiente.Pastas.Raiz;
        var removiveis = new[]
        {
            CriarAreaOrfa(temp, Hexa[0], velha),
            CriarAreaOrfa(temp, Hexa[1], velha, marcador: true), // marcador deixado por uma execucao morta (ninguem o tem aberto)
            CriarAreaOrfa(raiz, Hexa[2], velha),
        };
        var intocaveis = new[]
        {
            CriarAreaOrfa(temp, Hexa[3], velha, diario: true), // E6-4 decide sobre as que tem diario
            CriarAreaOrfa(temp, Hexa[4], TimeSpan.FromMinutes(20)), // recente: pode ser uma execucao em andamento
            CriarAreaOrfa(temp, Hexa[5], velha, extra: true), // tem coisa que o app nao criou
            CriarAreaOrfa(temp, "", velha, nome: "restauracao-nao-e-guid"),
            CriarAreaOrfa(temp, "", velha, nome: "restauracao-AAAAAAAAAAAAAAAACCCCCCCCCCCCCCCC"),
            CriarAreaOrfa(temp, "", velha, nome: "restauracao-0123456789abcdef0123456789abcdef0"),
            CriarAreaOrfa(temp, "", velha, nome: "backup-" + Hexa[0]),
            CriarAreaOrfa(raiz, "", velha, nome: "minha-restauracao-" + Hexa[0]),
        };
        File.WriteAllText(Path.Combine(temp, "restauracao-" + Hexa[0] + ".txt"), "arquivo, nao pasta");
        var marcadorDoDiario = RestauracaoDeTeste.Arvore(intocaveis[0]);

        var removidas = RestauracaoDeTeste.Preparar(_ambiente).LimparAreasOrfas();

        Assert.Equal(3, removidas);
        Assert.All(removiveis, a => Assert.False(Directory.Exists(a), a));
        Assert.All(intocaveis, a => Assert.True(Directory.Exists(a), a));
        RestauracaoDeTeste.AssertIgual(marcadorDoDiario, RestauracaoDeTeste.Arvore(intocaveis[0]), "a area com diario");
        Assert.True(File.Exists(Path.Combine(temp, "restauracao-" + Hexa[0] + ".txt")));
        Assert.True(Directory.Exists(_ambiente.Pastas.Dados));
    }

    [Fact]
    public async Task Area_com_marcador_aberto_por_outra_execucao_nao_e_removida_nem_com_a_idade_vencida()
    {
        var area = CriarAreaOrfa(_ambiente.Pastas.Temporaria, Hexa[0], TimeSpan.FromHours(5), marcador: true);
        using var emUso = new FileStream(Path.Combine(area, PrepararRestauracao.NomeDoMarcadorDeUso), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var removidas = RestauracaoDeTeste.Preparar(_ambiente).LimparAreasOrfas();

        Assert.Equal(0, removidas);
        Assert.True(Directory.Exists(area));
        emUso.Dispose();
        Assert.Equal(1, RestauracaoDeTeste.Preparar(_ambiente).LimparAreasOrfas());
        await Task.CompletedTask;
    }

    [Fact]
    public void Junction_com_nome_de_area_orfa_nunca_e_seguida_e_o_alvo_fica_intacto()
    {
        var fora = CriarAreaOrfa(_ambiente.Raiz, "", TimeSpan.FromHours(9), nome: "fora-do-app");
        var antes = RestauracaoDeTeste.Arvore(fora);
        var link = Path.Combine(_ambiente.Pastas.Temporaria, "restauracao-" + Hexa[0]);
        RestauracaoDeTeste.CriarJunction(link, fora);
        try
        {
            var removidas = RestauracaoDeTeste.Preparar(_ambiente).LimparAreasOrfas();

            Assert.Equal(0, removidas);
            Assert.True(Directory.Exists(link));
            RestauracaoDeTeste.AssertIgual(antes, RestauracaoDeTeste.Arvore(fora), "o alvo da junction");
        }
        finally
        {
            Directory.Delete(link); // so a junction
        }
    }

    [Fact]
    public async Task Preparar_varre_as_orfas_antigas_ao_iniciar_mas_nao_a_propria_area()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var orfa = CriarAreaOrfa(_ambiente.Pastas.Temporaria, Hexa[0], TimeSpan.FromHours(2));
        var comDiario = CriarAreaOrfa(_ambiente.Pastas.Temporaria, Hexa[1], TimeSpan.FromHours(2), diario: true);

        var r = await PrepararAsync(bom);

        Assert.True(r.Sucesso);
        Assert.False(Directory.Exists(orfa));
        Assert.True(Directory.Exists(comDiario));
        Assert.True(Directory.Exists(r.Valor.PastaDaArea));
        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }
}

/// <summary>Pacote que "some" quando o teste manda: o disco do backup foi desconectado no meio da extracao.</summary>
internal sealed class FluxoQueFalhaNaLeitura : Stream
{
    private readonly Stream _interno;
    private readonly Func<bool> _falhar;

    public FluxoQueFalhaNaLeitura(Stream interno, Func<bool> falhar)
    {
        _interno = interno;
        _falhar = falhar;
    }

    public override bool CanRead => true;

    public override bool CanSeek => _interno.CanSeek;

    public override bool CanWrite => false;

    public override long Length => _interno.Length;

    public override long Position
    {
        get => _interno.Position;
        set => _interno.Position = value;
    }

    public override void Flush() => _interno.Flush();

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (_falhar())
        {
            throw new IOException("o disco do backup foi desconectado (teste)");
        }

        return _interno.Read(buffer);
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromResult(Read(buffer.Span));

    public override long Seek(long offset, SeekOrigin origin) => _interno.Seek(offset, origin);

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _interno.Dispose();
        }

        base.Dispose(disposing);
    }
}
