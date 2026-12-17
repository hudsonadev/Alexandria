using Alexandria.Application.Capas;
using Alexandria.Domain;
using Alexandria.Infrastructure.Capas;

namespace Alexandria.Infrastructure.Tests.Capas;

/// <summary>Cache de miniaturas em disco (DEC-055): chave por hash+pagina+altura, escrita atomica, arquivo estragado = ausente, teto de tamanho, varredura de orfaos.</summary>
public sealed class CacheDeCapasEmDiscoTests : IDisposable
{
    private readonly RaizTemporaria _raiz = new();

    public void Dispose() => _raiz.Dispose();

    private sealed class Relogio(DateTimeOffset agora) : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = agora;

        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private CacheDeCapasEmDisco Novo(long teto = CacheDeCapasEmDisco.TetoPadraoEmBytes, TimeProvider? relogio = null, int versao = CacheDeCapasEmDisco.VersaoDoGerador) =>
        new(Path.Combine(_raiz.Caminho, "cache", "covers"), teto, relogio, null, versao);

    private static HashSha256 Hash(char c) => new(new string(c, 64));

    private static ChaveDaCapa Chave(char hash = 'a', int pagina = 1, int altura = 336) => new(Hash(hash), pagina, altura);

    [Fact]
    public void Grava_e_le_com_o_nome_hash_pagina_altura()
    {
        var cache = Novo();
        var jpeg = JpegsDeTeste.Minimo(237, 336);

        Assert.True(cache.Gravar(Chave('a', 7), jpeg));
        var lida = cache.Ler(Chave('a', 7));

        Assert.NotNull(lida);
        Assert.Equal((237, 336), (lida.Largura, lida.Altura));
        Assert.Equal(Path.Combine(cache.Pasta, $"{new string('a', 64)}-p7-h336.jpg"), lida.Caminho);
        Assert.Equal(jpeg, File.ReadAllBytes(lida.Caminho));
    }

    [Fact]
    public void Fica_fora_de_dados_e_dentro_da_pasta_da_versao_do_gerador()
    {
        var cache = Novo();

        cache.Gravar(Chave(), JpegsDeTeste.Minimo());

        Assert.Equal(Path.Combine(_raiz.Caminho, "cache", "covers", "v1"), cache.Pasta);
        Assert.DoesNotContain($"{Path.DirectorySeparatorChar}dados{Path.DirectorySeparatorChar}", cache.Pasta, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Chave_ausente_e_nula_e_pasta_inexistente_nao_e_erro()
    {
        Assert.Null(Novo().Ler(Chave()));
    }

    [Fact]
    public void Paginas_hashes_e_alturas_diferentes_sao_arquivos_diferentes()
    {
        var cache = Novo();
        cache.Gravar(Chave('a', 1), JpegsDeTeste.Minimo(200, 336));
        cache.Gravar(Chave('a', 2), JpegsDeTeste.Minimo(210, 336));
        cache.Gravar(Chave('b', 1), JpegsDeTeste.Minimo(220, 336));

        Assert.Equal(200, cache.Ler(Chave('a', 1))!.Largura);
        Assert.Equal(210, cache.Ler(Chave('a', 2))!.Largura);
        Assert.Equal(220, cache.Ler(Chave('b', 1))!.Largura);
        Assert.Null(cache.Ler(Chave('a', 3)));
        Assert.Null(cache.Ler(Chave('a', 1, 168)));
    }

    [Fact]
    public void Escrita_atomica_nao_deixa_temporario_e_regravar_substitui()
    {
        var cache = Novo();

        cache.Gravar(Chave(), JpegsDeTeste.Minimo(200, 336));
        cache.Gravar(Chave(), JpegsDeTeste.Minimo(210, 336));

        Assert.Equal(210, cache.Ler(Chave())!.Largura);
        Assert.Equal([$"{new string('a', 64)}-p1-h336.jpg"], Directory.GetFiles(cache.Pasta).Select(f => Path.GetFileName(f)).ToList());
    }

    [Fact]
    public void Gravacao_que_falha_no_meio_deixa_o_arquivo_anterior_intacto_e_nada_pela_metade()
    {
        var cache = Novo();
        var bom = JpegsDeTeste.Minimo(200, 336);
        cache.Gravar(Chave(), bom);

        // JPEG truncado: a gravacao recusa antes de tocar no disco.
        Assert.False(cache.Gravar(Chave(), bom[..^3]));
        Assert.False(cache.Gravar(Chave(), []));
        Assert.False(cache.Gravar(Chave(), "texto"u8));

        Assert.Equal(bom, File.ReadAllBytes(cache.Ler(Chave())!.Caminho));
        Assert.Single(Directory.GetFiles(cache.Pasta));
    }

    [Fact]
    public void Imagem_com_altura_diferente_da_chave_nao_entra_no_cache()
    {
        var cache = Novo();

        Assert.False(cache.Gravar(Chave(altura: 336), JpegsDeTeste.Minimo(237, 300)));
        Assert.Null(cache.Ler(Chave()));
    }

    [Theory]
    [InlineData("vazio")]
    [InlineData("truncado")]
    [InlineData("lixo")]
    [InlineData("altura-errada")]
    public void Arquivo_estragado_conta_como_ausente_e_e_apagado(string defeito)
    {
        var cache = Novo();
        var bom = JpegsDeTeste.Minimo();
        cache.Gravar(Chave(), bom);
        var caminho = Path.Combine(cache.Pasta, Chave().NomeDoArquivo);
        File.WriteAllBytes(caminho, defeito switch
        {
            "vazio" => [],
            "truncado" => bom[..(bom.Length - 5)],
            "lixo" => [.. "isto nao e jpeg de jeito nenhum"u8],
            _ => JpegsDeTeste.Minimo(237, 100),
        });

        Assert.Null(cache.Ler(Chave()));
        Assert.False(File.Exists(caminho));
        // E ele se refaz sozinho: gravar de novo funciona.
        Assert.True(cache.Gravar(Chave(), bom));
        Assert.NotNull(cache.Ler(Chave()));
    }

    [Fact]
    public void Arquivo_enorme_demais_para_ser_uma_capa_conta_como_ausente()
    {
        var cache = Novo();
        cache.Gravar(Chave(), JpegsDeTeste.Minimo());
        var caminho = Path.Combine(cache.Pasta, Chave().NomeDoArquivo);
        File.WriteAllBytes(caminho, JpegsDeTeste.Minimo(237, 336, enchimento: 60_000).Concat(new byte[9 * 1024 * 1024]).ToArray());

        Assert.Null(cache.Ler(Chave()));
    }

    [Fact]
    public void Arquivo_preso_por_outro_processo_e_ausente_e_nao_derruba()
    {
        var cache = Novo();
        cache.Gravar(Chave(), JpegsDeTeste.Minimo());
        var caminho = Path.Combine(cache.Pasta, Chave().NomeDoArquivo);

        using var preso = new FileStream(caminho, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Null(cache.Ler(Chave()));
    }

    [Fact]
    public void Teto_apaga_os_mais_antigos_primeiro_e_nunca_o_recem_gravado()
    {
        var tamanho = JpegsDeTeste.Minimo(237, 336, enchimento: 1000).Length;
        var cache = Novo(teto: tamanho * 3L);
        for (var pagina = 1; pagina <= 3; pagina++)
        {
            cache.Gravar(Chave('a', pagina), JpegsDeTeste.Minimo(237, 336, enchimento: 1000));
            File.SetLastWriteTimeUtc(Path.Combine(cache.Pasta, Chave('a', pagina).NomeDoArquivo), new DateTime(2026, 1, pagina, 0, 0, 0, DateTimeKind.Utc));
        }

        Assert.All(new[] { 1, 2, 3 }, p => Assert.NotNull(cache.Ler(Chave('a', p)))); // exatamente no teto: cabe

        cache.Gravar(Chave('a', 4), JpegsDeTeste.Minimo(237, 336, enchimento: 1000));

        Assert.Null(cache.Ler(Chave('a', 1))); // o mais antigo saiu
        Assert.NotNull(cache.Ler(Chave('a', 2)));
        Assert.NotNull(cache.Ler(Chave('a', 3)));
        Assert.NotNull(cache.Ler(Chave('a', 4))); // o novo fica
        Assert.True(Directory.GetFiles(cache.Pasta).Sum(f => new FileInfo(f).Length) <= tamanho * 3L);
    }

    [Fact]
    public void Teto_menor_que_uma_capa_ainda_guarda_a_recem_gravada()
    {
        var cache = Novo(teto: 1);

        Assert.True(cache.Gravar(Chave('a', 1), JpegsDeTeste.Minimo()));
        Assert.NotNull(cache.Ler(Chave('a', 1)));

        cache.Gravar(Chave('a', 2), JpegsDeTeste.Minimo());
        Assert.NotNull(cache.Ler(Chave('a', 2)));
    }

    [Fact]
    public void Varredura_apaga_so_os_arquivos_de_hash_sem_livro()
    {
        var cache = Novo();
        cache.Gravar(Chave('a', 1), JpegsDeTeste.Minimo());
        cache.Gravar(Chave('a', 9), JpegsDeTeste.Minimo());
        cache.Gravar(Chave('b', 1), JpegsDeTeste.Minimo());
        cache.Gravar(Chave('c', 1), JpegsDeTeste.Minimo());

        var apagados = cache.RemoverOrfaos(new HashSet<HashSha256> { Hash('a'), Hash('c') });

        Assert.Equal(1, apagados);
        Assert.NotNull(cache.Ler(Chave('a', 1)));
        Assert.NotNull(cache.Ler(Chave('a', 9)));
        Assert.Null(cache.Ler(Chave('b', 1)));
        Assert.NotNull(cache.Ler(Chave('c', 1)));
    }

    [Fact]
    public void Varredura_com_biblioteca_vazia_limpa_tudo_e_sem_cache_nao_faz_nada()
    {
        var cache = Novo();
        Assert.Equal(0, cache.RemoverOrfaos(new HashSet<HashSha256>()));
        cache.Gravar(Chave('a', 1), JpegsDeTeste.Minimo());
        cache.Gravar(Chave('b', 1), JpegsDeTeste.Minimo());

        Assert.Equal(2, cache.RemoverOrfaos(new HashSet<HashSha256>()));
        Assert.Empty(Directory.GetFiles(cache.Pasta));
    }

    [Fact]
    public void Varredura_nao_toca_em_arquivo_que_nao_e_do_cache()
    {
        var cache = Novo();
        cache.Gravar(Chave('a', 1), JpegsDeTeste.Minimo());
        var alheio = Path.Combine(cache.Pasta, "anotacoes-do-usuario.txt");
        File.WriteAllText(alheio, "meu");

        cache.RemoverOrfaos(new HashSet<HashSha256>());

        Assert.True(File.Exists(alheio));
    }

    [Fact]
    public void Varredura_apaga_temporario_abandonado_so_depois_de_10_minutos()
    {
        var relogio = new Relogio(new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero));
        var cache = Novo(relogio: relogio);
        cache.Gravar(Chave('a', 1), JpegsDeTeste.Minimo());
        var velho = Path.Combine(cache.Pasta, $"{Chave('a', 5).NomeDoArquivo}.{Guid.NewGuid():N}.tmp");
        var recente = Path.Combine(cache.Pasta, $"{Chave('a', 6).NomeDoArquivo}.{Guid.NewGuid():N}.tmp");
        File.WriteAllBytes(velho, [1, 2, 3]);
        File.WriteAllBytes(recente, [1, 2, 3]);
        File.SetLastWriteTimeUtc(velho, relogio.Agora.UtcDateTime.AddMinutes(-11));
        File.SetLastWriteTimeUtc(recente, relogio.Agora.UtcDateTime.AddMinutes(-2));

        cache.RemoverOrfaos(new HashSet<HashSha256> { Hash('a') });

        Assert.False(File.Exists(velho));
        Assert.True(File.Exists(recente)); // pode ser uma gravacao em andamento
        Assert.NotNull(cache.Ler(Chave('a', 1)));
    }

    [Fact]
    public void Pasta_de_versao_antiga_do_gerador_e_apagada_inteira_e_a_regeneracao_recomeca_na_nova()
    {
        var antigo = Novo(versao: 1);
        antigo.Gravar(Chave('a', 1), JpegsDeTeste.Minimo());
        var novo = Novo(versao: 2);

        Assert.Null(novo.Ler(Chave('a', 1))); // gerador novo = miniaturas novas
        novo.RemoverOrfaos(new HashSet<HashSha256> { Hash('a') });

        Assert.False(Directory.Exists(antigo.Pasta));
        Assert.True(novo.Gravar(Chave('a', 1), JpegsDeTeste.Minimo()));
        Assert.NotNull(novo.Ler(Chave('a', 1)));
    }

    [Fact]
    public void Cache_apagado_por_inteiro_regenera_sem_erro()
    {
        var cache = Novo();
        cache.Gravar(Chave(), JpegsDeTeste.Minimo());
        Directory.Delete(Path.Combine(_raiz.Caminho, "cache"), recursive: true); // o que a restauracao deixa

        Assert.Null(cache.Ler(Chave()));
        Assert.Equal(0, cache.RemoverOrfaos(new HashSet<HashSha256>()));
        Assert.True(cache.Gravar(Chave(), JpegsDeTeste.Minimo()));
        Assert.NotNull(cache.Ler(Chave()));
    }

    [Fact]
    public async Task Gravacoes_e_leituras_ao_mesmo_tempo_nunca_entregam_arquivo_pela_metade()
    {
        var cache = Novo();
        var jpeg = JpegsDeTeste.Minimo(237, 336, enchimento: 20_000);
        cache.Gravar(Chave(), jpeg);

        var escritores = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 60; i++)
            {
                cache.Gravar(Chave(), jpeg);
            }
        }));
        var leitores = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 200; i++)
            {
                var lida = cache.Ler(Chave());
                if (lida is not null)
                {
                    Assert.Equal((237, 336), (lida.Largura, lida.Altura));
                }
            }
        }));

        await Task.WhenAll(escritores.Concat(leitores));

        Assert.Equal(jpeg, File.ReadAllBytes(cache.Ler(Chave())!.Caminho));
        Assert.Single(Directory.GetFiles(cache.Pasta));
    }

    [Fact]
    public void Argumentos_invalidos_sao_recusados()
    {
        Assert.Throws<ArgumentException>(() => new CacheDeCapasEmDisco(" "));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CacheDeCapasEmDisco(_raiz.Caminho, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CacheDeCapasEmDisco(_raiz.Caminho, 1, null, null, 0));
        Assert.Throws<ArgumentNullException>(() => Novo().RemoverOrfaos(null!));
    }
}
