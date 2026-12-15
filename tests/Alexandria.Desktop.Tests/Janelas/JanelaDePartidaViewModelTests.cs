using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Janelas;
using Alexandria.Desktop.Servicos;
using Alexandria.Desktop.Tests.Estante;

namespace Alexandria.Desktop.Tests.Janelas;

public sealed class JanelaDePartidaViewModelTests
{
    private sealed class AreaFalsa : IAreaDeTransferencia
    {
        public List<string> Copiados { get; } = [];

        public bool Funciona { get; set; } = true;

        public bool CopiarTexto(string texto)
        {
            Copiados.Add(texto);
            return Funciona;
        }
    }

    private static (JanelaDePartidaViewModel Vm, AreaFalsa Area, ExploradorFalso Explorador, RelogioManual Relogio) Criar(MotivoDaFalhaDePartida motivo)
    {
        var area = new AreaFalsa();
        var explorador = new ExploradorFalso();
        var relogio = new RelogioManual();
        var modelo = TextosDePartida.Para(new FalhaDePartida(motivo, @"C:\logs", null, "1.0.0"));
        return (new JanelaDePartidaViewModel(modelo, area, explorador, new DespachanteImediato(), relogio), area, explorador, relogio);
    }

    [Fact]
    public void Copiar_endereco_poe_a_URL_exata_e_vira_Copiado_por_2_segundos()
    {
        var (vm, area, _, relogio) = Criar(MotivoDaFalhaDePartida.WebView2Ausente);
        Assert.Equal("Copiar endereço", vm.RotuloDoCopiar);

        vm.CopiarEnderecoCommand.Execute(null);

        Assert.Equal(["https://developer.microsoft.com/microsoft-edge/webview2/"], area.Copiados);
        Assert.Equal("✓ Copiado", vm.RotuloDoCopiar);
        relogio.Avancar(TimeSpan.FromMilliseconds(1900));
        Assert.Equal("✓ Copiado", vm.RotuloDoCopiar);
        relogio.Avancar(TimeSpan.FromMilliseconds(200));
        Assert.Equal("Copiar endereço", vm.RotuloDoCopiar);
    }

    [Fact]
    public void Copiar_de_novo_antes_dos_2_segundos_reinicia_a_contagem()
    {
        var (vm, _, _, relogio) = Criar(MotivoDaFalhaDePartida.WebView2Ausente);
        vm.CopiarEnderecoCommand.Execute(null);
        relogio.Avancar(TimeSpan.FromSeconds(1.5));
        vm.CopiarEnderecoCommand.Execute(null);
        relogio.Avancar(TimeSpan.FromSeconds(1.5));

        Assert.Equal("✓ Copiado", vm.RotuloDoCopiar);
        relogio.Avancar(TimeSpan.FromSeconds(1));
        Assert.Equal("Copiar endereço", vm.RotuloDoCopiar);
    }

    [Fact]
    public void Se_a_area_de_transferencia_recusar_o_rotulo_nao_muda()
    {
        var (vm, area, _, _) = Criar(MotivoDaFalhaDePartida.WebView2Ausente);
        area.Funciona = false;

        vm.CopiarEnderecoCommand.Execute(null);

        Assert.Equal("Copiar endereço", vm.RotuloDoCopiar);
    }

    [Fact]
    public void Sem_endereco_copiar_nao_faz_nada()
    {
        var (vm, area, _, _) = Criar(MotivoDaFalhaDePartida.BancoEmUso);

        vm.CopiarEnderecoCommand.Execute(null);

        Assert.Empty(area.Copiados);
    }

    [Fact]
    public void Abrir_pasta_de_logs_abre_a_pasta_real()
    {
        var (vm, _, explorador, _) = Criar(MotivoDaFalhaDePartida.BancoEmUso);
        Assert.True(vm.PodeAbrirLogs);

        vm.AbrirPastaDeLogsCommand.Execute(null);

        Assert.Equal([@"C:\logs"], explorador.PastasAbertas);
        Assert.True(vm.PodeAbrirLogs);
    }

    [Fact]
    public void Se_o_Explorer_falhar_o_botao_some_e_o_caminho_continua_escrito()
    {
        var (vm, _, explorador, _) = Criar(MotivoDaFalhaDePartida.BancoEmUso);
        explorador.AbrirPastaFunciona = false;

        vm.AbrirPastaDeLogsCommand.Execute(null);

        Assert.False(vm.PodeAbrirLogs);
        Assert.Contains(vm.Modelo.Blocos.OfType<ParagrafoDePartida>(), p => p.Papel == PapelDoParagrafo.Log && p.Texto.Contains("logs"));
    }

    [Fact]
    public void Sem_pasta_de_logs_o_botao_nem_aparece()
    {
        var (vm, _, _, _) = Criar(MotivoDaFalhaDePartida.WebView2Ausente);

        Assert.False(vm.PodeAbrirLogs);
    }

    [Fact]
    public void A_descricao_acessivel_junta_os_paragrafos()
    {
        var (vm, _, _, _) = Criar(MotivoDaFalhaDePartida.BancoEmUso);

        Assert.Equal("A biblioteca está em uso por outro programa", vm.Titulo);
        Assert.Contains("Nada foi alterado.", vm.DescricaoAcessivel);
    }
}
