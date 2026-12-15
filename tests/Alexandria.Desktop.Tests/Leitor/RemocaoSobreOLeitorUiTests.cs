using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Domain;
using static Alexandria.Desktop.Tests.Leitor.AjudaDeUi;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// E3-5, o dialogo de remocao HOSPEDADO sobre o Leitor (CamadaDeDialogos, LEITOR-ERROS 3.1 e 13.4): aparece com o Leitor visivel e a Estante
/// oculta, nao duplica, fecha, devolve o foco, na variante sem PDF nao tem os radios e a frase da perda concorda. A Estante e a REAL (casos de
/// uso falsos); nenhum PDF, nenhuma Lixeira, nenhum banco.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class RemocaoSobreOLeitorUiTests
{
    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    private const string Titulo = "Remover “Meditações”?";

    private static async Task<JanelaCompleta> ComArquivoAusenteAsync(ContagemRemocao? contagem = null)
    {
        var j = new JanelaCompleta();
        await j.IniciarAsync();
        j.Abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
        j.C.Previsao.Resposta = Resultado<PrevisaoDeRemocao>.Ok(new PrevisaoDeRemocao("Meditações", contagem ?? new ContagemRemocao(3, 1, 2), PdfPresente: false));
        await j.AbrirPelaEstanteAsync();
        Assert.Equal(EstadoDoLeitor.Erro, j.Leitor.Estado);
        return j;
    }

    private static Button Remover(JanelaCompleta j) => j.Janela.LeitorView.BotoesDoErro.Single(b => b.Content is "Remover…");

    private static async Task AbrirODialogoPeloBotaoAsync(JanelaCompleta j)
    {
        var botao = Remover(j);
        botao.Focus();
        Clicar(botao);
        await EsperarAsync(() => j.Estante.Dialogos.Atual is RemocaoViewModel, "o dialogo de remocao nao abriu");
        j.Atualizar();
    }

    private static IEnumerable<string> TextosVisiveis(JanelaCompleta j) =>
        Descendentes<TextBlock>(j.Janela.Dialogos).Where(t => t.IsVisible && t.Text.Length > 0).Select(t => t.Text);

    private static Button BotaoDoDialogo(JanelaCompleta j, string rotulo) => Descendentes<Button>(j.Janela.Dialogos).Single(b => b.Content is string s && s == rotulo);

    private static void Esc(JanelaCompleta j)
    {
        var fonte = PresentationSource.FromVisual(j.Janela)!;
        InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, fonte, Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
    }

    [Fact]
    public void O_dialogo_aparece_sobre_o_Leitor_com_a_Estante_oculta_uma_so_vez_sem_radios_e_com_a_frase_da_perda()
    {
        Sta(async () =>
        {
            var j = await ComArquivoAusenteAsync();
            Assert.Equal(Visibility.Visible, j.Janela.LeitorView.Visibility);
            Assert.Equal(Visibility.Collapsed, j.Janela.EstanteView.Visibility);
            Assert.False(j.Janela.Dialogos.Veu.IsVisible);

            await AbrirODialogoPeloBotaoAsync(j);

            Assert.Equal(Visibility.Visible, j.Janela.LeitorView.Visibility);
            Assert.Equal(Visibility.Collapsed, j.Janela.EstanteView.Visibility);
            Assert.True(j.Janela.Dialogos.Veu.IsVisible);
            Assert.True(j.Janela.Dialogos.Veu.ActualWidth >= 1000, "o veu cobre a janela toda");

            // Uma vez so em toda a janela (nao ha um segundo hospedeiro de dialogo dentro da Estante).
            Assert.Equal(1, Descendentes<TextBlock>(j.Janela).Count(t => t.Text == Titulo));
            Assert.Equal(1, Descendentes<TextBlock>(j.Janela.Dialogos).Count(t => t.Text == Titulo && t.IsVisible));

            // Variante sem PDF: sem os dois radios, com a linha de apoio e a frase da perda (marcadores, destaques e notas).
            Assert.DoesNotContain(Descendentes<RadioButton>(j.Janela.Dialogos), r => r.IsVisible);
            var visiveis = TextosVisiveis(j).ToList();
            foreach (var esperado in new[] { Titulo, "Os 2 marcadores, 3 destaques e 1 nota deste livro são apagados de vez.", "O PDF já não estava na pasta da biblioteca." })
            {
                Assert.Contains(esperado, visiveis);
            }

            Assert.DoesNotContain(visiveis, t => t.StartsWith("Só da biblioteca", StringComparison.Ordinal) || t.StartsWith("Também apagar", StringComparison.Ordinal));
            var perda = Descendentes<TextBlock>(j.Janela.Dialogos).Single(t => t.Text.StartsWith("Os 2 marcadores", StringComparison.Ordinal));
            Assert.Equal(((SolidColorBrush)j.Janela.LeitorView.FindResource("Marmore")).Color, ((SolidColorBrush)perda.Foreground).Color);

            // Cancelar e o padrao, Esc cancela; o foco inicial esta em Cancelar.
            var cancelar = BotaoDoDialogo(j, "Cancelar");
            Assert.True(cancelar.IsCancel && cancelar.IsDefault);
            await EsperarAsync(() => cancelar.IsKeyboardFocused, "o foco inicial deveria estar em Cancelar");
            Assert.False(BotaoDoDialogo(j, "Remover").IsKeyboardFocused);
            Assert.Equal(["Cancelar", "Remover"], Descendentes<Button>(j.Janela.Dialogos).Where(b => b.IsVisible).Select(b => (string)b.Content));
            await j.EncerrarAsync();
        });
    }

    [Fact]
    public void Cancelar_fecha_o_dialogo_o_Leitor_continua_no_erro_e_o_foco_volta_ao_Remover()
    {
        Sta(async () =>
        {
            var j = await ComArquivoAusenteAsync();
            await AbrirODialogoPeloBotaoAsync(j);

            Clicar(BotaoDoDialogo(j, "Cancelar"));
            await EsperarAsync(() => j.Estante.Dialogos.Atual is null, "Cancelar nao fechou o dialogo");
            j.Atualizar();

            Assert.False(j.Janela.Dialogos.Veu.IsVisible);
            Assert.Equal(EstadoDoLeitor.Erro, j.Leitor.Estado);
            Assert.Equal(Visibility.Visible, j.Janela.LeitorView.Visibility);
            Assert.Empty(j.C.Remover.Chamadas);
            await EsperarAsync(() => Remover(j).IsKeyboardFocused, "o foco deveria voltar ao botao que abriu o dialogo");
            await j.EncerrarAsync();
        });
    }

    [Fact]
    public void Esc_com_o_dialogo_aberto_cancela_a_remocao_e_nao_volta_a_Estante()
    {
        Sta(async () =>
        {
            var j = await ComArquivoAusenteAsync();
            await AbrirODialogoPeloBotaoAsync(j);
            await EsperarAsync(() => BotaoDoDialogo(j, "Cancelar").IsKeyboardFocused, "foco no dialogo");

            Esc(j);
            await EsperarAsync(() => j.Estante.Dialogos.Atual is null, "Esc nao fechou o dialogo");
            j.Atualizar();

            Assert.Equal(TelaDaJanela.Leitor, j.Shell.Tela); // o Esc do dialogo e do dialogo: o Leitor nao volta
            Assert.Equal(EstadoDoLeitor.Erro, j.Leitor.Estado);
            Assert.Empty(j.C.Remover.Chamadas);
            await j.EncerrarAsync();
        });
    }

    [Fact]
    public void Confirmar_remove_volta_a_Estante_e_mostra_o_aviso_sem_a_frase_do_PDF_e_o_livro_some()
    {
        Sta(async () =>
        {
            var j = await ComArquivoAusenteAsync();
            j.C.Remover.Resposta = Resultado<RelatorioRemocao>.Ok(new RelatorioRemocao(
                "Meditações", new ContagemRemocao(3, 1, 2), ModoRemocao.SoDaBiblioteca, DestinoDoPdf.JaNaoEstavaNaPasta, null, null));
            j.C.Consultar.Resposta = _ => Resultado<EstadoDaEstante>.Ok(Dados.Vazio()); // depois de remover, a biblioteca esta vazia
            await AbrirODialogoPeloBotaoAsync(j);

            Clicar(BotaoDoDialogo(j, "Remover"));
            await EsperarAsync(() => j.Shell.Tela == TelaDaJanela.Estante, "a remocao nao voltou para a Estante");
            await j.Shell.RecargaDaEstante;
            j.Atualizar();

            Assert.Equal([(j.Livro.Id, ModoRemocao.SoDaBiblioteca)], j.C.Remover.Chamadas);
            Assert.Equal(Visibility.Visible, j.Janela.EstanteView.Visibility);
            Assert.Equal(Visibility.Collapsed, j.Janela.LeitorView.Visibility);
            Assert.False(j.Janela.Dialogos.Veu.IsVisible);
            Assert.DoesNotContain(j.Estante.Livros, l => l.EhLivro);
            var aviso = j.Estante.Avisos.Ativos.Single();
            Assert.Equal("“Meditações” saiu da biblioteca", aviso.Titulo);
            Assert.Equal("2 marcadores, 3 destaques e 1 nota apagados.", aviso.Detalhe);
            Assert.DoesNotContain("PDF", aviso.Detalhe!);
            Assert.Equal(IconeDoAviso.Lixeira, aviso.Icone);
            await j.EncerrarAsync();
        });
    }

    [Theory]
    [InlineData(2, 3, 1, "Os 2 marcadores, 3 destaques e 1 nota deste livro são apagados de vez.")]
    [InlineData(1, 0, 0, "O 1 marcador deste livro é apagado de vez.")]
    [InlineData(0, 0, 1, "A 1 nota deste livro é apagada de vez.")]
    [InlineData(0, 0, 2, "As 2 notas deste livro são apagadas de vez.")]
    [InlineData(0, 2, 0, "Os 2 destaques deste livro são apagados de vez.")]
    [InlineData(0, 0, 0, null)]
    public void A_frase_da_perda_concorda_e_so_conta_o_que_existe(int marcadores, int destaques, int notas, string? esperada)
    {
        Sta(async () =>
        {
            var j = await ComArquivoAusenteAsync(new ContagemRemocao(destaques, notas, marcadores));
            await AbrirODialogoPeloBotaoAsync(j);

            var visiveis = TextosVisiveis(j).ToList();
            if (esperada is null)
            {
                Assert.DoesNotContain(visiveis, t => t.Contains("apagad", StringComparison.Ordinal)); // sem marcas, a frase nao aparece
            }
            else
            {
                Assert.Contains(esperada, visiveis);
            }

            Assert.Contains("O PDF já não estava na pasta da biblioteca.", visiveis);
            await j.EncerrarAsync();
        });
    }

    [Fact]
    public void Com_PDF_o_mesmo_dialogo_mantem_os_dois_radios_a_frase_das_duas_opcoes_e_o_botao_que_nomeia_a_acao_e_dois_pedidos_nao_duplicam_o_cartao()
    {
        Sta(async () =>
        {
            var j = new JanelaCompleta();
            await j.IniciarAsync();
            await j.Leitor.AbrirAsync(j.Livro.Id); // Lendo normal, sem erro: a camada serve qualquer tela
            j.Atualizar();
            Assert.Equal(EstadoDoLeitor.Lendo, j.Leitor.Estado);
            j.C.Previsao.Resposta = Resultado<PrevisaoDeRemocao>.Ok(new PrevisaoDeRemocao("Meditações", new ContagemRemocao(3, 1, 2), PdfPresente: true));

            var primeiro = j.Estante.RemoverLivroPeloLeitorAsync(j.Livro.Id, "Meditações");
            var segundo = j.Estante.RemoverLivroPeloLeitorAsync(j.Livro.Id, "Meditações");
            await EsperarAsync(() => j.Estante.Dialogos.Atual is RemocaoViewModel, "o dialogo nao abriu");
            j.Atualizar();

            Assert.Equal(1, Descendentes<TextBlock>(j.Janela).Count(t => t.Text == Titulo)); // dois pedidos, um cartao so
            var visiveis = TextosVisiveis(j).ToList();
            Assert.Contains("Nas duas opções, os 2 marcadores, 3 destaques e 1 nota deste livro são apagados de vez.", visiveis);
            Assert.DoesNotContain("O PDF já não estava na pasta da biblioteca.", visiveis);
            var radios = Descendentes<RadioButton>(j.Janela.Dialogos).Where(r => r.IsVisible).ToList();
            Assert.Equal(2, radios.Count);
            Assert.True(radios[0].IsChecked);
            Assert.NotNull(BotaoDoDialogo(j, "Remover"));

            radios[1].IsChecked = true;
            j.Atualizar();
            Assert.NotNull(BotaoDoDialogo(j, "Remover e apagar o PDF"));

            Clicar(BotaoDoDialogo(j, "Cancelar"));
            await primeiro;
            await EsperarAsync(() => j.Estante.Dialogos.Atual is RemocaoViewModel, "o segundo pedido deveria abrir depois do primeiro");
            j.Atualizar();
            Assert.Equal(1, Descendentes<TextBlock>(j.Janela).Count(t => t.Text == Titulo));
            Clicar(BotaoDoDialogo(j, "Cancelar"));
            await segundo;
            Assert.Empty(j.C.Remover.Chamadas);
            await j.EncerrarAsync();
        });
    }
}
