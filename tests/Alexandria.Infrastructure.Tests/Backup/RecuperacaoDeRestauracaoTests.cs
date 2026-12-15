using System.Text;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>O modelo (uma biblioteca, um backup e a restauracao agendada) e criado uma vez por classe; cada teste mexe numa copia.</summary>
public sealed class ModeloDeRestauracaoFixture : IAsyncLifetime
{
    internal CenarioDeRestauracao Cenario { get; private set; } = null!;

    public async Task InitializeAsync() => Cenario = await CenarioDeRestauracao.CriarAsync();

    public Task DisposeAsync()
    {
        Cenario.Dispose();
        return Task.CompletedTask;
    }
}

/// <summary>
/// A rotina de recuperacao sobre disco de verdade: cada estado do diario x cada disposicao das pastas, adulteracao da area, diario
/// forjado, falhas de renomeacao (em uso, disco cheio), reversao, outra instancia viva e idempotencia. Nenhum teste toca em
/// %LocalAppData%: tudo roda em copias numa pasta temporaria.
/// </summary>
public sealed class RecuperacaoDeRestauracaoTests : IClassFixture<ModeloDeRestauracaoFixture>
{
    private readonly CenarioDeRestauracao _modelo;

    public RecuperacaoDeRestauracaoTests(ModeloDeRestauracaoFixture fixture) => _modelo = fixture.Cenario;

    // ---------------------------------------------------------------- auxiliares

    private void AssertNova(RaizClonada r) => CenarioDeRestauracao.AssertArvore(_modelo.Nova, r.ArvoreDosDados(), "dados (esperada: a biblioteca restaurada)");

    private void AssertAntiga(RaizClonada r) => CenarioDeRestauracao.AssertArvore(_modelo.Antiga, r.ArvoreDosDados(), "dados (esperada: a biblioteca anterior)");

    private static void AssertSemSobras(RaizClonada r) => Assert.Empty(r.Sobras());

    private static string UmPdfDaArea(RaizClonada r) => Directory.EnumerateFiles(r.AreaDados, "*.pdf", SearchOption.AllDirectories).Order().First();

    private static void AlterarUmByte(string arquivo)
    {
        using var f = new FileStream(arquivo, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        f.Position = f.Length / 2;
        var b = f.ReadByte();
        f.Position = f.Length / 2;
        f.WriteByte((byte)(b ^ 0xFF));
    }

    private static void AssertErro(ResultadoDaRecuperacao resultado, CodigoErro esperado)
    {
        Assert.NotNull(resultado.Erro);
        Assert.Equal(esperado, resultado.Erro!.Value.Codigo);
        Assert.DoesNotContain(@":\", resultado.Erro.Value.Mensagem);
    }

    private static List<string> BancoAbre(string arquivoDoBanco)
    {
        using var c = new FabricaDeConexaoSqlite(arquivoDoBanco).Abrir();
        var problemas = new List<string>();
        problemas.AddRange(VerificadorDeBanco.QuickCheck(c));
        problemas.AddRange(VerificadorDeBanco.ChavesEstrangeiras(c));
        return problemas;
    }

    private static int Livros(string arquivoDoBanco)
    {
        using var c = new FabricaDeConexaoSqlite(arquivoDoBanco).Abrir();
        return (int)PacoteLidoDeFormaIndependente.Escalar(c, "SELECT count(*) FROM book");
    }

    // ---------------------------------------------------------------- o caminho feliz

    [Fact]
    public void A_raiz_dos_testes_esta_sob_a_pasta_temporaria_e_nunca_e_a_biblioteca_real()
    {
        using var r = _modelo.Clonar();

        var temporaria = Path.GetFullPath(Path.GetTempPath());
        var real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ALEXANDRIA");
        Assert.StartsWith(temporaria, r.Pastas.Raiz, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(temporaria, _modelo.Pastas.Raiz, StringComparison.OrdinalIgnoreCase);
        Assert.False(r.Pastas.Raiz.StartsWith(real, StringComparison.OrdinalIgnoreCase));
        Assert.False(_modelo.Pastas.Raiz.StartsWith(real, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Pronto_para_trocar_troca_confere_apaga_tudo_e_a_biblioteca_nova_abre()
    {
        using var r = _modelo.Clonar();
        var config = File.ReadAllText(r.Pastas.ArquivoDeConfiguracao);
        var logs = RestauracaoDeTeste.Arvore(r.Pastas.Logs);

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.Restaurado, resultado.Desfecho);
        Assert.Equal(_modelo.Id, resultado.Id);
        Assert.Equal(_modelo.ContagensDaNova.Livros, resultado.LivrosRestaurados);
        Assert.Equal(_modelo.ContagensDaNova, resultado.Contagens);
        Assert.Equal(_modelo.Agendada.NomeDoBackup, resultado.NomeDoBackup);
        Assert.Null(resultado.Erro);
        Assert.True(resultado.PodeAbrir);
        AssertNova(r);
        AssertSemSobras(r);
        Assert.Empty(Directory.GetFileSystemEntries(r.Pastas.Temporaria));
        Assert.Equal(config, File.ReadAllText(r.Pastas.ArquivoDeConfiguracao));
        CenarioDeRestauracao.AssertArvore(logs, RestauracaoDeTeste.Arvore(r.Pastas.Logs), "logs");
        Assert.Empty(BancoAbre(r.Pastas.ArquivoDoBanco));
        Assert.Equal(_modelo.ContagensDaNova.Livros, Livros(r.Pastas.ArquivoDoBanco));
        Assert.NotEqual(_modelo.ContagensDaAntiga.Livros, Livros(r.Pastas.ArquivoDoBanco));
    }

    [Fact]
    public void Rodar_a_recuperacao_duas_vezes_da_o_mesmo_resultado()
    {
        using var r = _modelo.Clonar();
        r.Recuperar();
        var depoisDaPrimeira = r.ArvoreDeTudo();

        var segunda = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, segunda.Desfecho);
        CenarioDeRestauracao.AssertArvore(depoisDaPrimeira, r.ArvoreDeTudo(), "raiz do app depois da segunda recuperacao");
        AssertNova(r);
    }

    [Fact]
    public void O_registro_nao_tem_caminho_do_usuario()
    {
        using var r = _modelo.Clonar();

        var texto = string.Join("\n", r.Recuperar().EventosOuVazio.Select(e => e.Texto));

        Assert.NotEmpty(texto);
        Assert.DoesNotContain(r.Raiz, texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetTempPath().TrimEnd('\\'), texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@":\", texto);
        if (Environment.UserName.Length >= 4)
        {
            Assert.DoesNotContain(Environment.UserName, texto, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(".pdf", texto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Revalidacao da area", texto);
    }

    [Fact]
    public async Task A_area_na_raiz_do_app_quando_temp_esta_em_outro_volume_tambem_troca()
    {
        using var modelo = await CenarioDeRestauracao.CriarAsync(areaNaRaiz: true);
        using var r = modelo.Clonar();
        Assert.True(Directory.Exists(Path.Combine(r.Pastas.Raiz, "restauracao-" + modelo.Id.ToString("N"))));

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.Restaurado, resultado.Desfecho);
        CenarioDeRestauracao.AssertArvore(modelo.Nova, r.ArvoreDosDados(), "dados");
        AssertSemSobras(r);
    }

    // ---------------------------------------------------------------- cada estado x cada disposicao do disco

    public static TheoryData<string, string, DesfechoDaRecuperacao, string> Cenas => new()
    {
        { "ProntoParaTrocar", "Inicio", DesfechoDaRecuperacao.Restaurado, "nova" },
        { "Trocando", "Inicio", DesfechoDaRecuperacao.Restaurado, "nova" },   // antes da 1a renomeacao
        { "Trocando", "Entre", DesfechoDaRecuperacao.Restaurado, "nova" },    // entre as duas
        { "Trocando", "Depois", DesfechoDaRecuperacao.Restaurado, "nova" },   // depois da 2a
        { "Trocado", "Depois", DesfechoDaRecuperacao.Restaurado, "nova" },
        { "Concluido", "Depois", DesfechoDaRecuperacao.Restaurado, "nova" },
        { "Concluido", "Limpo", DesfechoDaRecuperacao.Restaurado, "nova" },
        { "Revertendo", "Depois", DesfechoDaRecuperacao.NaoRestaurado, "antiga" },
        { "Revertendo", "Entre", DesfechoDaRecuperacao.NaoRestaurado, "antiga" },
        { "Revertendo", "Desfeito", DesfechoDaRecuperacao.NaoRestaurado, "antiga" },
        { "Falhou", "Desfeito", DesfechoDaRecuperacao.NaoRestaurado, "antiga" },
        { "Falhou", "Entre", DesfechoDaRecuperacao.NaoRestaurado, "antiga" },
        { "Preparando", "Inicio", DesfechoDaRecuperacao.NaoRestaurado, "antiga" },
        { "Trocando", "Desfeito", DesfechoDaRecuperacao.NaoRestaurado, "antiga" },   // a area sumiu antes de trocar
        { "ProntoParaTrocar", "Desfeito", DesfechoDaRecuperacao.NaoRestaurado, "antiga" },
    };

    [Theory]
    [MemberData(nameof(Cenas))]
    public void Cada_estado_do_diario_em_cada_situacao_do_disco_termina_no_banco_novo_ou_no_antigo_completos(
        string estado, string disposicao, DesfechoDaRecuperacao desfecho, string fim)
    {
        using var r = _modelo.Clonar().Montar(Enum.Parse<EstadoDoDiario>(estado), Enum.Parse<Disposicao>(disposicao));

        var resultado = r.Recuperar();

        Assert.Equal(desfecho, resultado.Desfecho);
        if (fim == "nova")
        {
            AssertNova(r);
        }
        else
        {
            AssertAntiga(r);
        }

        AssertSemSobras(r);
        Assert.Empty(BancoAbre(r.Pastas.ArquivoDoBanco));
        Assert.True(resultado.PodeAbrir);

        // idempotente: depois de terminar, nada mais a fazer e nada muda
        var depois = r.ArvoreDeTudo();
        Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, r.Recuperar().Desfecho);
        CenarioDeRestauracao.AssertArvore(depois, r.ArvoreDeTudo(), "raiz do app na segunda recuperacao");
    }

    public static TheoryData<string, string> Ambiguas => new()
    {
        { "ProntoParaTrocar", "Entre" },   // pronto com dados ausente: o write-ahead foi violado
        { "Trocado", "Inicio" },
        { "Trocado", "Entre" },
        { "Concluido", "Inicio" },
        { "Concluido", "Entre" },
    };

    [Theory]
    [MemberData(nameof(Ambiguas))]
    public void Combinacao_impossivel_ou_ambigua_nao_apaga_nem_renomeia_nada(string estado, string disposicao)
    {
        using var r = _modelo.Clonar().Montar(Enum.Parse<EstadoDoDiario>(estado), Enum.Parse<Disposicao>(disposicao));
        var antes = r.ArvoreDeTudo();

        var resultado = r.Recuperar();

        CenarioDeRestauracao.AssertArvore(antes, r.ArvoreDeTudo(), "raiz do app (estado ambiguo)");
        Assert.NotNull(resultado.Erro);
        Assert.Equal(Directory.Exists(r.Pastas.Dados) ? DesfechoDaRecuperacao.NaoRestaurado : DesfechoDaRecuperacao.DadosIrrecuperaveis, resultado.Desfecho);
        Assert.Equal(Directory.Exists(r.Pastas.Dados), resultado.PodeAbrir);
    }

    [Fact]
    public void Pronto_para_trocar_com_dados_anterior_e_sem_area_cancela_e_preserva_as_duas_pastas()
    {
        using var r = _modelo.Clonar().Montar(EstadoDoDiario.ProntoParaTrocar, Disposicao.Depois);
        var nova = r.ArvoreDosDados();
        var anterior = RestauracaoDeTeste.Arvore(r.Anterior);

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.AnteriorPendente);
        CenarioDeRestauracao.AssertArvore(nova, r.ArvoreDosDados(), "dados");
        CenarioDeRestauracao.AssertArvore(anterior, RestauracaoDeTeste.Arvore(r.Anterior), "dados.anterior");
    }

    [Fact]
    public void Trocando_com_a_nova_em_dados_e_sem_area_nem_copia_anterior_cancela_sem_tocar_em_dados()
    {
        using var r = _modelo.Clonar().Montar(EstadoDoDiario.Trocando, Disposicao.Limpo);

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.AreaAlterada);
        AssertNova(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Dados_ausente_sem_dados_anterior_e_irrecuperavel_e_nada_e_criado_nem_apagado()
    {
        using var r = _modelo.Clonar();
        r.Montar(EstadoDoDiario.Trocando, Disposicao.Entre);
        Directory.Delete(r.Anterior, recursive: true); // a copia anterior sumiu: dados ausente E dados.anterior ausente
        var antes = r.ArvoreDeTudo();

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.DadosIrrecuperaveis, resultado.Desfecho);
        Assert.False(resultado.PodeAbrir);
        AssertErro(resultado, CodigosDeErro.Restauracao.DadosIrrecuperaveis);
        Assert.False(Directory.Exists(r.Pastas.Dados));
        CenarioDeRestauracao.AssertArvore(antes, r.ArvoreDeTudo(), "raiz do app");
    }

    // ---------------------------------------------------------------- area adulterada

    public static TheoryData<string> Adulteracoes => new()
    {
        "byte-do-banco", "byte-de-pdf", "pdf-a-mais", "arquivo-estranho", "wal", "pdf-removido", "pdf-maior", "banco-removido", "diretorio-so",
    };

    [Theory]
    [MemberData(nameof(Adulteracoes))]
    public void Area_adulterada_depois_do_diario_nao_troca_e_dados_fica_intacto(string adulteracao)
    {
        using var r = _modelo.Clonar();
        switch (adulteracao)
        {
            case "byte-do-banco": AlterarUmByte(Path.Combine(r.AreaDados, "alexandria.db")); break;
            case "byte-de-pdf": AlterarUmByte(UmPdfDaArea(r)); break;
            case "pdf-a-mais":
                Directory.CreateDirectory(Path.Combine(r.AreaDados, "livros", Guid.NewGuid().ToString("D")));
                File.WriteAllBytes(Path.Combine(Directory.GetDirectories(Path.Combine(r.AreaDados, "livros")).Last(), "extra.pdf"), [1, 2, 3]);
                break;
            case "arquivo-estranho": File.WriteAllText(Path.Combine(r.AreaDados, "config.json"), "{}"); break;
            case "wal": File.WriteAllText(Path.Combine(r.AreaDados, "alexandria.db-wal"), "x"); break;
            case "pdf-removido": File.Delete(UmPdfDaArea(r)); break;
            case "pdf-maior": File.AppendAllText(UmPdfDaArea(r), "x"); break;
            case "banco-removido": File.Delete(Path.Combine(r.AreaDados, "alexandria.db")); break;
            case "diretorio-so": Directory.Delete(r.AreaDados, recursive: true); break;
        }

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.AreaAlterada);
        AssertAntiga(r);
        AssertSemSobras(r);
        Assert.Empty(Directory.GetFileSystemEntries(r.Pastas.Temporaria));
    }

    [Fact]
    public void Atalho_dentro_da_area_nao_troca_e_apagar_a_area_nao_segue_o_atalho()
    {
        using var r = _modelo.Clonar();
        using var fora = new RaizTemporaria();
        Directory.CreateDirectory(fora.Caminho);
        var sentinela = Path.Combine(fora.Caminho, "nao-apagar.txt");
        File.WriteAllText(sentinela, "intacto");
        RestauracaoDeTeste.CriarJunction(Path.Combine(r.AreaDados, "livros", "atalho"), fora.Caminho);

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.AreaAlterada);
        AssertAntiga(r);
        Assert.Equal("intacto", File.ReadAllText(sentinela));
    }

    [Fact]
    public void Acima_do_limite_de_hash_dos_pdfs_so_o_tamanho_e_conferido_e_o_banco_sempre_tem_hash()
    {
        var opcoes = new Func<RaizClonada, OpcoesDaRecuperacao>(r => new OpcoesDaRecuperacao { Esperar = _ => { }, LimiteDeHashDosPdfsEmBytes = 0, IdentificarVolume = _modelo.IdentificarVolume });

        using (var tamanho = _modelo.Clonar())
        {
            File.AppendAllText(UmPdfDaArea(tamanho), "x");
            Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, tamanho.Recuperar(opcoes(tamanho)).Desfecho); // tamanho mudou: pego
            AssertAntiga(tamanho);
        }

        using (var banco = _modelo.Clonar())
        {
            AlterarUmByte(Path.Combine(banco.AreaDados, "alexandria.db"));
            Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, banco.Recuperar(opcoes(banco)).Desfecho); // banco: hash sempre
            AssertAntiga(banco);
        }

        using (var normal = _modelo.Clonar())
        {
            var resultado = normal.Recuperar(opcoes(normal));
            Assert.Equal(DesfechoDaRecuperacao.Restaurado, resultado.Desfecho);
            Assert.Contains(resultado.EventosOuVazio, e => e.Texto.Contains("pdfs por hash=nao", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Area_em_outro_volume_que_dados_nao_troca()
    {
        using var r = _modelo.Clonar();
        var opcoes = new OpcoesDaRecuperacao
        {
            Esperar = _ => { },
            IdentificarVolume = caminho => caminho.Contains("restauracao-", StringComparison.OrdinalIgnoreCase) ? "OUTRO-VOLUME" : "VOLUME-DOS-DADOS",
        };

        var resultado = r.Recuperar(opcoes);

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.AreaAlterada);
        AssertAntiga(r);
        AssertSemSobras(r);
    }

    // ---------------------------------------------------------------- diario ruim

    public static TheoryData<string> DiariosRuins => new()
    {
        "vazio", "truncado", "json-invalido", "versao-desconhecida", "caminho-absoluto", "caminho-unc", "caminho-com-ponto-ponto",
        "id-nao-guid", "estado-desconhecido", "outro-id", "bytes-nulos", "um-byte-alterado",
    };

    private static void EscreverDiarioRuim(RaizClonada r, string tipo)
    {
        var bom = File.ReadAllText(r.Diario, Encoding.UTF8);
        var id = r.Modelo.Id.ToString("N");
        var texto = tipo switch
        {
            "vazio" => "",
            "truncado" => bom[..(bom.Length / 2)],
            "json-invalido" => "{ isto nao e json",
            "versao-desconhecida" => bom.Replace("\"versao\": 1", "\"versao\": 7"),
            "caminho-absoluto" => bom.Replace("\"area\": \"temp/restauracao-" + id + "\"", "\"area\": \"C:\\\\Windows\\\\System32\""),
            "caminho-unc" => bom.Replace("\"dadosAtuais\": \"dados\"", "\"dadosAtuais\": \"\\\\\\\\servidor\\\\x\""),
            "caminho-com-ponto-ponto" => bom.Replace("\"dadosAnteriores\": \"dados.anterior\"", "\"dadosAnteriores\": \"..\\\\..\\\\fora\""),
            "id-nao-guid" => bom.Replace("\"id\": \"" + id + "\"", "\"id\": \"../../fora\""),
            "estado-desconhecido" => bom.Replace("\"pronto-para-trocar\"", "\"apagando-tudo\""),
            "outro-id" => bom.Replace("\"id\": \"" + id + "\"", "\"id\": \"" + Guid.NewGuid().ToString("N") + "\""),
            "bytes-nulos" => new string('\0', 300),
            "um-byte-alterado" => bom.Replace("\"livros\": ", "\"livros\": 1"),
            _ => throw new ArgumentException(tipo),
        };
        Assert.NotEqual(bom, texto);
        File.WriteAllText(r.Diario, texto, new UTF8Encoding(false));
    }

    [Theory]
    [MemberData(nameof(DiariosRuins))]
    public void Diario_ilegivel_ou_forjado_nao_troca_nada_e_dados_fica_intacto(string tipo)
    {
        using var r = _modelo.Clonar();
        using var fora = new RaizTemporaria();
        Directory.CreateDirectory(fora.Caminho);
        File.WriteAllText(Path.Combine(fora.Caminho, "vitima.txt"), "intacta");
        EscreverDiarioRuim(r, tipo);

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.DiarioInvalido);
        AssertAntiga(r);
        AssertSemSobras(r); // dados presente e sem copia anterior: a area nao serve a ninguem e e apagada
        Assert.Equal("intacta", File.ReadAllText(Path.Combine(fora.Caminho, "vitima.txt")));
        Assert.Empty(BancoAbre(r.Pastas.ArquivoDoBanco));
    }

    [Fact]
    public void Diario_copiado_de_outra_raiz_ou_de_outra_pasta_e_recusado()
    {
        using var r = _modelo.Clonar();
        // O diario valido de OUTRA restauracao (outro guid) colocado nesta area.
        var outroId = Guid.NewGuid();
        var estranho = r.LerDiario() with { Id = outroId, Area = DiarioDaRestauracao.AreaEsperada(outroId, naRaizDoApp: false) };
        File.WriteAllBytes(r.Diario, ArquivoDoDiario.Serializar(estranho));

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.DiarioInvalido);
        AssertAntiga(r);
    }

    [Fact]
    public void Diario_ilegivel_com_dados_e_dados_anterior_preserva_tudo()
    {
        using var r = _modelo.Clonar();
        Directory.CreateDirectory(r.Anterior);
        File.WriteAllText(Path.Combine(r.Anterior, "x.txt"), "precioso");
        File.WriteAllText(r.Diario, "lixo");
        var antes = r.ArvoreDeTudo();

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        CenarioDeRestauracao.AssertArvore(antes, r.ArvoreDeTudo(), "raiz do app");
    }

    [Fact]
    public void Diario_ilegivel_com_dados_ausente_e_anterior_presente_devolve_a_copia_anterior()
    {
        using var r = _modelo.Clonar();
        Directory.Move(r.Pastas.Dados, r.Anterior);
        File.WriteAllText(r.Diario, "lixo");

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertAntiga(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Diario_preso_por_outro_programa_nao_e_tratado_como_invalido_e_nada_e_apagado()
    {
        using var r = _modelo.Clonar();
        var antes = r.ArvoreDeTudo();
        using var preso = new FileStream(r.Diario, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        preso.Dispose();
        CenarioDeRestauracao.AssertArvore(antes, r.ArvoreDeTudo(), "raiz do app");
        // Solto o arquivo, a proxima partida conclui a restauracao normalmente.
        Assert.Equal(DesfechoDaRecuperacao.Restaurado, r.Recuperar().Desfecho);
        AssertNova(r);
    }

    [Fact]
    public void Diario_temporario_orfao_e_apagado_e_nao_atrapalha()
    {
        using var r = _modelo.Clonar();
        File.WriteAllText(Path.Combine(r.Area, "diario.json.tmp"), "meio escrito");

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.Restaurado, resultado.Desfecho);
        AssertNova(r);
        AssertSemSobras(r);
    }

    // ---------------------------------------------------------------- pastas pre-existentes

    [Fact]
    public void Dados_anterior_ja_existente_recusa_a_troca_preserva_tudo_e_informa()
    {
        using var r = _modelo.Clonar();
        Directory.CreateDirectory(r.Anterior);
        File.WriteAllText(Path.Combine(r.Anterior, "de-uma-falha-anterior.txt"), "nao sobrescrever");
        var anterior = RestauracaoDeTeste.Arvore(r.Anterior);

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.AnteriorPendente);
        AssertAntiga(r);
        CenarioDeRestauracao.AssertArvore(anterior, RestauracaoDeTeste.Arvore(r.Anterior), "dados.anterior");
        Assert.Empty(Directory.GetDirectories(r.Pastas.Raiz, "restauracao-*"));
        Assert.Empty(Directory.GetDirectories(r.Pastas.Temporaria, "restauracao-*"));
    }

    [Fact]
    public void Esqueleto_vazio_de_dados_ao_lado_de_uma_troca_interrompida_e_removido_e_a_troca_completa()
    {
        using var r = _modelo.Clonar().Montar(EstadoDoDiario.Trocando, Disposicao.Entre);
        Directory.CreateDirectory(Path.Combine(r.Pastas.Dados, "livros")); // o que GarantirCriadas criaria

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.Restaurado, resultado.Desfecho);
        AssertNova(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Dados_com_arquivos_ao_lado_de_uma_troca_interrompida_nao_e_esqueleto_e_nada_e_apagado()
    {
        using var r = _modelo.Clonar().Montar(EstadoDoDiario.Trocando, Disposicao.Entre);
        Directory.CreateDirectory(r.Pastas.Dados);
        File.WriteAllText(Path.Combine(r.Pastas.Dados, "alexandria.db"), "um banco novo e vazio criado por engano");
        var antes = r.ArvoreDeTudo();

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.EstadoAmbiguo);
        CenarioDeRestauracao.AssertArvore(antes, r.ArvoreDeTudo(), "raiz do app");
    }

    [Fact]
    public void Sem_diario_com_dados_ausente_e_dados_anterior_presente_devolve_a_copia()
    {
        using var r = _modelo.Clonar();
        Directory.Delete(r.Area, recursive: true);
        Directory.Move(r.Pastas.Dados, r.Anterior);

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertAntiga(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Sem_diario_com_dados_e_dados_anterior_deixa_tudo_como_esta()
    {
        using var r = _modelo.Clonar();
        Directory.Delete(r.Area, recursive: true);
        Directory.CreateDirectory(r.Anterior);
        File.WriteAllText(Path.Combine(r.Anterior, "x.txt"), "x");
        var antes = r.ArvoreDeTudo();

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, resultado.Desfecho);
        CenarioDeRestauracao.AssertArvore(antes, r.ArvoreDeTudo(), "raiz do app");
    }

    [Fact]
    public void Raiz_sem_nada_e_instalacao_nova_nada_a_fazer_e_nada_criado()
    {
        using var raiz = new RaizTemporaria();
        var pastas = new Alexandria.Infrastructure.Armazenamento.PastasDoAplicativo(Path.Combine(raiz.Caminho, "app"));

        var resultado = new RecuperacaoDeRestauracao(pastas, TimeProvider.System).Executar(new PosseFalsa(true));

        Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, resultado.Desfecho);
        Assert.False(Directory.Exists(pastas.Raiz));
    }

    // ---------------------------------------------------------------- areas sem diario (politica de orfas do E6-3)

    private static void EnvelhecerArvore(string pasta, DateTime quando)
    {
        foreach (var caminho in Directory.EnumerateFileSystemEntries(pasta, "*", SearchOption.AllDirectories))
        {
            if (Directory.Exists(caminho))
            {
                Directory.SetLastWriteTimeUtc(caminho, quando);
            }
            else
            {
                File.SetLastWriteTimeUtc(caminho, quando);
            }
        }

        Directory.SetLastWriteTimeUtc(pasta, quando);
    }

    [Fact]
    public void Area_sem_diario_e_velha_e_removida_mas_a_que_tem_diario_nao_e_tocada_pela_varredura()
    {
        using var r = _modelo.Clonar();
        var orfa = Path.Combine(r.Pastas.Temporaria, "restauracao-" + Guid.NewGuid().ToString("N"));
        CenarioDeRestauracao.CopiarPasta(r.AreaDados, Path.Combine(orfa, "dados"));
        EnvelhecerArvore(orfa, DateTime.UtcNow.AddHours(-3));
        var recente = Path.Combine(r.Pastas.Temporaria, "restauracao-" + Guid.NewGuid().ToString("N"));
        CenarioDeRestauracao.CopiarPasta(r.AreaDados, Path.Combine(recente, "dados"));
        var vazia = Path.Combine(r.Pastas.Temporaria, "restauracao-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(vazia);
        var naoEArea = Path.Combine(r.Pastas.Temporaria, "restauracao-minha-pasta");
        Directory.CreateDirectory(naoEArea);
        File.WriteAllText(Path.Combine(naoEArea, "x.txt"), "x");

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.Restaurado, resultado.Desfecho);
        Assert.False(Directory.Exists(orfa), "orfa velha e sem diario");
        Assert.True(Directory.Exists(recente), "area recente sem diario fica (pode estar em preparo)");
        Assert.False(Directory.Exists(vazia), "pasta vazia nao guarda nada");
        Assert.True(File.Exists(Path.Combine(naoEArea, "x.txt")), "o que nao tem o nome exato nao e do aplicativo");
        AssertNova(r);
    }

    [Fact]
    public void Pasta_dados_falha_de_uma_restauracao_anterior_e_removida_mas_outros_nomes_ficam()
    {
        using var r = _modelo.Clonar();
        var descartada = Path.Combine(r.Pastas.Raiz, "dados.falha-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(descartada);
        File.WriteAllText(Path.Combine(descartada, "x"), "x");
        var doUsuario = Path.Combine(r.Pastas.Raiz, "dados.falha-meu-backup");
        Directory.CreateDirectory(doUsuario);

        r.Recuperar();

        Assert.False(Directory.Exists(descartada));
        Assert.True(Directory.Exists(doUsuario));
    }

    // ---------------------------------------------------------------- a troca falha

    private static IOException EmUso() => new("em uso", unchecked((int)0x80070020));

    private OpcoesDaRecuperacao OpcoesComMover(List<TimeSpan> esperas, Action<string, string> mover, Action<PassoDaRecuperacao, bool>? gancho = null) => new()
    {
        Esperar = esperas.Add,
        MoverPasta = mover,
        IdentificarVolume = _modelo.IdentificarVolume,
        Gancho = gancho,
    };

    private static void Real(string de, string para) => MovedorAtomico.MoverPasta(de, para);

    [Fact]
    public void Arquivo_em_uso_na_primeira_renomeacao_e_tentado_de_novo_com_espera_crescente()
    {
        using var r = _modelo.Clonar();
        var esperas = new List<TimeSpan>();
        var chamadas = 0;

        var resultado = r.Recuperar(OpcoesComMover(esperas, (de, para) =>
        {
            if (++chamadas <= 3)
            {
                throw EmUso();
            }

            Real(de, para);
        }));

        Assert.Equal(DesfechoDaRecuperacao.Restaurado, resultado.Desfecho);
        Assert.Equal([TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400)], esperas);
        AssertNova(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Arquivo_em_uso_que_nao_solta_esgota_as_tentativas_desfaz_e_dados_fica_intacto()
    {
        using var r = _modelo.Clonar();
        var esperas = new List<TimeSpan>();
        var tentativasDaPrimeira = 0;

        var resultado = r.Recuperar(OpcoesComMover(esperas, (de, para) =>
        {
            if (para.EndsWith("dados.anterior", StringComparison.OrdinalIgnoreCase))
            {
                tentativasDaPrimeira++;
                throw EmUso();
            }

            Real(de, para);
        }));

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.TrocaFalhou);
        Assert.Equal(6, tentativasDaPrimeira);
        Assert.Equal(
            new[] { 100, 200, 400, 800, 1600 }.Select(ms => TimeSpan.FromMilliseconds(ms)).ToList(),
            esperas); // ~3,1 s no total no pior caso, por operacao
        AssertAntiga(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Acesso_negado_na_segunda_renomeacao_devolve_a_copia_anterior()
    {
        using var r = _modelo.Clonar();
        var segundas = 0;

        var resultado = r.Recuperar(OpcoesComMover([], (de, para) =>
        {
            if (de.Contains("restauracao-", StringComparison.OrdinalIgnoreCase) && para.EndsWith("dados", StringComparison.OrdinalIgnoreCase))
            {
                segundas++;
                throw new UnauthorizedAccessException("negado");
            }

            Real(de, para);
        }));

        Assert.Equal(6, segundas);
        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.TrocaFalhou);
        AssertAntiga(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Disco_cheio_numa_renomeacao_nao_e_tentado_de_novo_e_desfaz()
    {
        using var r = _modelo.Clonar();
        var esperas = new List<TimeSpan>();
        var chamadasDeDados = 0;

        var resultado = r.Recuperar(OpcoesComMover(esperas, (de, para) =>
        {
            if (para.EndsWith("dados.anterior", StringComparison.OrdinalIgnoreCase))
            {
                chamadasDeDados++;
                throw new IOException("disco cheio", unchecked((int)0x80070070));
            }

            Real(de, para);
        }));

        Assert.Equal(1, chamadasDeDados);
        Assert.Empty(esperas);
        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertAntiga(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Se_a_reversao_tambem_falha_nada_e_apagado_e_a_proxima_partida_termina_de_desfazer()
    {
        using var r = _modelo.Clonar();
        var devolucoes = 0;
        var resultado = r.Recuperar(OpcoesComMover([], (de, para) =>
        {
            if (de.Contains("restauracao-", StringComparison.OrdinalIgnoreCase) && para.EndsWith("dados", StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("falha", unchecked((int)0x80070570)); // a 2a renomeacao falha
            }

            if (de.EndsWith("dados.anterior", StringComparison.OrdinalIgnoreCase))
            {
                devolucoes++;
                throw new IOException("falha", unchecked((int)0x80070570)); // e a devolucao tambem
            }

            Real(de, para);
        }));

        Assert.Equal(1, devolucoes);
        Assert.Equal(DesfechoDaRecuperacao.DadosIrrecuperaveis, resultado.Desfecho);
        Assert.False(resultado.PodeAbrir);
        Assert.False(Directory.Exists(r.Pastas.Dados));
        CenarioDeRestauracao.AssertArvore(_modelo.Antiga, RestauracaoDeTeste.Arvore(r.Anterior), "dados.anterior");
        CenarioDeRestauracao.AssertArvore(_modelo.Nova, RestauracaoDeTeste.Arvore(r.AreaDados), "area\\dados");

        // Proxima partida, agora sem falha: o diario estava em "trocando"/"revertendo" e o disco manda.
        var segunda = r.Recuperar();

        Assert.True(segunda.PodeAbrir);
        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, segunda.Desfecho);
        AssertAntiga(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Disco_cheio_ao_gravar_o_diario_trocando_nao_renomeia_nada()
    {
        using var r = _modelo.Clonar();
        var passos = new List<PassoDaRecuperacao>();
        var opcoes = new OpcoesDaRecuperacao
        {
            Esperar = _ => { },
            IdentificarVolume = _modelo.IdentificarVolume,
            CriarTemporarioDoDiario = caminho => new FluxoQueFalhaComDiscoCheio(File.Create(caminho)),
            Gancho = (p, depois) =>
            {
                if (!depois)
                {
                    passos.Add(p);
                }
            },
        };

        var resultado = r.Recuperar(opcoes);

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.TrocaFalhou);
        Assert.DoesNotContain(PassoDaRecuperacao.MoverDadosParaAnterior, passos);
        AssertAntiga(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Disco_cheio_nas_gravacoes_depois_da_troca_nao_impede_de_terminar()
    {
        using var r = _modelo.Clonar();
        var gravacoes = 0;
        var opcoes = new OpcoesDaRecuperacao
        {
            Esperar = _ => { },
            IdentificarVolume = _modelo.IdentificarVolume,
            // A 1a gravacao ("trocando") passa; as seguintes ("trocado", "concluido") falham: o disco manda e a troca termina.
            CriarTemporarioDoDiario = caminho => ++gravacoes == 1 ? ArquivoDoDiario.CriarTemporarioPadrao(caminho) : new FluxoQueFalhaComDiscoCheio(File.Create(caminho)),
        };

        var resultado = r.Recuperar(opcoes);

        Assert.Equal(DesfechoDaRecuperacao.Restaurado, resultado.Desfecho);
        AssertNova(r);
        AssertSemSobras(r);
    }

    private static void ForjarDiarioComBancoNovo(RaizClonada r, Action<string> estragaOBanco, Func<DiarioDaRestauracao, DiarioDaRestauracao>? ajusta = null)
    {
        var banco = Path.Combine(r.AreaDados, "alexandria.db");
        estragaOBanco(banco);
        var diario = r.LerDiario();
        diario = diario with { Banco = new ItemDoDiario("alexandria.db", new FileInfo(banco).Length, AmbienteDeBackup.Sha256DoArquivo(banco)) };
        r.GravarDiario(ajusta?.Invoke(diario) ?? diario);
    }

    [Fact]
    public void Banco_novo_que_nao_passa_no_quick_check_desfaz_a_troca_e_devolve_a_biblioteca_anterior()
    {
        using var r = _modelo.Clonar();
        // O diario e a area concordam (hash em dia), mas o banco esta danificado: so a conferencia do banco novo pode pegar.
        ForjarDiarioComBancoNovo(r, banco =>
        {
            using var f = new FileStream(banco, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var lixo = new byte[4096];
            Array.Fill(lixo, (byte)0xFF);
            for (var pagina = 1; pagina <= 6 && (pagina + 1) * 4096L <= f.Length; pagina++)
            {
                f.Position = pagina * 4096L;
                f.Write(lixo);
            }
        });

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertErro(resultado, CodigosDeErro.Restauracao.TrocaFalhou);
        AssertAntiga(r);
        AssertSemSobras(r);
        Assert.Empty(BancoAbre(r.Pastas.ArquivoDoBanco));
        Assert.Contains(resultado.EventosOuVazio, e => e.Texto.Contains("passou na conferencia", StringComparison.Ordinal));
    }

    [Fact]
    public void Contagens_diferentes_das_do_diario_desfazem_a_troca()
    {
        using var r = _modelo.Clonar();
        r.GravarDiario(r.LerDiario() with { Contagens = _modelo.ContagensDaNova with { Livros = _modelo.ContagensDaNova.Livros + 5 } });

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertAntiga(r);
        AssertSemSobras(r);
    }

    [Fact]
    public void Versao_do_esquema_diferente_da_do_diario_desfaz_a_troca()
    {
        using var r = _modelo.Clonar();
        r.GravarDiario(r.LerDiario() with { VersaoDoEsquema = 5 });

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertAntiga(r);
    }

    // ---------------------------------------------------------------- um unico processo

    [Fact]
    public void Outra_instancia_viva_nao_troca_nada()
    {
        using var r = _modelo.Clonar();
        var antes = r.ArvoreDeTudo();

        var resultado = r.Recuperar(ehPrimeira: false);

        Assert.Equal(DesfechoDaRecuperacao.OutraInstanciaViva, resultado.Desfecho);
        CenarioDeRestauracao.AssertArvore(antes, r.ArvoreDeTudo(), "raiz do app");
    }

    [Fact]
    public void Com_o_mutex_real_so_a_primeira_instancia_recupera()
    {
        using var r = _modelo.Clonar();
        var identificador = "ALEXANDRIA-teste-" + Guid.NewGuid().ToString("N");
        using var primeira = InstanciaUnica.Adquirir(identificador);
        using var segunda = InstanciaUnica.Adquirir(identificador);
        var antes = r.ArvoreDeTudo();

        var daSegunda = new RecuperacaoDeRestauracao(r.Pastas, TimeProvider.System, r.Opcoes()).Executar(segunda);

        Assert.True(primeira.EhPrimeira);
        Assert.False(segunda.EhPrimeira);
        Assert.Equal(DesfechoDaRecuperacao.OutraInstanciaViva, daSegunda.Desfecho);
        CenarioDeRestauracao.AssertArvore(antes, r.ArvoreDeTudo(), "raiz do app");

        var daPrimeira = new RecuperacaoDeRestauracao(r.Pastas, TimeProvider.System, r.Opcoes()).Executar(primeira);
        Assert.Equal(DesfechoDaRecuperacao.Restaurado, daPrimeira.Desfecho);
    }

    // ---------------------------------------------------------------- varias restauracoes agendadas

    [Fact]
    public void Duas_restauracoes_prontas_a_mais_nova_vence_e_a_outra_e_descartada()
    {
        using var r = _modelo.Clonar();
        var outroId = Guid.NewGuid();
        var maisNova = Path.Combine(r.Pastas.Temporaria, "restauracao-" + outroId.ToString("N"));
        CenarioDeRestauracao.CopiarPasta(r.Area, maisNova);
        var diario = r.LerDiario() with { Id = outroId, Area = DiarioDaRestauracao.AreaEsperada(outroId, false), CriadoEm = r.LerDiario().CriadoEm.AddHours(1) };
        ArquivoDoDiario.Gravar(maisNova, diario, ArquivoDoDiario.CriarTemporarioPadrao, null);

        var resultado = r.Recuperar();

        Assert.Equal(DesfechoDaRecuperacao.Restaurado, resultado.Desfecho);
        Assert.Equal(outroId, resultado.Id);
        AssertNova(r);
        AssertSemSobras(r);
        Assert.Empty(Directory.GetFileSystemEntries(r.Pastas.Temporaria));
    }
}
