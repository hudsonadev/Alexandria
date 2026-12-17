using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Alexandria.Application.Capas;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Desktop.Servicos;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Estante;

internal sealed class ServicoDeCapasFalso : IServicoDeCapas
{
    public Dictionary<LivroId, CapaDoCache> Respostas { get; } = [];

    public List<LivroId> Pedidos { get; } = [];

    public event EventHandler<CapaProntaEventArgs>? CapaPronta;

    public Task<CapaDoCache> ObterAsync(LivroId id, CancellationToken ct)
    {
        lock (Pedidos)
        {
            Pedidos.Add(id);
        }

        return Task.FromResult(Respostas.TryGetValue(id, out var capa) ? capa : CapaDoCache.Desenhada);
    }

    public Task<int> VarrerOrfaosAsync(CancellationToken ct) => Task.FromResult(0);

    public void Terminar(LivroId id, CapaDoCache capa) => CapaPronta?.Invoke(this, new CapaProntaEventArgs(id, capa));
}

internal static class JpegsDeTeste
{
    /// <summary>Um JPEG liso de <paramref name="largura"/> x <paramref name="altura"/> em uma pasta temporaria dos testes.</summary>
    public static CapaDoCache Criar(string pasta, int largura, int altura)
    {
        Directory.CreateDirectory(pasta);
        var pixels = new byte[largura * altura * 4];
        Array.Fill(pixels, (byte)180);
        var bitmap = BitmapSource.Create(largura, altura, 96, 96, PixelFormats.Bgra32, null, pixels, largura * 4);
        var encoder = new JpegBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var caminho = Path.Combine(pasta, Guid.NewGuid().ToString("N") + ".jpg");
        using (var arquivo = File.Create(caminho))
        {
            encoder.Save(arquivo);
        }

        return new CapaDoCache(EstadoDaCapa.Pronta, caminho, largura, altura);
    }
}

/// <summary>Tamanhos e estados da capa nos tres lugares (CAPA-DO-LIVRO 2.1 e 3.1).</summary>
public sealed class CapaVisivelTests
{
    [Theory]
    [InlineData(LugarDaCapa.Grade, 120, 168)]
    [InlineData(LugarDaCapa.Continuar, 100, 144)]
    [InlineData(LugarDaCapa.Edicao, 72, 101)]
    public void Sem_imagem_a_caixa_tem_a_largura_da_capa_desenhada(LugarDaCapa lugar, double largura, double altura)
    {
        var capa = new CapaVisivel(lugar);

        Assert.Equal(largura, capa.Largura);
        Assert.Equal(altura, capa.Altura);
        Assert.False(capa.TemImagem);
        Assert.False(capa.ForaDaFaixa);
    }

    [Theory]
    // Razao 0,702 (A4 aproximado): round(168 x 0,705) = 118; 0,773 = 130; paisagem e retrato muito estreito ficam presos a faixa e saem dela.
    [InlineData(LugarDaCapa.Grade, 236, 336, 118, false)]
    [InlineData(LugarDaCapa.Grade, 260, 336, 130, false)]
    [InlineData(LugarDaCapa.Grade, 433, 336, 132, true)]
    [InlineData(LugarDaCapa.Grade, 100, 336, 100, true)]
    [InlineData(LugarDaCapa.Continuar, 236, 336, 101, false)]
    [InlineData(LugarDaCapa.Continuar, 433, 336, 113, true)]
    [InlineData(LugarDaCapa.Edicao, 236, 336, 71, false)]
    [InlineData(LugarDaCapa.Edicao, 433, 336, 79, true)]
    public void Com_imagem_a_largura_segue_a_pagina_dentro_da_faixa_do_lugar(LugarDaCapa lugar, int larguraDoJpeg, int alturaDoJpeg, double largura, bool foraDaFaixa)
    {
        var capa = new CapaVisivel(lugar);
        var imagem = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Gray8, null, new byte[1], 1);

        capa.Definir(imagem, larguraDoJpeg, alturaDoJpeg, animar: false);

        Assert.True(capa.TemImagem);
        Assert.Equal(largura, capa.Largura);
        Assert.Equal(foraDaFaixa, capa.ForaDaFaixa);
    }

    [Fact]
    public void Limpar_volta_a_capa_desenhada_sem_fade()
    {
        var capa = new CapaVisivel(LugarDaCapa.Grade);
        capa.Definir(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Gray8, null, new byte[1], 1), 433, 336, animar: true);
        Assert.True(capa.AnimarEntrada);

        capa.Limpar();

        Assert.False(capa.TemImagem);
        Assert.False(capa.AnimarEntrada);
        Assert.False(capa.ForaDaFaixa);
        Assert.Equal(120, capa.Largura);
    }
}

/// <summary>O gerente das capas: do cache sem fade, gerada agora com fade de 200 ms (sem fade com movimento reduzido), falhas viram a capa desenhada.</summary>
[Collection(ColecaoWpf.Nome)]
public sealed class GerenteDeCapasTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "alexandria-tests", "capas-" + Guid.NewGuid().ToString("N"));
    private readonly ServicoDeCapasFalso _servico = new();
    private bool _movimento = true;

    private GerenteDeCapas Gerente() => new(_servico, new DespachanteImediato(), NullLogger.Instance, () => _movimento, () => 1.0);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_pasta, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task Capa_do_cache_aparece_sem_animacao()
    {
        using var gerente = Gerente();
        var id = LivroId.Novo();
        _servico.Respostas[id] = JpegsDeTeste.Criar(_pasta, 236, 336);
        var alvo = new CapaVisivel(LugarDaCapa.Grade);

        gerente.Pedir(id, alvo);
        await gerente.AguardarAsync();

        Assert.True(alvo.TemImagem);
        Assert.False(alvo.AnimarEntrada);
        Assert.Equal(118, alvo.Largura);
    }

    [Fact]
    public async Task Capa_gerada_agora_entra_com_fade_e_so_se_o_movimento_esta_permitido()
    {
        using var gerente = Gerente();
        var id = LivroId.Novo();
        _servico.Respostas[id] = CapaDoCache.Gerando;
        var alvo = new CapaVisivel(LugarDaCapa.Grade);
        gerente.Pedir(id, alvo);
        await gerente.AguardarAsync();
        Assert.False(alvo.TemImagem); // enquanto gera, a capa desenhada, sem spinner
        Assert.Equal(1, gerente.EmGeracao);

        _servico.Terminar(id, JpegsDeTeste.Criar(_pasta, 236, 336));

        Assert.True(alvo.TemImagem);
        Assert.True(alvo.AnimarEntrada);

        // Movimento reduzido: a mesma troca, sem fade.
        _movimento = false;
        var outro = LivroId.Novo();
        _servico.Respostas[outro] = CapaDoCache.Gerando;
        var alvo2 = new CapaVisivel(LugarDaCapa.Grade);
        gerente.Pedir(outro, alvo2);
        await gerente.AguardarAsync();
        _servico.Terminar(outro, JpegsDeTeste.Criar(_pasta, 236, 336));

        Assert.True(alvo2.TemImagem);
        Assert.False(alvo2.AnimarEntrada);
    }

    [Fact]
    public async Task Falha_ao_gerar_deixa_a_capa_desenhada()
    {
        using var gerente = Gerente();
        var id = LivroId.Novo();
        _servico.Respostas[id] = CapaDoCache.Gerando;
        var alvo = new CapaVisivel(LugarDaCapa.Grade);
        gerente.Pedir(id, alvo);
        await gerente.AguardarAsync();

        _servico.Terminar(id, CapaDoCache.Desenhada);

        Assert.False(alvo.TemImagem);
        Assert.Equal(120, alvo.Largura);
    }

    [Fact]
    public async Task Escolha_capa_desenhada_nem_consulta_o_servico()
    {
        using var gerente = Gerente();
        var alvo = new CapaVisivel(LugarDaCapa.Grade);

        gerente.Pedir(LivroId.Novo(), alvo, podeTerImagem: false);
        await gerente.AguardarAsync();

        Assert.Empty(_servico.Pedidos);
        Assert.False(alvo.TemImagem);
    }

    [Fact]
    public async Task Um_arquivo_que_nao_decodifica_deixa_a_capa_desenhada_sem_excecao()
    {
        using var gerente = Gerente();
        var id = LivroId.Novo();
        var ruim = Path.Combine(_pasta, "ruim.jpg");
        Directory.CreateDirectory(_pasta);
        File.WriteAllText(ruim, "isto nao e um jpeg");
        _servico.Respostas[id] = new CapaDoCache(EstadoDaCapa.Pronta, ruim, 237, 336);
        var alvo = new CapaVisivel(LugarDaCapa.Grade);

        gerente.Pedir(id, alvo);
        await gerente.AguardarAsync();

        Assert.False(alvo.TemImagem);
    }

    [Fact]
    public async Task Trocar_a_pagina_da_capa_pede_de_novo_e_a_resposta_atrasada_nao_desfaz_a_nova()
    {
        using var gerente = Gerente();
        var id = LivroId.Novo();
        _servico.Respostas[id] = JpegsDeTeste.Criar(_pasta, 236, 336);
        var alvo = new CapaVisivel(LugarDaCapa.Grade);
        gerente.Pedir(id, alvo);
        await gerente.AguardarAsync();
        Assert.Equal(118, alvo.Largura);

        _servico.Respostas[id] = JpegsDeTeste.Criar(_pasta, 433, 336); // pagina de paisagem
        gerente.Pedir(id, alvo);
        await gerente.AguardarAsync();

        Assert.Equal(132, alvo.Largura);
        Assert.True(alvo.ForaDaFaixa);
        Assert.Equal(2, _servico.Pedidos.Count);
    }
}

/// <summary>A capa na grade e no Continuar pela Estante; o nome acessivel nao muda com a imagem.</summary>
[Collection(ColecaoWpf.Nome)]
public sealed class CapasNaEstanteTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "alexandria-tests", "estante-capas-" + Guid.NewGuid().ToString("N"));
    private readonly ServicoDeCapasFalso _servico = new();
    private readonly ConsultarFalsa _consultar = new();
    private readonly RelogioManual _relogio = new();

    private EstanteViewModel Estante() => new(
        _consultar, new PrevisaoFalsa(), new RemoverFalso(), new EditarFalso(), new ImportarFalso(), new DespachanteImediato(), new SeletorFalso(), new ExploradorFalso(), _relogio,
        NullLogger<EstanteViewModel>.Instance, _servico);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_pasta, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task Cada_livro_da_grade_e_o_Continuar_recebem_a_imagem_do_seu_lugar()
    {
        using var estante = Estante();
        var livro = Dados.Resumo("Meditações", "Marco Aurélio", pagina: 10);
        var outro = Dados.Resumo("Odisseia", "Homero");
        _servico.Respostas[livro.Id] = JpegsDeTeste.Criar(_pasta, 236, 336);
        _consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.EstadoComContinuar(livro, livro, outro));

        await estante.CarregarAsync();
        await estante.GerenteDeCapas!.AguardarAsync();

        Assert.Equal(118, estante.Livros[0].Capa.Largura);
        Assert.True(estante.Livros[0].Capa.TemImagem);
        Assert.False(estante.Livros[1].Capa.TemImagem);
        Assert.Equal(120, estante.Livros[1].Capa.Largura);
        Assert.True(estante.CapaDoContinuar.TemImagem);
        Assert.Equal(101, estante.CapaDoContinuar.Largura); // 144 x 0,702, na faixa 86 a 113
    }

    [Fact]
    public async Task O_nome_acessivel_do_livro_nao_muda_com_a_imagem()
    {
        using var estante = Estante();
        var livro = Dados.Resumo("Meditações", "Marco Aurélio", total: 340, pagina: 112);
        _consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(livro));
        await estante.CarregarAsync();
        var antes = estante.Livros[0].NomeAcessivel;

        _servico.Respostas[livro.Id] = JpegsDeTeste.Criar(_pasta, 236, 336);
        var comNovaCapa = livro with { Capa = EscolhaDaCapa.DaPagina(37) }; // a consulta de depois da escolha no Leitor
        _consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(comNovaCapa));
        estante.AoMudarACapa(livro.Id);
        await Cenario.AguardarAsync(() => _servico.Pedidos.Count > 1, "a lista recarregada pediu a capa nova");
        await estante.GerenteDeCapas!.AguardarAsync();

        Assert.Equal("Meditações, Marco Aurélio, 33% lido", antes);
        Assert.Equal(antes, estante.Livros[0].NomeAcessivel);
        Assert.True(estante.Livros[0].Capa.TemImagem);
    }

    [Fact]
    public async Task Escolha_de_capa_desenhada_no_resumo_nao_consulta_o_servico()
    {
        using var estante = Estante();
        var livro = Dados.Resumo("Meditações") with { Capa = EscolhaDaCapa.Desenhada };
        _consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(livro));

        await estante.CarregarAsync();
        await estante.GerenteDeCapas!.AguardarAsync();

        Assert.Empty(_servico.Pedidos);
        Assert.False(estante.Livros[0].Capa.TemImagem);
    }

    [Fact]
    public async Task Sem_o_servico_de_capas_tudo_continua_como_antes()
    {
        using var estante = new EstanteViewModel(
            _consultar, new PrevisaoFalsa(), new RemoverFalso(), new EditarFalso(), new ImportarFalso(), new DespachanteImediato(), new SeletorFalso(), new ExploradorFalso(), _relogio,
            NullLogger<EstanteViewModel>.Instance);
        _consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(Dados.Resumo("Meditações")));

        await estante.CarregarAsync();

        Assert.Single(estante.Livros);
        Assert.False(estante.Livros[0].Capa.TemImagem);
    }
}

/// <summary>A secao "Capa" de Editar informacoes: opcoes, textos exatos, regra de "Pagina N", salvar.</summary>
public sealed class CapaNaEdicaoTests
{
    private sealed class DefinirFalso : IDefinirCapaDoLivro
    {
        public List<EscolhaDaCapa> Escolhas { get; } = [];

        public bool Falhar { get; set; }

        public Task<Resultado<CapaDoLivro>> ExecutarAsync(LivroId id, EscolhaDaCapa escolha, CancellationToken ct)
        {
            if (Falhar)
            {
                return Task.FromResult(Resultado<CapaDoLivro>.Falha(Dados.Erro(CodigosDeErro.Capa.PaginaForaDoLivro)));
            }

            Escolhas.Add(escolha);
            return Task.FromResult(Resultado<CapaDoLivro>.Ok(new CapaDoLivro(id, escolha, 340)));
        }

        public Task<Resultado<CapaDoLivro>> EscolherPaginaAsync(LivroId id, int pagina, CancellationToken ct) => throw new NotSupportedException();
    }

    private static DadosDaCapaDesenhada Desenhada() => new(PaletaDeCapa.DeDigitalizado, "MEDITAÇÕES", "Marco Aurélio");

    private static CapaNaEdicaoViewModel Criar(EscolhaDaCapa salva, DefinirFalso definir, int total = 340) =>
        new(LivroId.Novo(), new CapaDoLivro(LivroId.Novo(), salva, total), Desenhada(), definir, null);

    [Fact]
    public void Os_textos_sao_os_do_desenho()
    {
        Assert.Equal("Capa", CapaNaEdicaoViewModel.Rotulo);
        Assert.Equal("Página 1", CapaNaEdicaoViewModel.TextoDaPagina1);
        Assert.Equal("escolhida no Leitor", CapaNaEdicaoViewModel.DicaDaPaginaEscolhida);
        Assert.Equal("Capa desenhada", CapaNaEdicaoViewModel.TextoDaCapaDesenhada);
        Assert.Equal("título e autor", CapaNaEdicaoViewModel.DicaDaCapaDesenhada);
        Assert.Equal("Outra página: abra o livro, clique com o botão direito na página e escolha “Usar esta página como capa”.", CapaNaEdicaoViewModel.TextoDeAjuda);
    }

    [Fact]
    public void Pagina_N_so_aparece_quando_a_capa_salva_e_outra_pagina_que_ainda_existe()
    {
        var padrao = Criar(EscolhaDaCapa.Primeira, new DefinirFalso());
        var outra = Criar(EscolhaDaCapa.DaPagina(37), new DefinirFalso());
        var desenhada = Criar(EscolhaDaCapa.Desenhada, new DefinirFalso());
        var ausente = Criar(EscolhaDaCapa.DaPagina(500), new DefinirFalso(), total: 340);

        Assert.False(padrao.TemPaginaEscolhida);
        Assert.True(padrao.EhPrimeira);
        Assert.True(outra.TemPaginaEscolhida);
        Assert.Equal("Página 37", outra.TextoDaPaginaEscolhida);
        Assert.True(outra.EhPagina);
        Assert.True(desenhada.EhDesenhada);
        Assert.False(ausente.TemPaginaEscolhida); // o PDF atual nao tem a pagina: mostra a 1
        Assert.True(ausente.EhPrimeira);
    }

    [Fact]
    public void Marcar_uma_opcao_desmarca_as_outras_e_o_radio_de_pagina_N_nao_marca_sem_pagina()
    {
        var capa = Criar(EscolhaDaCapa.Primeira, new DefinirFalso());

        capa.EhDesenhada = true;
        Assert.False(capa.EhPrimeira);
        Assert.True(capa.EhDesenhada);
        Assert.True(capa.Mudou);

        capa.EhPagina = true; // sem pagina escolhida nao ha o que marcar
        Assert.True(capa.EhDesenhada);

        capa.EhPrimeira = true;
        Assert.False(capa.Mudou);
    }

    [Fact]
    public async Task Salvar_sem_mudar_nada_nao_grava()
    {
        var definir = new DefinirFalso();
        var capa = Criar(EscolhaDaCapa.DaPagina(37), definir);

        var resultado = await capa.SalvarAsync();

        Assert.True(resultado.Sucesso);
        Assert.Empty(definir.Escolhas);
    }

    [Fact]
    public async Task Salvar_grava_a_opcao_marcada()
    {
        var definir = new DefinirFalso();
        var capa = Criar(EscolhaDaCapa.DaPagina(37), definir);

        capa.EhPrimeira = true;
        await capa.SalvarAsync();
        capa.EhDesenhada = true;
        await capa.SalvarAsync();
        capa.EhPagina = true;
        await capa.SalvarAsync();

        Assert.Equal([EscolhaDaCapa.Primeira, EscolhaDaCapa.Desenhada, EscolhaDaCapa.DaPagina(37)], definir.Escolhas);
    }

    [Fact]
    public async Task Cancelar_o_dialogo_nao_grava_nada()
    {
        var definir = new DefinirFalso();
        var capa = Criar(EscolhaDaCapa.Primeira, definir);
        var dialogo = new EdicaoViewModel("Meditações", "Marco Aurélio", _ => Task.FromResult(Resultado<Livro>.Ok(Dados.Livro("x"))), capa);

        capa.EhDesenhada = true;
        dialogo.Cancelar();

        Assert.Empty(definir.Escolhas);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Salvar_o_dialogo_grava_titulo_e_autor_primeiro_e_a_capa_depois_e_uma_falha_da_capa_nao_regrava_os_campos()
    {
        var definir = new DefinirFalso();
        var capa = Criar(EscolhaDaCapa.Primeira, definir);
        var chamadas = 0;
        var dialogo = new EdicaoViewModel("Meditações", "Marco Aurélio", _ =>
        {
            chamadas++;
            return Task.FromResult(Resultado<Livro>.Ok(Dados.Livro("x")));
        }, capa);
        capa.EhDesenhada = true;
        definir.Falhar = true;

        await dialogo.SalvarCommand.ExecuteAsync(null);
        Assert.Equal(1, chamadas);
        Assert.Equal("Não deu para salvar. Nada foi alterado. Tente de novo.", dialogo.MensagemGeral);
        Assert.True(dialogo.Salvou); // os campos ja foram gravados: a Estante recarrega

        definir.Falhar = false;
        await dialogo.SalvarCommand.ExecuteAsync(null);
        Assert.Equal(1, chamadas); // nao regravou os campos
        Assert.Equal([EscolhaDaCapa.Desenhada], definir.Escolhas);
        Assert.True(dialogo.TemCapa);
    }

    [Fact]
    public void Sem_a_secao_o_dialogo_e_o_de_antes()
    {
        var dialogo = new EdicaoViewModel("Meditações", null, _ => Task.FromResult(Resultado<Livro>.Ok(Dados.Livro("x"))));

        Assert.False(dialogo.TemCapa);
        Assert.Null(dialogo.Capa);
    }
}
