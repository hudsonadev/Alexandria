using System.Collections.Concurrent;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Capas;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Capas;

internal sealed class CacheEmMemoria : ICacheDeCapas
{
    private readonly object _trava = new();

    public Dictionary<ChaveDaCapa, byte[]> Itens { get; } = [];

    public List<ChaveDaCapa> Gravados { get; } = [];

    public bool FalharAoGravar { get; set; }

    public CapaEmCache? Ler(ChaveDaCapa chave)
    {
        lock (_trava)
        {
            return Itens.ContainsKey(chave) ? new CapaEmCache($@"C:\cache\{chave.NomeDoArquivo}", 237, chave.Altura) : null;
        }
    }

    public bool Gravar(ChaveDaCapa chave, ReadOnlySpan<byte> jpeg)
    {
        lock (_trava)
        {
            if (FalharAoGravar)
            {
                return false;
            }

            Itens[chave] = jpeg.ToArray();
            Gravados.Add(chave);
            return true;
        }
    }

    public int RemoverOrfaos(IReadOnlySet<HashSha256> hashesDosLivros)
    {
        lock (_trava)
        {
            var orfaos = Itens.Keys.Where(k => !hashesDosLivros.Contains(k.Hash)).ToList();
            orfaos.ForEach(k => Itens.Remove(k));
            return orfaos.Count;
        }
    }
}

internal sealed class RenderizadorFalso : IRenderizadorDePagina
{
    private int _chamadas;

    public int Chamadas => _chamadas;

    public ConcurrentQueue<(string Pdf, int Pagina, int Altura)> Pedidos { get; } = [];

    /// <summary>Se definido, cada chamada espera por ele (o teste solta quando quiser).</summary>
    public TaskCompletionSource? Portao { get; set; }

    /// <summary>Sinalizado quando a primeira chamada comeca (permite ao teste saber que a fila andou).</summary>
    public TaskCompletionSource Comecou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Func<Resultado<PaginaRenderizada>> Resposta { get; set; } = () => Resultado<PaginaRenderizada>.Ok(new PaginaRenderizada(2, 2, new byte[16], 3));

    public async Task<Resultado<PaginaRenderizada>> RenderizarAsync(string caminhoPdf, int pagina, int altura, CancellationToken ct)
    {
        Interlocked.Increment(ref _chamadas);
        Pedidos.Enqueue((caminhoPdf, pagina, altura));
        Comecou.TrySetResult();
        if (Portao is { } portao)
        {
            await portao.Task.WaitAsync(ct);
        }

        return Resposta();
    }
}

internal sealed class ConversorFalso : IConversorDeCapa
{
    public Func<PaginaRenderizada, byte[]> Conversao { get; set; } = _ => [0xFF, 0xD8, 0xFF, 0xD9];

    public byte[] ParaJpeg(PaginaRenderizada pagina) => Conversao(pagina);
}

internal sealed class InspetorFalso : IInspetorDeArquivoDoLivro
{
    public Dictionary<string, ObservacaoDoArquivo> Arquivos { get; } = new(StringComparer.Ordinal);

    public ObservacaoDoArquivo? Observar(string caminhoRelativo) => Arquivos.GetValueOrDefault(caminhoRelativo);

    public Task<Resultado<HashSha256>> CalcularHashAsync(string caminhoRelativo, CancellationToken ct) => throw new NotSupportedException();
}

internal sealed class ReferenciasFalsas : IConsultasDeReferenciaDosArquivos
{
    public List<ReferenciaDoArquivo> Itens { get; } = [];

    public bool Falhar { get; set; }

    public Task<ReferenciaDoArquivo?> ObterAsync(LivroId id, CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<ReferenciaDoArquivo>> ListarAsync(CancellationToken ct) =>
        Falhar ? throw new FalhaDePersistenciaException("banco recusou") : Task.FromResult<IReadOnlyList<ReferenciaDoArquivo>>(Itens.ToList());
}

internal sealed class RelogioManual : TimeProvider
{
    public DateTimeOffset Agora { get; set; } = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Agora;
}

/// <summary>O servico de capas (DEC-055): cache primeiro, geracao em segundo plano com fila limitada, falha vira capa desenhada e nunca lanca.</summary>
public sealed class ServicoDeCapasTests : IDisposable
{
    private const long Tamanho = 1234;

    private readonly BancoFalso _banco = new(new Trilha());
    private readonly CacheEmMemoria _cache = new();
    private readonly RenderizadorFalso _renderizador = new();
    private readonly ConversorFalso _conversor = new();
    private readonly InspetorFalso _arquivos = new();
    private readonly ReferenciasFalsas _referencias = new();
    private readonly RelogioManual _relogio = new();
    private readonly ConcurrentQueue<CapaProntaEventArgs> _eventos = [];
    private readonly List<ServicoDeCapas> _criados = [];

    public void Dispose() => _criados.ForEach(s => s.Dispose());

    private ServicoDeCapas Servico(OpcoesDoServicoDeCapas? opcoes = null)
    {
        var servico = new ServicoDeCapas(
            _banco, _referencias, _arquivos, new ArmazenamentoFalso(new Trilha()), _cache, _renderizador, _conversor, _relogio,
            new LogEmLista<ServicoDeCapas>(), opcoes);
        servico.CapaPronta += (_, e) => _eventos.Enqueue(e);
        _criados.Add(servico);
        return servico;
    }

    /// <summary>Livro com PDF presente (do tamanho certo), salvo se <paramref name="comPdf"/> for falso.</summary>
    private Livro Semear(char hash = 'a', int paginas = 100, EscolhaDaCapa capa = default, bool comPdf = true)
    {
        var id = LivroId.Novo(DateTimeOffset.UnixEpoch);
        var rel = $"livros/{id}/a.pdf";
        var livro = new Livro(
            id, "Titulo", null, null, null, null, FonteDosMetadados.Pdf, rel, "a.pdf", Tamanho,
            new HashSha256(new string(hash, 64)), paginas, SituacaoTexto.Ok, 1, DateTimeOffset.UnixEpoch, null, capa);
        _banco.Livros.Add(livro);
        if (comPdf)
        {
            _arquivos.Arquivos[rel] = new ObservacaoDoArquivo(Tamanho, DateTimeOffset.UnixEpoch);
        }

        return livro;
    }

    private async Task<IReadOnlyList<CapaProntaEventArgs>> EsperarEventos(int quantidade)
    {
        var limite = DateTime.UtcNow.AddSeconds(15);
        while (_eventos.Count < quantidade && DateTime.UtcNow < limite)
        {
            await Task.Delay(10);
        }

        Assert.True(_eventos.Count >= quantidade, $"esperava {quantidade} eventos e vieram {_eventos.Count}");
        return [.. _eventos];
    }

    private static ChaveDaCapa Chave(char hash, int pagina) => new(new HashSha256(new string(hash, 64)), pagina);

    [Fact]
    public async Task Com_miniatura_no_cache_devolve_pronta_sem_chamar_o_extrator()
    {
        var livro = Semear();
        _cache.Itens[Chave('a', 1)] = [1];

        var capa = await Servico().ObterAsync(livro.Id, CancellationToken.None);

        Assert.Equal(EstadoDaCapa.Pronta, capa.Estado);
        Assert.EndsWith($"{new string('a', 64)}-p1-h336.jpg", capa.CaminhoDoJpeg, StringComparison.Ordinal);
        Assert.Equal(237, capa.Largura);
        Assert.Equal(336, capa.Altura);
        Assert.Equal(0, _renderizador.Chamadas);
        Assert.Empty(_eventos);
    }

    [Fact]
    public async Task Sem_cache_pede_a_geracao_responde_gerando_e_avisa_quando_pronta()
    {
        var livro = Semear();
        var servico = Servico();

        var primeira = await servico.ObterAsync(livro.Id, CancellationToken.None);
        var eventos = await EsperarEventos(1);

        Assert.Equal(EstadoDaCapa.Gerando, primeira.Estado);
        Assert.Equal(livro.Id, eventos[0].Livro);
        Assert.Equal(EstadoDaCapa.Pronta, eventos[0].Capa.Estado);
        Assert.Equal(Chave('a', 1), Assert.Single(_cache.Gravados));
        var pedido = Assert.Single(_renderizador.Pedidos);
        Assert.Equal((1, 336), (pedido.Pagina, pedido.Altura));
        Assert.EndsWith(".pdf", pedido.Pdf, StringComparison.Ordinal);

        var depois = await servico.ObterAsync(livro.Id, CancellationToken.None);
        Assert.Equal(EstadoDaCapa.Pronta, depois.Estado);
        Assert.Equal(1, _renderizador.Chamadas);
    }

    [Fact]
    public async Task Pagina_escolhida_e_a_pedida_ao_extrator_e_a_chave_do_cache()
    {
        var livro = Semear(capa: EscolhaDaCapa.DaPagina(7));

        await Servico().ObterAsync(livro.Id, CancellationToken.None);
        await EsperarEventos(1);

        Assert.Equal(7, Assert.Single(_renderizador.Pedidos).Pagina);
        Assert.Equal(Chave('a', 7), Assert.Single(_cache.Gravados));
    }

    [Fact]
    public async Task Pagina_escolhida_alem_do_total_gera_a_pagina_1()
    {
        var livro = Semear(paginas: 10, capa: EscolhaDaCapa.DaPagina(80));

        await Servico().ObterAsync(livro.Id, CancellationToken.None);
        await EsperarEventos(1);

        Assert.Equal(1, Assert.Single(_renderizador.Pedidos).Pagina);
        Assert.Equal(Chave('a', 1), Assert.Single(_cache.Gravados));
    }

    [Fact]
    public async Task Trocar_a_pagina_pede_a_chave_nova_e_a_antiga_continua_no_cache()
    {
        var livro = Semear();
        var servico = Servico();
        await servico.ObterAsync(livro.Id, CancellationToken.None);
        await EsperarEventos(1);
        _banco.Livros[0] = new Livro(
            livro.Id, livro.Titulo, null, null, null, null, livro.Fonte, livro.ArquivoRelativo, livro.NomeOriginal, livro.TamanhoBytes, livro.Hash,
            livro.TotalPaginas, livro.SituacaoTexto, 1, livro.ImportadoEm, null, EscolhaDaCapa.DaPagina(3));

        var nova = await servico.ObterAsync(livro.Id, CancellationToken.None);
        await EsperarEventos(2);

        Assert.Equal(EstadoDaCapa.Gerando, nova.Estado);
        Assert.Contains(Chave('a', 1), _cache.Itens.Keys);
        Assert.Contains(Chave('a', 3), _cache.Itens.Keys);
    }

    [Fact]
    public async Task Pedidos_repetidos_enquanto_gera_rodam_uma_vez_so()
    {
        var livro = Semear();
        _renderizador.Portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var servico = Servico();

        var a = await servico.ObterAsync(livro.Id, CancellationToken.None);
        await _renderizador.Comecou.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var b = await servico.ObterAsync(livro.Id, CancellationToken.None);
        var c = await servico.ObterAsync(livro.Id, CancellationToken.None);
        _renderizador.Portao.SetResult();
        var eventos = await EsperarEventos(1);
        await Task.Delay(100);

        Assert.All(new[] { a, b, c }, x => Assert.Equal(EstadoDaCapa.Gerando, x.Estado));
        Assert.Equal(1, _renderizador.Chamadas);
        Assert.Single(eventos);
    }

    [Fact]
    public async Task Dois_livros_com_o_mesmo_PDF_geram_uma_vez_e_os_dois_sao_avisados()
    {
        var um = Semear('b');
        var outro = Semear('b');
        _renderizador.Portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var servico = Servico();

        await servico.ObterAsync(um.Id, CancellationToken.None);
        await _renderizador.Comecou.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var segundo = await servico.ObterAsync(outro.Id, CancellationToken.None);
        _renderizador.Portao.SetResult();
        var eventos = await EsperarEventos(2);

        Assert.Equal(EstadoDaCapa.Gerando, segundo.Estado);
        Assert.Equal(1, _renderizador.Chamadas);
        Assert.Equal([um.Id, outro.Id], eventos.Select(e => e.Livro).ToList());
        Assert.All(eventos, e => Assert.Equal(EstadoDaCapa.Pronta, e.Capa.Estado));
    }

    [Fact]
    public async Task Falha_do_extrator_vira_capa_desenhada_e_nao_repete_dentro_da_memoria_de_falha()
    {
        var livro = Semear();
        _renderizador.Resposta = () => Resultado<PaginaRenderizada>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Extracao.ExtratorTempoEsgotado));
        var servico = Servico();

        await servico.ObterAsync(livro.Id, CancellationToken.None);
        var eventos = await EsperarEventos(1);
        var denovo = await servico.ObterAsync(livro.Id, CancellationToken.None);

        Assert.Equal(EstadoDaCapa.Desenhada, eventos[0].Capa.Estado);
        Assert.Equal(EstadoDaCapa.Desenhada, denovo.Estado);
        Assert.Equal(1, _renderizador.Chamadas);
        Assert.Empty(_cache.Gravados);
    }

    [Fact]
    public async Task Depois_da_memoria_de_falha_a_proxima_consulta_tenta_de_novo()
    {
        var livro = Semear();
        var falhar = true;
        _renderizador.Resposta = () => falhar
            ? Resultado<PaginaRenderizada>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Capa.PdfInvalido))
            : Resultado<PaginaRenderizada>.Ok(new PaginaRenderizada(2, 2, new byte[16], 1));
        var servico = Servico(new OpcoesDoServicoDeCapas { MemoriaDeFalha = TimeSpan.FromMinutes(5) });
        await servico.ObterAsync(livro.Id, CancellationToken.None);
        await EsperarEventos(1);

        _relogio.Agora += TimeSpan.FromMinutes(4);
        Assert.Equal(EstadoDaCapa.Desenhada, (await servico.ObterAsync(livro.Id, CancellationToken.None)).Estado);
        _relogio.Agora += TimeSpan.FromMinutes(2);
        falhar = false;
        var tentativa = await servico.ObterAsync(livro.Id, CancellationToken.None);
        var eventos = await EsperarEventos(2);

        Assert.Equal(EstadoDaCapa.Gerando, tentativa.Estado);
        Assert.Equal(EstadoDaCapa.Pronta, eventos[1].Capa.Estado);
        Assert.Equal(2, _renderizador.Chamadas);
    }

    [Fact]
    public async Task Defeito_na_conversao_ou_no_disco_tambem_vira_capa_desenhada_e_o_servico_segue_vivo()
    {
        var quebrada = Semear('c');
        var boa = Semear('d');
        _conversor.Conversao = p => throw new InvalidOperationException("WPF falhou");
        var servico = Servico();
        await servico.ObterAsync(quebrada.Id, CancellationToken.None);
        var primeiros = await EsperarEventos(1);

        _conversor.Conversao = _ => [0xFF, 0xD8, 0xFF, 0xD9];
        await servico.ObterAsync(boa.Id, CancellationToken.None);
        var todos = await EsperarEventos(2);

        Assert.Equal(EstadoDaCapa.Desenhada, primeiros[0].Capa.Estado);
        Assert.Equal(EstadoDaCapa.Pronta, todos[1].Capa.Estado);
        Assert.Equal(boa.Id, todos[1].Livro);
    }

    [Fact]
    public async Task Cache_que_nao_grava_disco_cheio_vira_capa_desenhada()
    {
        var livro = Semear();
        _cache.FalharAoGravar = true;

        await Servico().ObterAsync(livro.Id, CancellationToken.None);
        var eventos = await EsperarEventos(1);

        Assert.Equal(EstadoDaCapa.Desenhada, eventos[0].Capa.Estado);
    }

    [Fact]
    public async Task Pagina_em_branco_e_mostrada_assim_mesmo()
    {
        var livro = Semear();
        _renderizador.Resposta = () => Resultado<PaginaRenderizada>.Ok(new PaginaRenderizada(2, 2, new byte[16], 0));
        var servico = Servico();

        await servico.ObterAsync(livro.Id, CancellationToken.None);
        var eventos = await EsperarEventos(1);

        Assert.Equal(EstadoDaCapa.Pronta, eventos[0].Capa.Estado);
        Assert.Single(_cache.Gravados);
    }

    [Fact]
    public async Task Sem_o_PDF_e_sem_cache_e_desenhada_e_o_extrator_nao_e_chamado()
    {
        var livro = Semear(comPdf: false);

        var capa = await Servico().ObterAsync(livro.Id, CancellationToken.None);
        await Task.Delay(100);

        Assert.Equal(EstadoDaCapa.Desenhada, capa.Estado);
        Assert.Equal(0, _renderizador.Chamadas);
    }

    [Fact]
    public async Task Sem_o_PDF_mas_com_cache_a_imagem_fica()
    {
        var livro = Semear(comPdf: false);
        _cache.Itens[Chave('a', 1)] = [1];

        var capa = await Servico().ObterAsync(livro.Id, CancellationToken.None);

        Assert.Equal(EstadoDaCapa.Pronta, capa.Estado);
    }

    [Fact]
    public async Task PDF_alterado_ainda_nao_aceito_sem_cache_nao_gera_capa_nova()
    {
        var livro = Semear();
        _arquivos.Arquivos[livro.ArquivoRelativo] = new ObservacaoDoArquivo(Tamanho + 1, DateTimeOffset.UnixEpoch);

        var capa = await Servico().ObterAsync(livro.Id, CancellationToken.None);
        await Task.Delay(100);

        Assert.Equal(EstadoDaCapa.Desenhada, capa.Estado);
        Assert.Equal(0, _renderizador.Chamadas);
    }

    [Fact]
    public async Task PDF_alterado_com_cache_mantem_a_miniatura_que_ja_existe()
    {
        var livro = Semear();
        _arquivos.Arquivos[livro.ArquivoRelativo] = new ObservacaoDoArquivo(Tamanho + 1, DateTimeOffset.UnixEpoch);
        _cache.Itens[Chave('a', 1)] = [1];

        var capa = await Servico().ObterAsync(livro.Id, CancellationToken.None);

        Assert.Equal(EstadoDaCapa.Pronta, capa.Estado);
    }

    [Fact]
    public async Task Capa_desenhada_escolhida_nao_usa_cache_nem_extrator()
    {
        var livro = Semear(capa: EscolhaDaCapa.Desenhada);
        _cache.Itens[Chave('a', 1)] = [1];

        var capa = await Servico().ObterAsync(livro.Id, CancellationToken.None);

        Assert.Equal(EstadoDaCapa.Desenhada, capa.Estado);
        Assert.Equal(0, _renderizador.Chamadas);
    }

    [Fact]
    public async Task Livro_inexistente_e_desenhada_sem_lancar()
    {
        var capa = await Servico().ObterAsync(LivroId.Novo(DateTimeOffset.UnixEpoch), CancellationToken.None);

        Assert.Equal(EstadoDaCapa.Desenhada, capa.Estado);
    }

    [Fact]
    public async Task Fila_cheia_deixa_a_capa_desenhada_e_a_proxima_consulta_pede_de_novo()
    {
        var a = Semear('1');
        var b = Semear('2');
        var c = Semear('3');
        _renderizador.Portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var servico = Servico(new OpcoesDoServicoDeCapas { CapacidadeDaFila = 1 });

        var capaA = await servico.ObterAsync(a.Id, CancellationToken.None);
        await _renderizador.Comecou.Task.WaitAsync(TimeSpan.FromSeconds(10)); // A saiu da fila e esta no extrator
        var capaB = await servico.ObterAsync(b.Id, CancellationToken.None); // ocupa a unica vaga da fila
        var capaC = await servico.ObterAsync(c.Id, CancellationToken.None); // fila cheia

        Assert.Equal(EstadoDaCapa.Gerando, capaA.Estado);
        Assert.Equal(EstadoDaCapa.Gerando, capaB.Estado);
        Assert.Equal(EstadoDaCapa.Desenhada, capaC.Estado);

        _renderizador.Portao.SetResult();
        await EsperarEventos(2);
        var denovo = await servico.ObterAsync(c.Id, CancellationToken.None);
        var eventos = await EsperarEventos(3);

        Assert.Equal(EstadoDaCapa.Gerando, denovo.Estado);
        Assert.Equal(3, eventos.Count);
        Assert.Equal([a.Id, b.Id, c.Id], eventos.Select(e => e.Livro).ToList());
    }

    [Fact]
    public async Task Uma_geracao_por_vez_na_ordem_dos_pedidos()
    {
        var livros = Enumerable.Range(0, 4).Select(i => Semear((char)('4' + i))).ToList();
        var servico = Servico();

        foreach (var livro in livros)
        {
            await servico.ObterAsync(livro.Id, CancellationToken.None);
        }

        var eventos = await EsperarEventos(4);

        Assert.Equal(livros.Select(l => l.Id).ToList(), eventos.Select(e => e.Livro).ToList());
        Assert.Equal(4, _renderizador.Chamadas);
    }

    [Fact]
    public async Task Ouvinte_que_lanca_nao_derruba_o_trabalhador()
    {
        var um = Semear('8');
        var outro = Semear('9');
        var servico = Servico();
        var chamadas = 0;
        servico.CapaPronta += (_, _) =>
        {
            if (Interlocked.Increment(ref chamadas) == 1)
            {
                throw new InvalidOperationException("ouvinte ruim");
            }
        };

        await servico.ObterAsync(um.Id, CancellationToken.None);
        await servico.ObterAsync(outro.Id, CancellationToken.None);

        Assert.Equal(2, (await EsperarEventos(2)).Count);
    }

    [Fact]
    public async Task Varredura_de_orfaos_apaga_so_o_hash_que_nenhum_livro_tem()
    {
        _cache.Itens[Chave('a', 1)] = [1];
        _cache.Itens[Chave('a', 5)] = [1];
        _cache.Itens[Chave('b', 1)] = [1];
        _referencias.Itens.Add(new ReferenciaDoArquivo(LivroId.Novo(DateTimeOffset.UnixEpoch), "livros/x/a.pdf", 1, new HashSha256(new string('a', 64)), DateTimeOffset.UnixEpoch));

        var apagados = await Servico().VarrerOrfaosAsync(CancellationToken.None);

        Assert.Equal(1, apagados);
        Assert.Equal([Chave('a', 1), Chave('a', 5)], _cache.Itens.Keys.OrderBy(k => k.Pagina).ToList());
    }

    [Fact]
    public async Task Varredura_sem_conseguir_ler_o_banco_nao_apaga_nada()
    {
        _cache.Itens[Chave('a', 1)] = [1];
        _referencias.Falhar = true;

        var apagados = await Servico().VarrerOrfaosAsync(CancellationToken.None);

        Assert.Equal(0, apagados);
        Assert.Single(_cache.Itens);
    }

    [Fact]
    public void Construtor_recusa_nulos_e_fila_sem_capacidade()
    {
        Assert.Throws<ArgumentNullException>(() => new ServicoDeCapas(
            null!, _referencias, _arquivos, new ArmazenamentoFalso(new Trilha()), _cache, _renderizador, _conversor, _relogio, new LogEmLista<ServicoDeCapas>()));
        Assert.Throws<ArgumentOutOfRangeException>(() => Servico(new OpcoesDoServicoDeCapas { CapacidadeDaFila = 0 }));
    }

    [Fact]
    public void Chave_do_cache_e_hash_pagina_e_altura_sem_dado_do_usuario()
    {
        var chave = new ChaveDaCapa(new HashSha256(new string('a', 64)), 12);

        Assert.Equal($"{new string('a', 64)}-p12-h336.jpg", chave.NomeDoArquivo);
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaveDaCapa(new HashSha256(new string('a', 64)), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChaveDaCapa(new HashSha256(new string('a', 64)), 1, 0));
    }
}
