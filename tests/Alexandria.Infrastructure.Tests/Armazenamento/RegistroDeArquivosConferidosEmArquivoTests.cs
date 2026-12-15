using System.Text;
using Alexandria.Application.Armazenamento;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Tests.Backup;
using Microsoft.Extensions.Logging;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

/// <summary>A memoria local do arquivo alterado (avisos\arquivos-alterados.json, E7-5): ida e volta, dispensa por versao, limites, validacao estrita e limpeza de orfas.</summary>
public sealed class RegistroDeArquivosConferidosEmArquivoTests : IDisposable
{
    private static readonly DateTimeOffset Quando = new(2026, 12, 14, 9, 30, 15, 123, TimeSpan.Zero);
    private static readonly HashSha256 H1 = new(new string('a', 64));
    private static readonly HashSha256 H2 = new(new string('b', 64));

    private readonly RaizTemporaria _raiz = new();
    private readonly PastasDoAplicativo _pastas;

    public RegistroDeArquivosConferidosEmArquivoTests()
    {
        Directory.CreateDirectory(_raiz.Caminho);
        _pastas = new PastasDoAplicativo(_raiz.Caminho);
    }

    public void Dispose() => _raiz.Dispose();

    private string Arquivo => _pastas.ArquivoDosArquivosAlterados;

    private RegistroDeArquivosConferidosEmArquivo Novo(ILogger<RegistroDeArquivosConferidosEmArquivo>? log = null) => new(Arquivo, TimeProvider.System, log);

    private static LivroId Livro(int n = 1) => new(new Guid(n, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]));

    private static ObservacaoDoArquivo Medida(long tamanho = 1234) => new(tamanho, Quando);

    private static string Json(string livros, string raiz = "\"formato\":1") => "{" + raiz + ",\"livros\":" + livros + "}";

    private static string Entrada(string id, string tamanho = "10", string quando = "2026-12-14T09:30:15.123Z", string? hash = null, string extra = "") =>
        $"{{\"id\":\"{id}\",\"tamanho\":{tamanho},\"modificadoEm\":\"{quando}\",\"hash\":\"{hash ?? H1.Hex}\"{extra}}}";

    private static string IdN(int n) => Livro(n).Valor.ToString("N");

    private void Escrever(string conteudo)
    {
        Directory.CreateDirectory(_pastas.Avisos);
        File.WriteAllText(Arquivo, conteudo, new UTF8Encoding(false));
    }

    // ------------------------------------------------------------- ida e volta

    [Fact]
    public void Guardar_conferencia_e_dispensa_sobrevivem_a_um_novo_objeto_e_o_arquivo_e_o_do_padrao_de_avisos()
    {
        var a = Novo();
        Assert.True(a.GuardarConferencia(Livro(), Medida(), H2));
        Assert.True(a.GuardarDispensa(Livro(), H2));

        var lido = Novo().Obter(Livro());

        Assert.NotNull(lido);
        Assert.Equal(Medida(), lido.Arquivo);
        Assert.Equal(H2, lido.HashObservado);
        Assert.Equal(H2, lido.DispensadoParaOHash);
        Assert.True(lido.DispensadoParaEsteHash);
        Assert.EndsWith(Path.Combine("avisos", "arquivos-alterados.json"), Arquivo);
        Assert.Null(Novo().Obter(Livro(2)));
    }

    [Fact]
    public void O_arquivo_tem_formato_1_so_com_campos_conhecidos_sem_caminho_e_a_gravacao_nao_deixa_temporario()
    {
        var a = Novo();
        a.GuardarConferencia(Livro(), Medida(), H1);
        a.GuardarDispensa(Livro(), H1);

        var texto = File.ReadAllText(Arquivo);

        Assert.Equal(
            $"{{\"formato\":1,\"livros\":[{{\"id\":\"{IdN(1)}\",\"tamanho\":1234,\"modificadoEm\":\"2026-12-14T09:30:15.123Z\",\"hash\":\"{H1.Hex}\",\"dispensadoPara\":\"{H1.Hex}\"}}]}}",
            texto);
        Assert.Equal([Arquivo], Directory.GetFiles(_pastas.Avisos));
    }

    [Fact]
    public void Nova_conferencia_do_mesmo_livro_mantem_a_dispensa_que_valia_para_outra_versao()
    {
        var a = Novo();
        a.GuardarConferencia(Livro(), Medida(), H1);
        a.GuardarDispensa(Livro(), H1);

        a.GuardarConferencia(Livro(), Medida(999), H2); // o arquivo mudou: a dispensa continua guardada, mas so vale para H1

        var lido = a.Obter(Livro())!;
        Assert.Equal(H2, lido.HashObservado);
        Assert.Equal(H1, lido.DispensadoParaOHash);
        Assert.False(lido.DispensadoParaEsteHash);
    }

    [Fact]
    public void Sem_o_arquivo_o_registro_comeca_vazio_e_sem_criar_nada()
    {
        Assert.Null(Novo().Obter(Livro()));
        Assert.False(Directory.Exists(_pastas.Avisos));
    }

    // ------------------------------------------------------------- invalido ou adulterado

    public static IEnumerable<object[]> Invalidos() =>
    [
        ["nao e json"],
        ["[]"],
        ["{}"],
        [Json("[]", "\"formato\":2")],
        [Json("[]", "\"formato\":1,\"extra\":true")],
        [Json("{}")],
        [Json($"[{Entrada(IdN(1), extra: ",\"nome\":\"x\"")}]")],
        [Json($"[{Entrada("nao-e-guid")}]")],
        [Json($"[{Entrada(Guid.Empty.ToString("N"))}]")],
        [Json($"[{Entrada(IdN(1), tamanho: "0")}]")],
        [Json($"[{Entrada(IdN(1), tamanho: "\"10\"")}]")],
        [Json($"[{Entrada(IdN(1), quando: "ontem")}]")],
        [Json($"[{Entrada(IdN(1), hash: "ABCDEF" + new string('a', 58))}]")],
        [Json($"[{Entrada(IdN(1), hash: "abc")}]")],
        [Json($"[{Entrada(IdN(1), extra: ",\"dispensadoPara\":\"curto\"")}]")],
        [Json($"[{Entrada(IdN(1))},{Entrada(IdN(1))}]")],
        [Json("[1]")],
    ];

    [Theory]
    [MemberData(nameof(Invalidos))]
    public void Arquivo_invalido_ou_adulterado_e_ignorado_com_log_guardado_ao_lado_e_o_registro_recomeca_vazio(string conteudo)
    {
        Escrever(conteudo);
        var log = new LogDeTeste<RegistroDeArquivosConferidosEmArquivo>();

        var registro = Novo(log);

        Assert.Null(registro.Obter(Livro()));
        Assert.Contains(log.Linhas, l => l.Contains("corrompido"));
        Assert.Single(Directory.GetFiles(_pastas.Avisos, "arquivos-alterados.json.corrompido-*"));
        Assert.False(File.Exists(Arquivo));
        Assert.True(registro.GuardarConferencia(Livro(), Medida(), H1)); // e volta a funcionar
        Assert.NotNull(Novo().Obter(Livro()));
    }

    [Fact]
    public void Arquivo_maior_que_o_limite_de_bytes_e_ignorado()
    {
        Escrever(Json("[" + new string(' ', RegistroDeArquivosConferidosEmArquivo.LimiteDeBytes) + "]"));
        var log = new LogDeTeste<RegistroDeArquivosConferidosEmArquivo>();

        Assert.Null(Novo(log).Obter(Livro()));
        Assert.Contains(log.Linhas, l => l.Contains("maior que o limite"));
    }

    [Fact]
    public void Mais_entradas_que_o_limite_e_arquivo_corrompido()
    {
        var entradas = Enumerable.Range(1, RegistroDeArquivosConferidosEmArquivo.LimiteDeEntradas + 1).Select(i => Entrada(IdN(i), tamanho: "1"));
        Escrever(Json("[" + string.Join(",", entradas) + "]"));
        var log = new LogDeTeste<RegistroDeArquivosConferidosEmArquivo>();

        Assert.Null(Novo(log).Obter(Livro(1)));
        Assert.Contains(log.Linhas, l => l.Contains("entradas demais"));
    }

    [Fact]
    public void Bytes_que_nao_sao_utf8_valido_sao_tratados_como_corrompidos()
    {
        Directory.CreateDirectory(_pastas.Avisos);
        File.WriteAllBytes(Arquivo, [0xFF, 0xFE, 0xFA]);

        Assert.Null(Novo().Obter(Livro()));
        Assert.Single(Directory.GetFiles(_pastas.Avisos, "*.corrompido-*"));
    }

    [Fact]
    public void Arquivo_valido_escrito_a_mao_e_lido_inclusive_com_bom()
    {
        Directory.CreateDirectory(_pastas.Avisos);
        File.WriteAllText(Arquivo, Json($"[{Entrada(IdN(7), tamanho: "99", extra: $",\"dispensadoPara\":\"{H2.Hex}\"")}]"), new UTF8Encoding(true));

        var lido = Novo().Obter(Livro(7))!;

        Assert.Equal(99, lido.Arquivo.TamanhoBytes);
        Assert.Equal(H2, lido.DispensadoParaOHash);
    }

    // ------------------------------------------------------------- limites e orfas

    [Fact]
    public void Entradas_de_livros_removidos_saem_e_o_arquivo_e_regravado_so_quando_ha_o_que_tirar()
    {
        var a = Novo();
        a.GuardarConferencia(Livro(1), Medida(), H1);
        a.GuardarConferencia(Livro(2), Medida(), H1);
        a.GuardarDispensa(Livro(3), H2);
        var antes = File.GetLastWriteTimeUtc(Arquivo);

        Assert.Equal(0, a.RemoverOrfaos([Livro(1), Livro(2), Livro(3)]));
        Assert.Equal(antes, File.GetLastWriteTimeUtc(Arquivo));
        Assert.Equal(2, a.RemoverOrfaos([Livro(2)]));

        var novo = Novo();
        Assert.Null(novo.Obter(Livro(1)));
        Assert.NotNull(novo.Obter(Livro(2)));
        Assert.Null(novo.Obter(Livro(3)));
    }

    [Fact]
    public void Biblioteca_vazia_limpa_todas_as_entradas()
    {
        var a = Novo();
        a.GuardarConferencia(Livro(1), Medida(), H1);

        Assert.Equal(1, a.RemoverOrfaos([]));
        Assert.Null(Novo().Obter(Livro(1)));
    }

    [Fact]
    public void No_limite_de_entradas_a_conferencia_mais_antiga_sem_dispensa_da_lugar_e_a_dispensa_e_preservada()
    {
        // O arquivo ja cheio (a mais antiga tem dispensa) e escrito a mao: gravar 10 mil vezes pelo registro seria lento e nao e o que se testa.
        var cheio = Enumerable.Range(1, RegistroDeArquivosConferidosEmArquivo.LimiteDeEntradas)
            .Select(i => Entrada(IdN(i), tamanho: "1", extra: i == 1 ? $",\"dispensadoPara\":\"{H2.Hex}\"" : ""));
        Escrever(Json("[" + string.Join(",", cheio) + "]"));
        var a = Novo();

        Assert.True(a.GuardarConferencia(Livro(RegistroDeArquivosConferidosEmArquivo.LimiteDeEntradas + 1), Medida(), H1));

        var lido = Novo();
        Assert.NotNull(lido.Obter(Livro(1)));
        Assert.Null(lido.Obter(Livro(2))); // a conferencia mais antiga sem dispensa saiu
        Assert.NotNull(lido.Obter(Livro(RegistroDeArquivosConferidosEmArquivo.LimiteDeEntradas + 1)));
        Assert.True(new FileInfo(Arquivo).Length < RegistroDeArquivosConferidosEmArquivo.LimiteDeBytes);
    }

    // ------------------------------------------------------------- falhas de gravacao

    [Fact]
    public void Dispensa_que_nao_pode_ser_gravada_devolve_false_e_a_memoria_nao_muda()
    {
        File.WriteAllText(_pastas.Avisos, "sou um arquivo no lugar da pasta"); // CreateDirectory vai falhar
        var log = new LogDeTeste<RegistroDeArquivosConferidosEmArquivo>();
        var a = Novo(log);

        Assert.False(a.GuardarDispensa(Livro(), H1));

        Assert.Null(a.Obter(Livro()));
        Assert.Contains(log.Linhas, l => l.Contains("nao pode ser gravado"));
    }

    [Fact]
    public void Conferencia_que_nao_pode_ser_gravada_vale_na_memoria_para_nao_recalcular_o_hash()
    {
        File.WriteAllText(_pastas.Avisos, "sou um arquivo no lugar da pasta");
        var a = Novo();

        Assert.False(a.GuardarConferencia(Livro(), Medida(), H1));

        Assert.Equal(H1, a.Obter(Livro())!.HashObservado);
    }

    [Fact]
    public void Arquivo_preso_por_outro_programa_na_leitura_nao_e_movido_nem_sobrescrito()
    {
        Escrever(Json($"[{Entrada(IdN(1))}]"));
        using var preso = new FileStream(Arquivo, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var a = Novo();

        Assert.Null(a.Obter(Livro(1)));        // nao deu para ler agora
        Assert.False(a.GuardarDispensa(Livro(1), H2)); // e nada e gravado por cima do que nao se conseguiu ler
        preso.Dispose();

        Assert.NotNull(a.Obter(Livro(1)));     // passou: le de verdade na proxima vez
        Assert.Empty(Directory.GetFiles(_pastas.Avisos, "*.corrompido-*"));
    }
}
