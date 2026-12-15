using System.ComponentModel;
using Alexandria.Application.Erros;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Tests.Backup;

namespace Alexandria.Infrastructure.Tests.Instancia;

/// <summary>Iniciador de mentira: NUNCA inicia processo. Registra os pedidos e devolve um id ou lanca o que o teste mandar.</summary>
internal sealed class IniciadorFalso : IIniciadorDeProcesso
{
    public List<PedidoDeProcesso> Pedidos { get; } = [];

    public Func<PedidoDeProcesso, int> Comportamento { get; set; } = _ => 4242;

    public int Iniciar(PedidoDeProcesso pedido)
    {
        Pedidos.Add(pedido);
        return Comportamento(pedido);
    }
}

public sealed class ReiniciadorDoAppTests
{
    private static readonly ComandoDoApp Comando = new(@"C:\Programas\ALEXANDRIA\Alexandria.Desktop.exe", []);
    private static readonly IReadOnlyDictionary<string, string?> SemAmbiente = new Dictionary<string, string?>();

    private static ReiniciadorDoApp Novo(IniciadorFalso iniciador, ComandoDoApp? comando = null, IReadOnlyDictionary<string, string?>? ambiente = null) =>
        new(iniciador, comando ?? Comando, ambiente ?? SemAmbiente, idDoProcessoAtual: 777);

    [Fact]
    public void Inicia_um_novo_processo_do_mesmo_executavel_levando_o_id_do_atual_e_devolve_sucesso()
    {
        var iniciador = new IniciadorFalso();

        var r = Novo(iniciador).Reiniciar();

        Assert.True(r.Sucesso);
        var pedido = Assert.Single(iniciador.Pedidos);
        Assert.Equal(Comando.Executavel, pedido.Executavel);
        Assert.Empty(pedido.Argumentos);
        Assert.Equal("777", pedido.Ambiente[EsperaDoReinicio.VariavelDoProcessoAnterior]);
    }

    [Fact]
    public void Repassa_a_raiz_de_dados_quando_definida_e_nao_inventa_variavel_quando_nao()
    {
        var com = new IniciadorFalso();
        var sem = new IniciadorFalso();

        Novo(com, ambiente: new Dictionary<string, string?> { ["ALEXANDRIA_RAIZ_DE_DADOS"] = @"D:\Teste\Raiz" }).Reiniciar();
        Novo(sem).Reiniciar();

        Assert.Equal(@"D:\Teste\Raiz", com.Pedidos.Single().Ambiente["ALEXANDRIA_RAIZ_DE_DADOS"]);
        Assert.False(sem.Pedidos.Single().Ambiente.ContainsKey("ALEXANDRIA_RAIZ_DE_DADOS"));
        Assert.Single(sem.Pedidos.Single().Ambiente); // so o id do processo anterior
    }

    [Fact]
    public void Quando_o_host_e_o_dotnet_a_dll_de_entrada_vai_como_argumento_fixo()
    {
        var iniciador = new IniciadorFalso();

        Novo(iniciador, new ComandoDoApp("dotnet", [@"C:\x\Alexandria.Desktop.dll"])).Reiniciar();

        Assert.Equal([@"C:\x\Alexandria.Desktop.dll"], iniciador.Pedidos.Single().Argumentos);
    }

    [Theory]
    [InlineData(typeof(Win32Exception))]
    [InlineData(typeof(FileNotFoundException))]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(IOException))]
    public void Falha_ao_iniciar_devolve_resultado_de_falha_tipado_sem_caminho_e_nao_lanca(Type excecao)
    {
        var iniciador = new IniciadorFalso { Comportamento = _ => throw (Exception)Activator.CreateInstance(excecao, @"C:\Users\fulano\segredo\app.exe")! };
        var log = new LogDeTeste<ReiniciadorDoApp>();

        var r = new ReiniciadorDoApp(iniciador, Comando, SemAmbiente, 777, log).Reiniciar();

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.ReinicioFalhou, r.Erro.Codigo);
        Assert.Equal("restauracao_reinicio_falhou", r.Erro.Codigo.Valor);
        Assert.DoesNotContain("fulano", r.Erro.Mensagem);
        Assert.DoesNotContain(@"\", r.Erro.Mensagem);
        Assert.All(log.Linhas, l => Assert.DoesNotContain("fulano", l));
        Assert.Contains(log.Linhas, l => l.Contains(excecao.Name));
    }

    [Fact]
    public void Depois_de_uma_falha_pode_tentar_de_novo_e_depois_de_um_sucesso_nao_inicia_um_segundo_processo()
    {
        var tentativas = 0;
        var iniciador = new IniciadorFalso { Comportamento = _ => ++tentativas == 1 ? throw new Win32Exception("recusado") : 99 };
        var reiniciador = Novo(iniciador);

        Assert.True(reiniciador.Reiniciar().Falhou);
        Assert.True(reiniciador.Reiniciar().Sucesso);
        Assert.True(reiniciador.Reiniciar().Sucesso); // duplo clique: nada de segundo processo

        Assert.Equal(2, iniciador.Pedidos.Count);
    }

    [Fact]
    public void Sem_executavel_conhecido_e_falha_tipada_e_nada_e_iniciado()
    {
        var iniciador = new IniciadorFalso();
        var r = new ReiniciadorDoApp(iniciador, null, SemAmbiente, 777).Reiniciar();

        Assert.Equal(CodigosDeErro.Restauracao.ReinicioFalhou, r.Erro.Codigo);
        Assert.Empty(iniciador.Pedidos);
    }

    [Fact]
    public void O_reiniciador_nao_leva_argumentos_de_linha_de_comando_nem_outras_variaveis()
    {
        var iniciador = new IniciadorFalso();

        Novo(iniciador).Reiniciar();

        Assert.Empty(iniciador.Pedidos.Single().Argumentos);
        Assert.Null(iniciador.Pedidos.Single().PastaDeTrabalho);
    }

    [Fact]
    public void Construtor_recusa_nulos_e_o_de_producao_nao_inicia_nada_ao_ser_criado()
    {
        Assert.Throws<ArgumentNullException>(() => new ReiniciadorDoApp(null!, Comando, SemAmbiente, 1));
        Assert.Throws<ArgumentNullException>(() => new ReiniciadorDoApp(new IniciadorFalso(), Comando, null!, 1));

        var producao = ReiniciadorDoApp.ParaOProcessoAtual(SemAmbiente); // so cria o objeto: Reiniciar() NAO e chamado aqui

        Assert.NotNull(producao);
    }

    [Fact]
    public void O_comando_do_processo_atual_aponta_para_um_executavel_que_existe()
    {
        var comando = ComandoDoApp.DoProcessoAtual();

        Assert.NotNull(comando);
        Assert.True(File.Exists(comando.Executavel));
        // sob o testhost (`dotnet testhost.dll`) o executavel e o dotnet e a dll de entrada vem como argumento fixo
        if (Path.GetFileNameWithoutExtension(comando.Executavel).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            Assert.Single(comando.Argumentos);
        }
    }

    // ---------------------------------------------------------------- EsperaDoReinicio: ambiente

    [Theory]
    [InlineData("1234", 777, 1234)]
    [InlineData("1", 777, 1)]
    [InlineData("777", 777, null)]     // o proprio processo: esperaria a si mesmo
    [InlineData("0", 777, null)]
    [InlineData("-5", 777, null)]
    [InlineData("12 34", 777, null)]
    [InlineData("0x10", 777, null)]
    [InlineData("1e3", 777, null)]
    [InlineData("99999999999", 777, null)]
    [InlineData("", 777, null)]
    [InlineData(null, 777, null)]
    public void O_id_do_processo_anterior_so_vale_se_for_um_inteiro_positivo_de_outro_processo(string? valor, int atual, int? esperado)
    {
        var lido = EsperaDoReinicio.LerProcessoAnterior(nome => nome == EsperaDoReinicio.VariavelDoProcessoAnterior ? valor : null, atual);

        Assert.Equal(esperado, lido);
    }

    [Fact]
    public void Aguardar_um_processo_que_nao_existe_devolve_true_na_hora()
    {
        var relogio = System.Diagnostics.Stopwatch.StartNew();

        // Id improvavel: o Windows usa multiplos de 4 e nenhum processo vivo chega perto de 2 bilhoes.
        var terminou = EsperaDoReinicio.Aguardar(2_000_000_000, TimeSpan.FromSeconds(30));

        Assert.True(terminou);
        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(5));
    }
}
