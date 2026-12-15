using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Estante;

public sealed class EstanteViewModelTests
{
    [Fact]
    public void Antes_da_primeira_carga_a_tela_esta_carregando()
    {
        using var c = new Cenario();

        Assert.Equal(ModoDaTela.Carregando, c.Estante.Modo);
        Assert.False(c.Estante.MostrarControlesDaBarra);
    }

    [Fact]
    public void Abrindo_a_biblioteca_so_aparece_depois_de_300_ms()
    {
        using var c = new Cenario();
        var mudou = new List<string?>();
        c.Estante.PropertyChanged += (_, e) => mudou.Add(e.PropertyName);

        Assert.False(c.Estante.MostrarCarregando);
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(299));
        Assert.False(c.Estante.MostrarCarregando); // carga rapida: a tela nao pisca
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(1));

        Assert.True(c.Estante.MostrarCarregando);
        Assert.Contains(nameof(EstanteViewModel.MostrarCarregando), mudou);
        Assert.Equal(TimeSpan.FromMilliseconds(300), EstanteViewModel.AtrasoDoCarregando);
    }

    [Fact]
    public async Task Carga_que_termina_antes_dos_300_ms_nunca_mostra_Abrindo_a_biblioteca()
    {
        using var c = new Cenario();
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(200));

        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações")));
        c.Relogio.Avancar(TimeSpan.FromSeconds(5));

        Assert.Equal(ModoDaTela.Lista, c.Estante.Modo);
        Assert.False(c.Estante.MostrarCarregando);
    }

    [Fact]
    public async Task Tentar_de_novo_volta_ao_carregando_e_o_atraso_de_300_ms_recomeca()
    {
        using var c = new Cenario();
        c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Falha(Dados.Erro(CodigosDeErro.Persistencia.FalhaAoLer));
        await c.Estante.CarregarAsync();
        Assert.Equal(ModoDaTela.ErroDeCarga, c.Estante.Modo);
        c.Relogio.Avancar(TimeSpan.FromSeconds(1)); // o relogio velho nao conta para a nova espera

        var liberar = new TaskCompletionSource();
        c.Consultar.Antes = async _ => await liberar.Task;
        var tentativa = c.Estante.CarregarCommand.ExecuteAsync(null);
        await Cenario.AguardarAsync(() => c.Consultar.Consultas.Count == 2, "nova tentativa em andamento");

        Assert.Equal(ModoDaTela.Carregando, c.Estante.Modo);
        Assert.False(c.Estante.MostrarErroDeCarga);
        Assert.False(c.Estante.MostrarCarregando);
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(300));
        Assert.True(c.Estante.MostrarCarregando);

        c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(Dados.Resumo("Meditações")));
        liberar.SetResult();
        await tentativa;

        Assert.Equal(ModoDaTela.Lista, c.Estante.Modo);
        Assert.False(c.Estante.MostrarCarregando);
    }

    [Fact]
    public async Task Sem_livros_mostra_a_estante_vazia_so_com_a_marca_na_barra()
    {
        using var c = new Cenario();

        await c.CarregarCom(Dados.Vazio());

        Assert.Equal(ModoDaTela.Vazia, c.Estante.Modo);
        Assert.True(c.Estante.MostrarVazia);
        Assert.False(c.Estante.MostrarControlesDaBarra);
        Assert.False(c.Estante.MostrarFaixaContinuar);
        Assert.Empty(c.Estante.Livros);
    }

    [Fact]
    public async Task Com_livros_mostra_a_grade_e_o_total_no_cabecalho()
    {
        using var c = new Cenario();

        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações"), Dados.Resumo("A República"), Dados.Resumo("Odisseia")));

        Assert.Equal(ModoDaTela.Lista, c.Estante.Modo);
        Assert.True(c.Estante.MostrarGrade);
        Assert.True(c.Estante.MostrarControlesDaBarra);
        Assert.Equal(["Meditações", "A República", "Odisseia"], c.Estante.Livros.Select(l => l.Titulo));
        Assert.Equal("3 livros", c.Estante.CabecalhoDaLista);
        Assert.Null(c.Estante.Continuar);
    }

    [Fact]
    public async Task Um_so_livro_usa_o_singular_no_cabecalho()
    {
        using var c = new Cenario();

        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações")));

        Assert.Equal("1 livro", c.Estante.CabecalhoDaLista);
    }

    [Fact]
    public async Task A_faixa_Continuar_aparece_com_posicao_e_quando_leu()
    {
        using var c = new Cenario();
        var ontem = new DateTimeOffset(2026, 12, 11, 22, 40, 0, TimeSpan.Zero);
        var meditacoes = Dados.Resumo("Meditações", "Marco Aurélio", total: 340, pagina: 112, lidoEm: ontem);

        await c.CarregarCom(Dados.EstadoComContinuar(meditacoes, meditacoes, Dados.Resumo("Odisseia")));

        Assert.True(c.Estante.MostrarFaixaContinuar);
        Assert.Equal("Meditações", c.Estante.Continuar!.Titulo);
        Assert.Equal("p. 112 de 340", c.Estante.Continuar.Posicao);
        Assert.Equal("Lido ontem, 22:40", c.Estante.Continuar.Quando);
        Assert.Equal(33, c.Estante.Continuar.PercentualLido);
    }

    [Fact]
    public async Task Sem_livro_aberto_nao_ha_faixa_Continuar()
    {
        using var c = new Cenario();

        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações")));

        Assert.False(c.Estante.MostrarFaixaContinuar);
    }

    [Fact]
    public async Task Falha_na_primeira_leitura_mostra_o_erro_e_tentar_de_novo_recupera()
    {
        using var c = new Cenario();
        c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Falha(Dados.Erro(CodigosDeErro.Persistencia.FalhaAoLer));

        await c.Estante.CarregarAsync();

        Assert.Equal(ModoDaTela.ErroDeCarga, c.Estante.Modo);
        Assert.Equal("Nada foi alterado.", c.Estante.MensagemDeErroDeCarga);

        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações")));

        Assert.Equal(ModoDaTela.Lista, c.Estante.Modo);
    }

    [Fact]
    public async Task Excecao_inesperada_na_leitura_nao_derruba_a_tela()
    {
        using var c = new Cenario();
        c.Consultar.Resposta = _ => throw new InvalidOperationException("defeito");

        await c.Estante.CarregarAsync();

        Assert.Equal(ModoDaTela.ErroDeCarga, c.Estante.Modo);
    }

    [Fact]
    public async Task Falha_numa_recarga_com_a_lista_na_tela_mantem_a_lista_e_avisa()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações")));
        c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Falha(Dados.Erro(CodigosDeErro.Persistencia.FalhaAoLer));

        await c.Estante.CarregarAsync();

        Assert.Equal(ModoDaTela.Lista, c.Estante.Modo);
        Assert.Single(c.Estante.Livros);
        var aviso = Assert.Single(c.Estante.Avisos.Ativos);
        Assert.True(aviso.EhErro);
    }

    [Fact]
    public async Task Recarregar_atualiza_os_itens_no_lugar_sem_trocar_as_instancias()
    {
        using var c = new Cenario();
        var id = LivroId.Novo();
        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações", id: id), Dados.Resumo("Odisseia")));
        var primeiro = c.Estante.Livros[0];

        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações (2ª ed.)", total: 100, pagina: 50, id: id), Dados.Resumo("Odisseia")));

        Assert.Same(primeiro, c.Estante.Livros[0]);
        Assert.Equal("Meditações (2ª ed.)", primeiro.Titulo);
        Assert.Equal(50, primeiro.PercentualLido);
    }

    [Fact]
    public async Task Recarregar_reordena_e_remove_sem_duplicar()
    {
        using var c = new Cenario();
        var a = Dados.Resumo("A");
        var b = Dados.Resumo("B");
        var d = Dados.Resumo("D");
        await c.CarregarCom(Dados.Estado(a, b, d));

        await c.CarregarCom(Dados.Estado(d, Dados.Resumo("C"), a));

        Assert.Equal(["D", "C", "A"], c.Estante.Livros.Select(l => l.Titulo));
    }

    [Fact]
    public async Task Abrir_livro_dispara_o_evento_com_o_id_e_nao_faz_mais_nada()
    {
        using var c = new Cenario();
        var id = LivroId.Novo();
        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações", id: id)));
        LivroId? aberto = null;
        c.Estante.AbrirLivroSolicitado += (_, livro) => aberto = livro;

        c.Estante.Livros[0].AbrirCommand.Execute(null);

        Assert.Equal(id, aberto);
    }

    [Fact]
    public async Task Abrir_a_faixa_Continuar_dispara_o_evento()
    {
        using var c = new Cenario();
        var id = LivroId.Novo();
        var livro = Dados.Resumo("Meditações", pagina: 3, lidoEm: Dados.Base, id: id);
        await c.CarregarCom(Dados.EstadoComContinuar(livro, livro));
        LivroId? aberto = null;
        c.Estante.AbrirLivroSolicitado += (_, l) => aberto = l;

        c.Estante.AbrirContinuarCommand.Execute(null);

        Assert.Equal(id, aberto);
    }

    [Fact]
    public async Task Ordenar_consulta_com_o_campo_e_a_direcao_escolhidos()
    {
        using var c = new Cenario();
        await c.CarregarCom(Dados.Estado(Dados.Resumo("A")));

        c.Estante.DefinirOrdenacaoCommand.Execute(c.Estante.OpcoesDeOrdenacao.Single(o => o.Campo == CampoDeOrdenacao.Titulo));
        await Cenario.AguardarAsync(() => c.Consultar.Consultas.Count == 2, "segunda consulta");

        var consulta = c.Consultar.Consultas[^1];
        Assert.Equal(CampoDeOrdenacao.Titulo, consulta.Campo);
        Assert.Equal(DirecaoDaOrdenacao.Crescente, consulta.Direcao);
        Assert.Equal("Ordenar: Título (A a Z)", c.Estante.RotuloDaOrdenacao);
    }

    [Fact]
    public async Task A_ordenacao_padrao_e_lidos_recentemente()
    {
        using var c = new Cenario();

        await c.CarregarCom(Dados.Vazio());

        Assert.Equal(CampoDeOrdenacao.LidoEm, c.Consultar.Consultas[0].Campo);
        Assert.Equal(DirecaoDaOrdenacao.Decrescente, c.Consultar.Consultas[0].Direcao);
        Assert.Equal("Ordenar: Lidos recentemente", c.Estante.RotuloDaOrdenacao);
    }
}
