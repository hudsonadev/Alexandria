using System.Windows;
using Alexandria.Desktop.Tests.Leitor;
using Alexandria.Desktop.Tests.Viewer;

namespace Alexandria.Desktop.Tests.Janelas;

/// <summary>
/// Guardiao: nenhuma janela criada pelos testes pode aparecer na tela de quem esta usando o computador nem tomar o primeiro plano.
/// Cada tipo de janela e mostrado e MEDIDO: as janelas visiveis do processo de teste (EnumWindows) nao podem cruzar a tela virtual e o primeiro
/// plano do usuario (GetForegroundWindow) tem de ser o mesmo antes e depois. O proprio helper (<see cref="JanelasDeTeste.Mostrar"/>) reprova
/// qualquer janela de teste visivel ou com foco, entao este guardiao cobre toda a suite alem destes casos.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class GuardiaDeJanelasDeTesteTests
{
    [Fact]
    public void Janela_comum_a_tela_do_Leitor_e_a_janela_completa_ficam_fora_da_tela_sem_tomar_o_primeiro_plano()
    {
        var antes = JanelasDeTeste.PrimeiroPlano();
        LeitorViewUiTests.Sta(async () =>
        {
            var comum = new Window { Width = 400, Height = 300, Content = new System.Windows.Controls.TextBox() };
            JanelasDeTeste.Mostrar(comum);
            using (var tela = new TelaDoLeitor(1280, 768))
            {
                var m = JanelasDeTeste.Medir();
                Assert.Equal(0, m.NaTela);
            }

            var completa = new JanelaCompleta();
            var m2 = JanelasDeTeste.Medir();
            Assert.True(m2.Visiveis >= 1, "as janelas existem (visiveis para o sistema), so que fora da tela");
            Assert.Equal(0, m2.NaTela);
            comum.Close();
            await completa.EncerrarAsync();
        });

        Assert.Equal(antes, JanelasDeTeste.PrimeiroPlano());
        Assert.Equal(0, JanelasDeTeste.NaTela);
        Assert.Equal(0, JanelasDeTeste.FocoTomado);
        Assert.Equal(0, JanelasDeTeste.Medir().NaTela);
    }
}

[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class GuardiaDeJanelasDoViewerTests(AmbienteDoViewer amb) : IClassFixture<AmbienteDoViewer>
{
    [FatoDoViewer]
    public void A_janela_do_WebView2_do_viewer_fica_fora_da_tela_nao_e_Topmost_e_nao_toma_o_primeiro_plano()
    {
        var antes = JanelasDeTeste.PrimeiroPlano();
        var m = JanelasDeTeste.Medir();
        Assert.True(m.Visiveis >= 1, "a janela do viewer deveria existir (visivel para o sistema, so que fora da tela)");
        Assert.Equal(0, m.NaTela);
        Assert.False(amb.JanelaTopmostAsync().GetAwaiter().GetResult());
        Assert.Equal(antes, JanelasDeTeste.PrimeiroPlano());
        Assert.Equal(0, JanelasDeTeste.NaTela);
        Assert.Equal(0, JanelasDeTeste.FocoTomado);
    }
}
