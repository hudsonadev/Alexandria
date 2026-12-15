using Alexandria.Application.Backup;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Janelas;
using Alexandria.Desktop.Tests.Estante;

namespace Alexandria.Desktop.Tests.Backup;

/// <summary>Janela partida-irrecuperavel (BACKUP-RESTAURACAO.md 10): tres variantes pela pasta que guarda os livros, sem caminho absoluto, com o botao da pasta do aplicativo.</summary>
public sealed class PartidaIrrecuperavelTests
{
    private const string Pasta = @"C:\Users\fulano\AppData\Local\ALEXANDRIA";

    private static ModeloDaJanelaDePartida Modelo(PastaDeResgate resgate, string? pasta = Pasta) =>
        TextosDePartida.Para(new FalhaDePartida(MotivoDaFalhaDePartida.RestauracaoIrrecuperavel, Pasta + @"\logs", null, "1.0.0", resgate, pasta));

    private static string[] Paragrafos(ModeloDaJanelaDePartida m) => [.. m.Blocos.OfType<ParagrafoDePartida>().Select(p => p.Texto)];

    [Theory]
    [InlineData(PastaDeResgate.DadosAnterior, "dados.anterior", "renomeie")]
    [InlineData(PastaDeResgate.AreaDaRestauracao, "restauracao-", "mova essa pasta")]
    [InlineData(PastaDeResgate.Nenhuma, "não encontrou a pasta deles", "Até lá, ele não abre")]
    public void Cada_variante_diz_onde_estao_os_livros_e_o_que_fazer(PastaDeResgate resgate, string onde, string oQueFazer)
    {
        var m = Modelo(resgate);
        var texto = string.Join("\n", Paragrafos(m));

        Assert.Contains(onde, texto);
        Assert.Contains(oQueFazer, texto);
        Assert.Contains(TextosDePartida.NadaFoiApagado, Paragrafos(m));
        Assert.Contains("Até lá, ele não abre, para não criar uma biblioteca nova por cima.", texto);
        Assert.DoesNotContain("fulano", texto);
        Assert.DoesNotContain(@"C:\", texto);
        Assert.True(m.TemPastaDoAplicativo);
        Assert.False(m.TemPastaDeLogs);
    }

    [Fact]
    public void Sem_a_pasta_do_aplicativo_o_botao_nao_existe()
    {
        Assert.False(Modelo(PastaDeResgate.Nenhuma, null).TemPastaDoAplicativo);
    }

    [Fact]
    public void O_botao_abre_a_pasta_do_aplicativo_e_some_se_o_Explorer_falhar()
    {
        var explorador = new ExploradorFalso();
        var vm = new JanelaDePartidaViewModel(Modelo(PastaDeResgate.DadosAnterior), new AreaFalsaDePartida(), explorador, new DespachanteImediato(), new RelogioManual());
        Assert.True(vm.PodeAbrirPastaDoAplicativo);
        Assert.Equal("Abrir a pasta do ALEXANDRIA", TextosDePartida.RotuloAbrirPastaDoAplicativo);

        vm.AbrirPastaDoAplicativoCommand.Execute(null);

        Assert.Equal([Pasta], explorador.PastasAbertas);
        Assert.True(vm.PodeAbrirPastaDoAplicativo);

        explorador.AbrirPastaFunciona = false;
        vm.AbrirPastaDoAplicativoCommand.Execute(null);
        Assert.False(vm.PodeAbrirPastaDoAplicativo);
    }

    private sealed class AreaFalsaDePartida : Alexandria.Desktop.Servicos.IAreaDeTransferencia
    {
        public bool CopiarTexto(string texto) => true;
    }
}
