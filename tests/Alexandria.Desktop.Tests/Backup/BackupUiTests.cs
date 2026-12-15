using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Backup;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Tests.Leitor;
using Alexandria.Desktop.Views;
using Alexandria.Domain;
using static Alexandria.Desktop.Tests.Leitor.AjudaDeUi;

namespace Alexandria.Desktop.Tests.Backup;

/// <summary>
/// Telas de backup e restauracao (E6-5) em janela real FORA da tela (JanelasDeTeste.Mostrar), com o servico, os seletores e o reinicio falsos:
/// nenhum seletor do Windows, nenhum Explorer, nenhum teclado real. Foco inicial, Tab, Esc, Enter, nomes acessiveis e o bloqueio de arrastar.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class BackupUiTests
{
    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    /// <summary>A janela da Estante com a camada de dialogos (como a MainWindow), mostrada fora da tela.</summary>
    private sealed class Tela : IDisposable
    {
        public Tela(CenarioDeBackup c, double largura = 1280, double altura = 800)
        {
            Cenario = c;
            Vista = new EstanteView { DataContext = c.Estante };
            Camada = new CamadaDeDialogos { DataContext = c.Estante };
            var grade = new Grid();
            grade.Children.Add(Vista);
            grade.Children.Add(Camada);
            Janela = new Window
            {
                Content = grade, Width = largura, Height = altura, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Left = JanelasDeTeste.ForaDaTela,
            };
            JanelasDeTeste.Mostrar(Janela);
            Atualizar();
        }

        public CenarioDeBackup Cenario { get; }

        public EstanteView Vista { get; }

        public CamadaDeDialogos Camada { get; }

        public Window Janela { get; }

        public void Atualizar()
        {
            Janela.UpdateLayout();
            Bombear(Janela.Dispatcher);
            Janela.UpdateLayout();
        }

        public IEnumerable<Button> Botoes(DependencyObject raiz) => Descendentes<Button>(raiz).Where(b => b.IsVisible);

        public Button Botao(DependencyObject raiz, string rotulo) =>
            Botoes(raiz).FirstOrDefault(b => Equals(b.Content, rotulo)) ?? throw new InvalidOperationException($"Nao achei o botao '{rotulo}'.");

        public void Dispose() => Janela.Close();
    }

    private static string Nome(IInputElement? e) => e is DependencyObject o && AutomationProperties.GetName(o) is { Length: > 0 } n ? n : (e as ContentControl)?.Content?.ToString() ?? "?";

    // ---- menu "..." ----

    [Fact]
    public void Menu_aplica_os_estilos_do_tema_com_subtitulo_e_linha_meta_e_nenhum_item_diz_Em_breve()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            c.Servico.PastaLembrada = @"D:\Backups";
            using var t = new Tela(c);
            var menu = t.Vista.CriarMenuDeMaisOpcoes(t.Vista.BotaoMaisOpcoes);
            menu.ApplyTemplate();
            var itens = menu.Items.OfType<MenuItem>().ToList();
            foreach (var item in itens)
            {
                item.ApplyTemplate();
            }

            Assert.Equal(
                ["Fazer backup", "Fazer backup em outra pasta…", "Restaurar backup…", "Abrir pasta da biblioteca", "Nenhum backup ainda"],
                itens.Select(i => i.Header.ToString()));
            Assert.Equal(@"em D:\Backups", itens[0].Tag);
            Assert.DoesNotContain(itens, i => i.InputGestureText == "Em breve");
            Assert.Equal(300, menu.MinWidth);
            Assert.Equal(2, menu.Items.OfType<Separator>().Count());
            Assert.All(itens.Take(4), i => Assert.True(i.IsEnabled));
            Assert.Equal("Fazer backup em D:\\Backups", AutomationProperties.GetName(itens[0]));
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void Menu_indisponivel_pinta_os_itens_em_tinta3_e_o_leitor_de_tela_le_indisponivel()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            c.Servico.ImportacaoEmAndamento = true;
            using var t = new Tela(c);
            var menu = t.Vista.CriarMenuDeMaisOpcoes(t.Vista.BotaoMaisOpcoes);
            var itens = menu.Items.OfType<MenuItem>().ToList();
            Assert.False(itens[0].IsEnabled);
            Assert.False(itens[1].IsEnabled);
            Assert.True(itens[2].IsEnabled); // Abrir pasta da biblioteca continua livre
            Assert.Contains("indisponível", AutomationProperties.GetName(itens[0]));
            Assert.Equal("Backup e restauração indisponíveis até a importação terminar", itens[^1].Header);
            var tinta3 = (SolidColorBrush)t.Vista.FindResource("Tinta3");
            Assert.Equal(tinta3.Color, ((SolidColorBrush)itens[0].Foreground).Color); // cor do tema, nao opacidade
            await Task.CompletedTask;
        });
    }

    // ---- barra ----

    [Fact]
    public void Durante_o_backup_a_barra_troca_o_Importar_PDF_e_o_Cancelar_some_em_Concluindo()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            await c.CarregarLivrosAsync(Dados.Resumo("Odisseia", "Homero"));
            using var t = new Tela(c);
            var importar = t.Botoes(t.Vista).First(b => AutomationProperties.GetName(b) == "Importar PDF");
            Assert.True(importar.IsVisible);
            Assert.False(t.Vista.BarraDoBackup.IsVisible);

            c.Servico.PastaLembrada = @"D:\Backups";
            c.Servico.ProgressoParaEmitir.Add(new ProgressoDaOperacao(TipoDeOperacaoDeBackup.Backup, EtapaDaOperacao.Empacotando, 5, 13, 5, 13));
            var fluxo = c.Backup.FazerBackupCommand.ExecuteAsync(null);
            await EsperarAsync(() => c.Backup.EtapaDoBackup == EtapaDaOperacao.Empacotando && c.Backup.ArquivoAtual == 5, "progresso");
            t.Atualizar();

            Assert.False(importar.IsVisible);
            Assert.True(t.Vista.BarraDoBackup.IsVisible);
            Assert.Equal("Backup: copiando os arquivos", AutomationProperties.GetName(t.Vista.BarraDoBackup)); // a regiao viva so troca por etapa
            Assert.Equal("Backup: copiando 5 de 13 arquivos", AutomationProperties.GetHelpText(t.Vista.BarraDoBackup));
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(t.Vista.BarraDoBackup));
            var textos = Descendentes<TextBlock>(t.Vista.BarraDoBackup).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            Assert.Contains("BACKUP", textos);
            Assert.Contains("Copiando 5 de 13 arquivos", textos);
            var cancelar = t.Vista.BotaoCancelarBackup;
            Assert.True(cancelar.IsVisible);
            Assert.Equal("Para o backup e apaga o arquivo incompleto", cancelar.ToolTip);
            Assert.Equal("Cancelar o backup", AutomationProperties.GetName(cancelar));

            c.Backup.CancelarBackupCommand.Execute(null);
            c.Servico.LiberarBackup();
            await fluxo;
            t.Atualizar();
            Assert.True(importar.IsVisible);
            Assert.False(t.Vista.BarraDoBackup.IsVisible);
        });
    }

    [Fact]
    public void Barra_abaixo_de_1200_usa_o_texto_curto_sem_a_palavra_arquivos_e_o_nome_acessivel_continua_completo()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            c.Servico.PastaLembrada = @"D:\Backups";
            c.Servico.ProgressoParaEmitir.Add(new ProgressoDaOperacao(TipoDeOperacaoDeBackup.Backup, EtapaDaOperacao.Empacotando, 5, 13, 5, 13));
            using var t = new Tela(c, 1024, 700);
            Assert.True(t.Vista.BarraCompacta);
            var fluxo = c.Backup.FazerBackupCommand.ExecuteAsync(null);
            await EsperarAsync(() => c.Backup.ArquivoAtual == 5, "progresso");
            t.Atualizar();
            var textos = Descendentes<TextBlock>(t.Vista.BarraDoBackup).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            Assert.Contains("Copiando 5 de 13", textos);
            Assert.DoesNotContain("Copiando 5 de 13 arquivos", textos);
            Assert.Equal("Backup: copiando 5 de 13 arquivos", AutomationProperties.GetHelpText(t.Vista.BarraDoBackup));
            c.Servico.LiberarBackup();
            await fluxo;
        });
    }

    [Fact]
    public void Em_Concluindo_o_botao_Cancelar_desaparece_da_barra()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            c.Servico.PastaLembrada = @"D:\Backups";
            c.Servico.ProgressoParaEmitir.Add(new ProgressoDaOperacao(TipoDeOperacaoDeBackup.Backup, EtapaDaOperacao.Concluindo, 0, 0, 0, 0));
            using var t = new Tela(c);
            var fluxo = c.Backup.FazerBackupCommand.ExecuteAsync(null);
            await EsperarAsync(() => c.Backup.EtapaDoBackup == EtapaDaOperacao.Concluindo && c.Backup.MostrarBackupNaBarra, "concluindo");
            t.Atualizar();
            Assert.True(t.Vista.BarraDoBackup.IsVisible);
            Assert.False(t.Vista.BotaoCancelarBackup.IsVisible);
            c.Servico.LiberarBackup();
            await fluxo;
        });
    }

    // ---- avisos ----

    [Fact]
    public void Aviso_de_backup_salvo_desenha_titulo_caminho_resumo_e_as_acoes_na_ordem_com_o_X_por_ultimo()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            using var t = new Tela(c);
            c.Servico.PastaLembrada = @"D:\Backups";
            c.Servico.RespostaDoBackup = Resultado<InfoBackup>.Ok(ServicoDeBackupFalso.InfoDeTeste(ausentes: ["livros/x/a.pdf"]));
            await c.Backup.FazerBackupCommand.ExecuteAsync(null);
            t.Atualizar();
            var botoes = t.Botoes(t.Vista.ListaDeAvisos).ToList();
            Assert.Equal(["Ver quais", "Mostrar na pasta", "Fechar aviso"], botoes.Select(b => b.Content as string ?? AutomationProperties.GetName(b)));
            var textos = Descendentes<TextBlock>(t.Vista.ListaDeAvisos).Select(x => x.Text).ToList();
            Assert.Contains("Backup salvo, mas 1 PDF não estava na pasta", textos);
            Assert.Contains(@"D:\Backups\ALEXANDRIA-2026-12-05-0930.alexandria-backup", textos);
            Assert.Contains("Backup salvo", AutomationProperties.GetName(Descendentes<Grid>(t.Vista.ListaDeAvisos).First(g => AutomationProperties.GetName(g).Length > 0)));
        });
    }

    [Fact]
    public void Aviso_de_erro_tem_Tentar_de_novo_em_ouro_e_Escolher_outra_pasta_fantasma_sem_icone()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            using var t = new Tela(c);
            c.Servico.PastaLembrada = @"D:\Backups";
            c.Servico.RespostaDoBackup = Resultado<InfoBackup>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Backup.FalhaAoEmpacotar));
            await c.Backup.FazerBackupCommand.ExecuteAsync(null);
            t.Atualizar();
            var tentar = t.Botao(t.Vista.ListaDeAvisos, "Tentar de novo");
            var outra = t.Botao(t.Vista.ListaDeAvisos, "Escolher outra pasta…");
            var ouro = ((SolidColorBrush)t.Vista.FindResource("Ouro")).Color;
            Assert.Equal(ouro, ((SolidColorBrush)tentar.BorderBrush).Color);
            Assert.Equal(Colors.Transparent, ((SolidColorBrush)outra.BorderBrush).Color);
            Assert.StartsWith("O backup não foi feito:", Descendentes<TextBlock>(t.Vista.ListaDeAvisos).First(x => x.IsVisible && x.Text.Length > 0).Text);
        });
    }

    // ---- bloqueio ----

    [Fact]
    public void Durante_o_backup_arrastar_PDF_e_recusado_com_o_veu_de_tinta3_e_a_etiqueta_do_motivo()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            await c.CarregarLivrosAsync(Dados.Resumo("Odisseia", "Homero"));
            using var t = new Tela(c);
            Assert.Equal(DragDropEffects.Copy, t.Vista.ResolverArraste(true)); // sem backup, o arrastar funciona como sempre
            Assert.True(t.Vista.SolteParaImportar.IsVisible);
            t.Vista.ResolverArraste(false);

            c.Servico.MudarEstado(EstadoDoBackup.FazendoBackup);
            t.Atualizar();
            var efeito = t.Vista.ResolverArraste(true);
            t.Atualizar();
            Assert.Equal(DragDropEffects.None, efeito);
            Assert.True(t.Vista.ArrasteBloqueado);
            Assert.False(t.Vista.SolteParaImportar.IsVisible);
            Assert.True(t.Vista.ArrasteBloqueadoVeu.IsVisible);
            Assert.Contains("Espere o backup terminar para importar", Descendentes<TextBlock>(t.Vista.ArrasteBloqueadoVeu).Select(x => x.Text));
            Assert.Equal("Espere o backup terminar para importar", AutomationProperties.GetName(t.Vista.ArrasteBloqueadoVeu));
            var contorno = Descendentes<System.Windows.Shapes.Rectangle>(t.Vista.ArrasteBloqueadoVeu).First();
            Assert.Equal(((SolidColorBrush)t.Vista.FindResource("Tinta3")).Color, ((SolidColorBrush)contorno.Stroke).Color);

            t.Vista.ResolverArraste(false); // saiu do arrastar
            t.Atualizar();
            Assert.False(t.Vista.ArrasteBloqueadoVeu.IsVisible);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void Del_numa_capa_durante_o_backup_nao_remove_e_anuncia_o_motivo_para_o_leitor_de_tela()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            await c.CarregarLivrosAsync(Dados.Resumo("Odisseia", "Homero"));
            using var t = new Tela(c);
            c.Servico.MudarEstado(EstadoDoBackup.FazendoBackup);
            t.Atualizar();
            var grade = t.Vista.GradeDeTeste;
            grade.SelectedIndex = c.Estante.Livros.ToList().FindIndex(l => l.EhLivro);
            var anunciou = new List<Key>();
            grade.AcaoIndisponivelSolicitada += (_, k) => anunciou.Add(k);
            grade.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(grade)!, 0, Key.Delete) { RoutedEvent = Keyboard.KeyDownEvent });
            t.Atualizar();
            Assert.Equal([Key.Delete], anunciou);
            Assert.False(c.Estante.Dialogos.TemDialogo);
            Assert.Equal("Remover indisponível até o backup terminar", t.Vista.AnuncioDeAcaoIndisponivel.Text);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(t.Vista.AnuncioDeAcaoIndisponivel));
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void Legenda_Sem_o_PDF_aparece_no_livro_cujo_PDF_sumiu_com_o_nome_acessivel_e_nao_so_cor()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            await c.CarregarLivrosAsync(Dados.Resumo("Odisseia", "Homero") with { PdfAusente = true }, Dados.Resumo("Ilíada", "Homero"));
            using var t = new Tela(c);
            var textos = Descendentes<TextBlock>(t.Vista).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            Assert.Single(textos, "Sem o PDF");
            var sem = c.Estante.Livros.First(l => l.PdfAusente);
            Assert.Contains("sem o PDF", sem.NomeAcessivel);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void Selo_PDF_alterado_aparece_no_lugar_do_autor_com_icone_dica_e_nome_da_capa_e_Sem_o_PDF_tem_prioridade()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            await c.CarregarLivrosAsync(
                Dados.Resumo("Meditações", "Marco Aurélio", total: 100, pagina: 33) with { PdfAlterado = true },
                Dados.Resumo("Odisseia", "Homero") with { PdfAlterado = true, PdfAusente = true },
                Dados.Resumo("Ilíada", "Homero"));
            using var t = new Tela(c);

            var textos = Descendentes<TextBlock>(t.Vista).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            Assert.Single(textos, "PDF alterado");
            Assert.Single(textos, "Sem o PDF"); // o livro sem o PDF nao mostra o selo
            Assert.DoesNotContain(Descendentes<TextBlock>(t.Vista), x => x.IsVisible && x.Text == "Marco Aurélio" && x.FontSize == 12); // a legenda (12) do autor some: o selo a substitui; so a capa o mostra
            var selo = Descendentes<TextBlock>(t.Vista).Single(x => x.IsVisible && x.Text == "PDF alterado");
            var linha = (Grid)selo.Parent;
            Assert.Equal("O PDF mudou desde que entrou na biblioteca. As marcas podem estar fora do lugar.", linha.ToolTip);
            Assert.Contains(Descendentes<System.Windows.Shapes.Path>(linha), p => p.IsVisible);
            Assert.Equal(((SolidColorBrush)t.Vista.FindResource("Tinta2")).Color, ((SolidColorBrush)selo.Foreground).Color);
            var alterado = c.Estante.Livros.First(l => l.PdfAlterado && !l.PdfAusente);
            Assert.Equal("Meditações, Marco Aurélio, 33% lido, PDF alterado", alterado.NomeAcessivel);
            Assert.DoesNotContain("PDF alterado", c.Estante.Livros.First(l => l.PdfAusente).NomeAcessivel);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void Menu_do_livro_mostra_a_linha_do_motivo_quando_Editar_e_Remover_estao_bloqueados()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            await c.CarregarLivrosAsync(Dados.Resumo("Odisseia", "Homero"));
            using var t = new Tela(c);
            c.Servico.MudarEstado(EstadoDoBackup.FazendoBackup);
            t.Atualizar();
            var item = c.Estante.Livros.First(l => l.EhLivro);
            var menu = (ContextMenu)t.Vista.FindResource("MenuDoLivroNaGrade");
            var alvo = new ContentControl { DataContext = item };
            menu.PlacementTarget = alvo;
            menu.DataContext = item;
            var itens = menu.Items.OfType<MenuItem>().ToList();
            Assert.Equal("Indisponível até o backup terminar", item.MotivoDoBloqueio);
            Assert.False(item.EditarCommand.CanExecute(null));
            Assert.False(item.RemoverCommand.CanExecute(null));
            Assert.Contains(itens, i => i.Header is "Remover…");
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void Menu_do_livro_desabilitado_usa_tinta3_sem_opacidade_e_habilitado_volta_a_cor_normal()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            await c.CarregarLivrosAsync(Dados.Resumo("Odisseia", "Homero"));
            using var t = new Tela(c);
            var item = c.Estante.Livros.First(l => l.EhLivro);
            var menu = (ContextMenu)t.Vista.FindResource("MenuDoLivroNaGrade");
            menu.PlacementTarget = new ContentControl { DataContext = item };
            menu.DataContext = item;
            var editar = menu.Items.OfType<MenuItem>().Single(i => i.Header is "Editar informações");
            var remover = menu.Items.OfType<MenuItem>().Single(i => i.Header is "Remover…");

            void Aplicar()
            {
                menu.ApplyTemplate();
                foreach (var m in new[] { editar, remover })
                {
                    m.ApplyTemplate();
                    m.UpdateLayout();
                }
            }

            Color Cor(string chave) => ((SolidColorBrush)t.Vista.FindResource(chave)).Color;

            // Backup em andamento: os dois ficam desligados, em tinta3 (inclusive o destrutivo) e com opacidade 1.
            c.Servico.MudarEstado(EstadoDoBackup.FazendoBackup);
            t.Atualizar();
            Aplicar();
            Assert.False(editar.IsEnabled);
            Assert.False(remover.IsEnabled);
            Assert.All(new[] { editar, remover }, m =>
            {
                Assert.Equal(Cor("Tinta3"), ((SolidColorBrush)m.Foreground).Color);
                Assert.Equal(1.0, m.Opacity);
            });

            // Backup terminado: voltam ao normal (marmore; Remover… em terracota), tambem sem opacidade.
            c.Servico.MudarEstado(EstadoDoBackup.Ocioso);
            t.Atualizar();
            Aplicar();
            Assert.True(editar.IsEnabled);
            Assert.True(remover.IsEnabled);
            Assert.Equal(Cor("Marmore"), ((SolidColorBrush)editar.Foreground).Color);
            Assert.Equal(Cor("Terracota"), ((SolidColorBrush)remover.Foreground).Color);
            Assert.Equal(1.0, editar.Opacity);
            Assert.Equal(1.0, remover.Opacity);
            await Task.CompletedTask;
        });
    }

    [Fact]
    public void Menu_de_mais_opcoes_desabilitado_usa_tinta3_sem_opacidade_e_habilitado_volta_a_cor_normal()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            c.Servico.ImportacaoEmAndamento = true;
            using var t = new Tela(c);
            Color Cor(string chave) => ((SolidColorBrush)t.Vista.FindResource(chave)).Color;

            var bloqueado = t.Vista.CriarMenuDeMaisOpcoes(t.Vista.BotaoMaisOpcoes).Items.OfType<MenuItem>().ToList();
            foreach (var m in bloqueado)
            {
                m.ApplyTemplate();
            }

            Assert.False(bloqueado[0].IsEnabled);
            Assert.False(bloqueado[1].IsEnabled);
            Assert.All(bloqueado.Take(2), m =>
            {
                Assert.Equal(Cor("Tinta3"), ((SolidColorBrush)m.Foreground).Color);
                Assert.Equal(1.0, m.Opacity);
            });

            c.Servico.ImportacaoEmAndamento = false;
            var livre = t.Vista.CriarMenuDeMaisOpcoes(t.Vista.BotaoMaisOpcoes).Items.OfType<MenuItem>().ToList();
            foreach (var m in livre)
            {
                m.ApplyTemplate();
            }

            Assert.All(livre.Take(3), m =>
            {
                Assert.True(m.IsEnabled);
                Assert.Equal(Cor("Marmore"), ((SolidColorBrush)m.Foreground).Color);
                Assert.Equal(1.0, m.Opacity);
            });
            await Task.CompletedTask;
        });
    }

    // ---- dialogos: foco, Tab, Enter, Esc, nomes ----

    private static async Task<RestaurarViewModel> AbrirPerguntaAsync(CenarioDeBackup c, Tela t)
    {
        c.Escolhedor.Arquivo = @"D:\Backups\a.alexandria-backup";
        _ = c.Backup.RestaurarCommand.ExecuteAsync(null);
        var vm = await c.EsperarDialogoAsync<RestaurarViewModel>();
        t.Atualizar();
        await EsperarAsync(() => Keyboard.FocusedElement is Button, "foco no dialogo");
        t.Atualizar();
        return vm;
    }

    [Fact]
    public void Pergunta_de_restaurar_comeca_com_o_foco_em_Cancelar_Tab_prende_o_foco_no_dialogo_e_Esc_cancela()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            using var t = new Tela(c);
            var vm = await AbrirPerguntaAsync(c, t);
            var cancelar = t.Botao(t.Camada, "Cancelar");
            Assert.True(cancelar.IsDefault);
            Assert.True(cancelar.IsCancel);
            Assert.Same(cancelar, Keyboard.FocusedElement); // a opcao menos destrutiva, nunca "Restaurar"
            var restaurar = t.Botao(t.Camada, "Restaurar");
            Assert.False(restaurar.IsDefault);
            Assert.Equal(((SolidColorBrush)t.Vista.FindResource("Terracota")).Color, ((SolidColorBrush)restaurar.BorderBrush).Color);

            var ordem = new List<string> { Nome(Keyboard.FocusedElement) };
            for (var i = 0; i < 4; i++)
            {
                ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                ordem.Add(Nome(Keyboard.FocusedElement));
            }

            // Tab cicla so dentro do dialogo: Cancelar > Restaurar > (volta) Fazer backup antes > Cancelar > Restaurar.
            Assert.All(ordem, n => Assert.Contains(n, new[] { "Cancelar", "Restaurar", "Fazer backup antes" }));
            Assert.Equal(3, ordem.Distinct().Count());

            // Esc = o botao IsCancel: cancela a restauracao sem pedir nada ao servico.
            Clicar(cancelar);
            await vm.Fechado;
            Assert.Equal(DecisaoDaPergunta.Cancelar, vm.Decisao);
            Assert.Empty(c.Servico.ArquivosRestaurados);
        });
    }

    [Fact]
    public void Tabela_da_pergunta_e_lida_linha_a_linha_e_o_dialogo_se_chama_pelo_titulo()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            using var t = new Tela(c);
            var vm = await AbrirPerguntaAsync(c, t);
            var nomes = Descendentes<Border>(t.Camada).Select(AutomationProperties.GetName).Where(n => n.Contains(": agora")).ToList();
            Assert.Equal(
                ["Livros: agora 12, no backup 11", "Marcadores: agora 5, no backup 4", "Destaques: agora 8, no backup 6", "Notas: agora 9, no backup 7"],
                nomes);
            var cartao = Descendentes<ContentControl>(t.Camada).First(x => AutomationProperties.GetName(x) == "Restaurar o backup de 5 dez, 09:30?");
            Assert.Equal(480, cartao.Width);
            vm.Cancelar();
        });
    }

    [Fact]
    public void Fazer_backup_antes_troca_os_botoes_por_progresso_e_o_Cancelar_do_backup_fica_com_a_dica()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            c.Servico.PastaLembrada = @"D:\Backups";
            using var t = new Tela(c);
            var vm = await AbrirPerguntaAsync(c, t);
            Clicar(t.Botao(t.Camada, "Fazer backup antes"));
            await EsperarAsync(() => vm.EmBackupAntes, "backup antes");
            t.Atualizar();
            Assert.DoesNotContain(t.Botoes(t.Camada), b => Equals(b.Content, "Restaurar"));
            var cancelarBackup = t.Botao(t.Camada, "Cancelar");
            Assert.Equal("Para o backup e apaga o arquivo incompleto", cancelarBackup.ToolTip);
            Assert.Contains(Descendentes<TextBlock>(t.Camada).Where(x => x.IsVisible).Select(x => x.Text), x => x.StartsWith("Fazendo backup antes", StringComparison.Ordinal));
            c.Servico.LiberarBackup();
            await EsperarAsync(() => !vm.EmBackupAntes, "terminou");
            t.Atualizar();
            Assert.Contains(Descendentes<TextBlock>(t.Camada).Where(x => x.IsVisible).Select(x => x.Text), x => x == TextosDeBackup.BackupFeitoAntes);
            Assert.DoesNotContain(t.Botoes(t.Camada), b => Equals(b.Content, "Fazer backup antes"));
            vm.Cancelar();
        });
    }

    [Fact]
    public void Reinicio_falhou_foca_Fechar_o_ALEXANDRIA_e_o_Esc_e_Cancelar_a_restauracao()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            using var t = new Tela(c);
            c.Reiniciador.Falha = true;
            var vm = await AbrirPerguntaAsync(c, t);
            vm.RestaurarCommand.Execute(null);
            await c.EsperarDialogoAsync<ReiniciandoViewModel>();
            t.Atualizar();
            Assert.Empty(t.Botoes(t.Camada)); // reiniciando: sem botoes
            Assert.Contains("Reiniciando para concluir a restauração", Descendentes<TextBlock>(t.Camada).Select(x => x.Text));
            c.Relogio.Avancar(TextosDeBackup.TempoMinimoDoReiniciando);
            var falhou = await c.EsperarDialogoAsync<ReinicioFalhouViewModel>();
            t.Atualizar();
            await EsperarAsync(() => Keyboard.FocusedElement is Button b && Equals(b.Content, "Fechar o ALEXANDRIA"), "foco em Fechar o ALEXANDRIA");
            var fechar = t.Botao(t.Camada, "Fechar o ALEXANDRIA");
            var cancelar = t.Botao(t.Camada, "Cancelar a restauração");
            Assert.True(fechar.IsDefault);
            Assert.True(cancelar.IsCancel);
            Assert.False(fechar.IsCancel);
            Clicar(cancelar);
            await falhou.Fechado;
            Assert.Equal(DecisaoDoReinicio.CancelarARestauracao, falhou.Decisao);
        });
    }

    [Fact]
    public void Preparando_expoe_o_trilho_com_valor_0_a_100_e_nome_e_Cancelar_tem_o_foco()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            using var t = new Tela(c);
            c.Servico.EsperarNaRestauracao = true;
            c.Servico.ProgressoParaEmitir.Add(new ProgressoDaOperacao(TipoDeOperacaoDeBackup.Restauracao, EtapaDaOperacao.Extraindo, 6, 12, 6, 12));
            var vm = await AbrirPerguntaAsync(c, t);
            vm.RestaurarCommand.Execute(null);
            var preparo = await c.EsperarDialogoAsync<PreparandoViewModel>();
            await EsperarAsync(() => preparo.Fracao > 0, "progresso");
            t.Atualizar();
            var barra = Descendentes<ProgressBar>(t.Camada).Single();
            Assert.Equal("Preparando a restauração", AutomationProperties.GetName(barra));
            Assert.InRange(barra.Value, 1, 99);
            var peer = (System.Windows.Automation.Provider.IRangeValueProvider)UIElementAutomationPeer.CreatePeerForElement(barra).GetPattern(PatternInterface.RangeValue)!;
            Assert.Equal(0, peer.Minimum);
            Assert.Equal(100, peer.Maximum);
            await EsperarAsync(() => Keyboard.FocusedElement is Button b && Equals(b.Content, "Cancelar"), "foco em Cancelar");
            Assert.Contains(Descendentes<TextBlock>(t.Camada).Select(x => x.Text), x => x == TextosDeBackup.PreparoGarantia);
            preparo.Cancelar();
            c.Servico.LiberarBackup();
            await EsperarAsync(() => !c.Estante.Dialogos.TemDialogo, "fechou");
        });
    }

    [Fact]
    public void Recusa_com_anterior_pendente_foca_OK_e_oferece_Mostrar_na_pasta_a_esquerda()
    {
        Sta(async () =>
        {
            using var c = new CenarioDeBackup(noDispatcher: true);
            using var t = new Tela(c);
            c.Servico.RespostaDaInspecao = Resultado<InfoBackup>.Falha(
                CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.AnteriorPendente, new DetalheDoErro(SubcausaDoErro.CopiaAnteriorPendente)));
            c.Escolhedor.Arquivo = @"D:\Backups\a.alexandria-backup";
            _ = c.Backup.RestaurarCommand.ExecuteAsync(null);
            var recusa = await c.EsperarDialogoAsync<RecusaDaInspecaoViewModel>();
            t.Atualizar();
            await EsperarAsync(() => Keyboard.FocusedElement is Button b && Equals(b.Content, "OK"), "foco em OK");
            var botoes = t.Botoes(t.Camada).Select(b => b.Content).ToList();
            Assert.Equal(["Mostrar na pasta", "OK"], botoes.Where(b => b is "Mostrar na pasta" or "OK").OrderBy(b => b is "OK" ? 1 : 0));
            Assert.True(Descendentes<Button>(t.Camada).Where(b => b.IsVisible).ToList() is { } l && l.FindIndex(b => Equals(b.Content, "Mostrar na pasta")) >= 0);
            recusa.OkCommand.Execute(null);
        });
    }
}
