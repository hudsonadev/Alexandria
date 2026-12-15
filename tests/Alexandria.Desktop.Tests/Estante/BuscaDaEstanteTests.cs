using Alexandria.Application.Catalogo;
using Alexandria.Desktop.Estante;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Estante;

public sealed class BuscaDaEstanteTests
{
    private static async Task<Cenario> CenarioComLivros()
    {
        var c = new Cenario();
        await c.CarregarCom(Dados.Estado(Dados.Resumo("Meditações"), Dados.Resumo("Cartas a Lucílio", "Sêneca"), Dados.Resumo("Odisseia")));
        return c;
    }

    [Fact]
    public async Task Digitar_espera_o_atraso_antes_de_consultar()
    {
        using var c = await CenarioComLivros();
        var antes = c.Consultar.Consultas.Count;

        c.Estante.TextoDeBusca = "sên";
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(100));

        Assert.Equal(antes, c.Consultar.Consultas.Count);

        c.Relogio.Avancar(TimeSpan.FromMilliseconds(200));
        await c.Estante.AguardarBuscaAsync();

        Assert.Equal(antes + 1, c.Consultar.Consultas.Count);
        Assert.Equal("sên", c.Consultar.Consultas[^1].Texto);
    }

    [Fact]
    public async Task Varias_teclas_seguidas_viram_uma_so_consulta_com_o_texto_final()
    {
        using var c = await CenarioComLivros();
        var antes = c.Consultar.Consultas.Count;

        c.Estante.TextoDeBusca = "s";
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(100));
        c.Estante.TextoDeBusca = "sê";
        c.Relogio.Avancar(TimeSpan.FromMilliseconds(100));
        c.Estante.TextoDeBusca = "sêneca";
        c.Relogio.Avancar(EstanteViewModel.AtrasoDaBusca);
        await c.Estante.AguardarBuscaAsync();

        Assert.Equal(antes + 1, c.Consultar.Consultas.Count);
        Assert.Equal("sêneca", c.Consultar.Consultas[^1].Texto);
    }

    [Fact]
    public async Task Busca_com_resultado_esconde_a_faixa_Continuar_e_mostra_o_cabecalho_do_design()
    {
        using var c = await CenarioComLivros();
        c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Busca(3, Dados.Resumo("Cartas a Lucílio", "Sêneca")));

        c.Estante.TextoDeBusca = "sêneca";
        c.Relogio.Avancar(EstanteViewModel.AtrasoDaBusca);
        await c.Estante.AguardarBuscaAsync();

        Assert.Equal(ModoDaTela.Lista, c.Estante.Modo);
        Assert.True(c.Estante.EmBusca);
        Assert.Equal("1 livro com “sêneca” no título ou autor", c.Estante.CabecalhoDaLista);
        Assert.False(c.Estante.MostrarFaixaContinuar);
        Assert.Single(c.Estante.Livros);
    }

    [Fact]
    public async Task Varios_resultados_usam_o_plural()
    {
        using var c = await CenarioComLivros();
        c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Busca(3, Dados.Resumo("A"), Dados.Resumo("B")));

        c.Estante.TextoDeBusca = "a";
        c.Relogio.Avancar(EstanteViewModel.AtrasoDaBusca);
        await c.Estante.AguardarBuscaAsync();

        Assert.Equal("2 livros com “a” no título ou autor", c.Estante.CabecalhoDaLista);
    }

    [Fact]
    public async Task Busca_sem_resultado_mostra_o_estado_e_o_texto_do_design()
    {
        using var c = await CenarioComLivros();
        c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Busca(3));

        c.Estante.TextoDeBusca = "kant";
        c.Relogio.Avancar(EstanteViewModel.AtrasoDaBusca);
        await c.Estante.AguardarBuscaAsync();

        Assert.Equal(ModoDaTela.BuscaSemResultado, c.Estante.Modo);
        Assert.True(c.Estante.MostrarBuscaSemResultado);
        Assert.True(c.Estante.MostrarControlesDaBarra);
        Assert.Equal("Nenhum livro com “kant” no título ou autor.", c.Estante.TextoDaBuscaSemResultado);
        Assert.Equal(string.Empty, c.Estante.CabecalhoDaLista);
    }

    [Fact]
    public async Task Limpar_a_busca_recarrega_na_hora_sem_esperar_o_atraso()
    {
        using var c = await CenarioComLivros();
        c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Busca(3));
        c.Estante.TextoDeBusca = "kant";
        c.Relogio.Avancar(EstanteViewModel.AtrasoDaBusca);
        await c.Estante.AguardarBuscaAsync();
        c.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Estado(Dados.Resumo("A"), Dados.Resumo("B"), Dados.Resumo("C")));

        c.Estante.LimparBuscaCommand.Execute(null);
        await c.Estante.AguardarBuscaAsync();

        Assert.Equal(string.Empty, c.Estante.TextoDeBusca);
        Assert.Equal(ModoDaTela.Lista, c.Estante.Modo);
        Assert.Equal("3 livros", c.Estante.CabecalhoDaLista);
        Assert.True(string.IsNullOrWhiteSpace(c.Consultar.Consultas[^1].Texto));
    }

    [Fact]
    public async Task Resposta_velha_nao_sobrescreve_a_mais_nova()
    {
        using var c = await CenarioComLivros();
        var liberarPrimeira = new TaskCompletionSource();
        var chamada = 0;
        c.Consultar.Antes = async _ =>
        {
            if (Interlocked.Increment(ref chamada) == 1)
            {
                await liberarPrimeira.Task;
            }
        };
        c.Consultar.Resposta = consulta => Resultado<EstadoDaEstante>.Ok(
            consulta.Texto == "velha" ? Dados.Busca(3, Dados.Resumo("Velha")) : Dados.Busca(3, Dados.Resumo("Nova")));

        c.Estante.TextoDeBusca = "velha";
        c.Relogio.Avancar(EstanteViewModel.AtrasoDaBusca);
        var primeira = c.Estante.AguardarBuscaAsync();
        // Espera o gancho (e nao so o registro da consulta): se a segunda consulta chegasse ao contador antes da primeira, ela seria a
        // que fica presa em liberarPrimeira e o teste travaria.
        await Cenario.AguardarAsync(() => Volatile.Read(ref chamada) == 1, "primeira consulta em andamento");

        c.Estante.TextoDeBusca = "nova";
        c.Relogio.Avancar(EstanteViewModel.AtrasoDaBusca);
        await c.Estante.AguardarBuscaAsync();
        liberarPrimeira.SetResult();
        await primeira;

        Assert.Equal(["Nova"], c.Estante.Livros.Select(l => l.Titulo));
    }
}
