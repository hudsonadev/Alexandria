using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Viewer;
using Alexandria.Domain;
using static Alexandria.Desktop.Tests.Leitor.AjudaDeUi;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// E3-5, os erros de tela cheia do Leitor NA TELA (WPF, fakes, sem WebView2): textos, botoes, hierarquia, foco inicial, Detalhes, Copiar,
/// pastas e o que a barra mostra. Os textos esperados sao os da spec (LEITOR-ERROS.md secoes 3 e 6), escritos aqui por extenso e NAO lidos do
/// codigo, para a tela falhar se a correcao sumir.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class ErrosDoViewerPelaTelaUiTests
{
    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    private const string TentePeloApp = "Tente de novo. Se o erro voltar, feche e abra o ALEXANDRIA.";
    private const string NadaAlterado = "Nada foi alterado.";
    private const string DeTentarDeNovo = "Tentar de novo";
    private const string Voltar = "Voltar à biblioteca";

    private enum H { Principal, Secundario, Fantasma, Perigo }

    private sealed record Esperado(
        string Titulo, string[] Paragrafos, int? Firme, (string Rotulo, H Estilo)[] Botoes, bool Detalhes, string Codigo, bool BarraComTitulo = true);

    private static Esperado[] Tabela =>
    [
        new("As páginas não carregaram",
            ["A parte do ALEXANDRIA que mostra as páginas não iniciou.", NadaAlterado, TentePeloApp], 1,
            [(DeTentarDeNovo, H.Principal)], true, "viewer_indisponivel"),
        new("As páginas não carregaram",
            ["A parte do ALEXANDRIA que mostra as páginas demorou demais para responder.", NadaAlterado, TentePeloApp], 1,
            [(DeTentarDeNovo, H.Principal)], true, "viewer_nao_respondeu"),
        new("As páginas não carregaram",
            [
                "Os arquivos que mostram as páginas não são desta versão do ALEXANDRIA (1.0.0). A instalação pode ter ficado incompleta.",
                NadaAlterado,
                "Instale o ALEXANDRIA de novo. Seus livros e anotações ficam na pasta de dados e não são afetados.",
            ], 1,
            [(Voltar, H.Secundario)], true, "viewer_versao_incompativel"),
        new("Não deu para abrir este livro",
            ["A parte do ALEXANDRIA que mostra as páginas encontrou um erro inesperado ao abrir o PDF.", NadaAlterado, TentePeloApp], 1,
            [(DeTentarDeNovo, H.Principal)], true, "leitor_falha_ao_abrir"),
        new("Não deu para abrir este livro",
            [
                "A biblioteca não respondeu ao buscar as informações dele. Às vezes outro programa, como um antivírus ou uma ferramenta de backup, está usando o arquivo dela.",
                NadaAlterado,
                "Espere alguns segundos e tente de novo.",
            ], 1,
            [(DeTentarDeNovo, H.Principal)], true, "falha_ao_ler", BarraComTitulo: false),
        new("Este livro não está mais na biblioteca", [], null, [(Voltar, H.Secundario)], false, "livro_nao_encontrado", BarraComTitulo: false),
        new("O PDF deste livro não está mais na pasta",
            [
                "O arquivo “arquivo.pdf” pode ter sido movido, renomeado ou apagado por fora do ALEXANDRIA.",
                "Os marcadores, destaques e notas deste livro continuam salvos.",
                "Se ele foi apagado, restaure-o pela Lixeira do Windows e tente de novo. Se não precisa mais dele, remova o livro da biblioteca.",
            ], 1,
            [(DeTentarDeNovo, H.Secundario), ("Abrir a pasta do livro", H.Fantasma), ("Remover…", H.Perigo)], false, "arquivo_ausente"),
        new("Este PDF pede senha",
            [
                "O arquivo “arquivo.pdf” agora está protegido por senha, e o ALEXANDRIA ainda não abre PDF com senha.",
                "Os marcadores, destaques e notas deste livro continuam salvos.",
                "Tire a senha em outro programa, salve o PDF no mesmo lugar e tente de novo.",
            ], 1,
            [(DeTentarDeNovo, H.Secundario), ("Abrir a pasta do livro", H.Fantasma)], false, "leitor_pdf_protegido_por_senha"),
        new("Este PDF não abre no leitor",
            [
                "Ele entrou na biblioteca, mas a parte do ALEXANDRIA que mostra as páginas não consegue lê-lo. O arquivo pode estar danificado ou usar um recurso que o leitor ainda não conhece.",
                "O livro continua na biblioteca, com seus marcadores, destaques e notas.",
                "Se tiver outra cópia do PDF, baixada ou exportada de novo, importe-a: ela entra como um livro novo.",
            ], 1,
            [(Voltar, H.Secundario)], true, "leitor_pdf_invalido"),
    ];

    /// <summary>Leva o Leitor ao erro do <paramref name="codigo"/> pelos fakes (o caminho real de cada estado).</summary>
    private static async Task LevarAoErroAsync(TelaDoLeitor t, string codigo)
    {
        switch (codigo)
        {
            case "livro_nao_encontrado":
                await t.Vm.AbrirAsync(LivroId.Novo(DateTimeOffset.UnixEpoch));
                return;
            case "falha_ao_ler":
                t.Abrir.Falha = CodigosDeErro.Persistencia.FalhaAoLer;
                break;
            case "arquivo_ausente":
                t.Abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
                break;
            default:
                t.Viewer.AoAbrir = (_, _) => Task.FromResult(Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(new CodigoErro(codigo))));
                break;
        }

        await t.Vm.AbrirAsync(t.Livro.Id);
    }

    private static Style Estilo(TelaDoLeitor t, H h) =>
        (Style)t.Vista.FindResource(h switch { H.Principal => "BotaoPrimario", H.Secundario => "BotaoSecundario", H.Fantasma => "BotaoFantasma", _ => "BotaoPerigoContorno" });

    [Fact]
    public void Cada_erro_mostra_os_textos_da_spec_os_botoes_na_hierarquia_certa_o_foco_no_primeiro_e_a_barra_enxuta()
    {
        Sta(async () =>
        {
            foreach (var e in Tabela)
            {
                using var t = new TelaDoLeitor();
                await LevarAoErroAsync(t, e.Codigo);
                t.Atualizar();
                await EsperarAsync(() => t.Vista.BotoesDoErro.Count > 0 && t.Vista.BotoesDoErro[0].IsKeyboardFocused, "foco no primeiro botao: " + e.Codigo);
                t.Atualizar();
                var onde = " [" + e.Codigo + "]";

                Assert.Equal(EstadoDoLeitor.Erro, t.Vm.Estado);
                Assert.Equal(e.Titulo, t.Vista.TituloDoBlocoDeErro.Text);
                Assert.Equal(e.Paragrafos, t.Vista.ParagrafosDoBlocoDeErro.Children.OfType<TextBlock>().Select(p => p.Text));
                for (var i = 0; i < e.Paragrafos.Length; i++)
                {
                    var bloco = (TextBlock)t.Vista.ParagrafosDoBlocoDeErro.Children[i];
                    var esperada = i == e.Firme ? "Marmore" : "Tinta2";
                    Assert.Equal(((SolidColorBrush)t.Vista.FindResource(esperada)).Color, ((SolidColorBrush)bloco.Foreground).Color);
                }

                Assert.Equal(e.Botoes.Select(b => b.Rotulo), t.Vista.BotoesDoErro.Select(b => b.Content));
                for (var i = 0; i < e.Botoes.Length; i++)
                {
                    Assert.True(ReferenceEquals(Estilo(t, e.Botoes[i].Estilo), t.Vista.BotoesDoErro[i].Style), "estilo do botao " + e.Botoes[i].Rotulo + onde);
                }

                // Um principal por estado, no maximo; "Remover…" e Detalhes ficam a direita do bloco.
                Assert.True(t.Vista.BotoesDoErro.Count(b => ReferenceEquals(b.Style, Estilo(t, H.Principal))) <= 1);
                Assert.Equal(e.Detalhes, t.Vista.BotaoDosDetalhes is not null);
                if (e.Detalhes)
                {
                    Assert.Equal("Detalhes", t.Vista.BotaoDosDetalhes!.Content);
                    Assert.Equal("Detalhes do erro", AutomationProperties.GetName(t.Vista.BotaoDosDetalhes));
                    Assert.Same(((FrameworkElement)t.Vista.FindName("AcoesADireita")), t.Vista.BotaoDosDetalhes.Parent);
                }

                if (e.Botoes.Any(b => b.Estilo == H.Perigo))
                {
                    Assert.Same(((FrameworkElement)t.Vista.FindName("AcoesADireita")), t.Vista.BotoesDoErro.Single(b => b.Content is "Remover…").Parent);
                }

                // Foco inicial no primeiro botao do bloco.
                Assert.True(t.Vista.BotoesDoErro[0].IsKeyboardFocused, "foco inicial" + onde);

                // Barra: so Biblioteca, o separador e o titulo; nada de pagina, zoom, marcador, painel nem regua; nada de caminho na tela.
                Assert.Equal(Visibility.Visible, t.Vista.BotaoVoltarDaBarra.Visibility);
                Assert.Equal(Visibility.Collapsed, ((FrameworkElement)t.Vista.FindName("PaginaEZoom")).Visibility);
                Assert.Equal(Visibility.Collapsed, ((FrameworkElement)t.Vista.FindName("ReservaDasAcoes")).Visibility);
                Assert.Equal(Visibility.Collapsed, t.Vista.ReguaDoLeitor.Visibility);
                Assert.Equal(Visibility.Collapsed, t.Vista.PainelDoLeitor.Visibility);
                Assert.Equal(e.BarraComTitulo, ((FrameworkElement)t.Vista.FindName("Separador")).IsVisible);
                var tituloDaBarra = string.Concat(((TextBlock)t.Vista.FindName("TituloEAutor")).Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text)).Trim('\u2003', ' ');
                Assert.Equal(e.BarraComTitulo, tituloDaBarra.Contains("Meditações", StringComparison.Ordinal));
                var tudo = string.Join("\n", Descendentes<TextBlock>(t.Vista.BlocoDeErro).Select(x => x.Text));
                Assert.DoesNotContain(@":\", tudo);

                // O WebView2 continua fora da janela (nunca Hidden/Collapsed) e a tela de erro nunca fica sobre ele.
                var area = (Grid)t.Vista.FindName("AreaDoViewer");
                Assert.True(area.Margin.Left < -1000, "o viewer sai da tela pela margem");
                Assert.NotEqual(Visibility.Collapsed, area.Visibility);
                Assert.NotEqual(Visibility.Hidden, area.Visibility);

                await t.Vm.DisposeAsync();
            }
        });
    }

    [Fact]
    public void Enter_no_botao_com_foco_aciona_Tentar_de_novo_e_o_livro_volta_a_abrir()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor();
            var falhas = 1;
            t.Viewer.AoAbrir = (_, _) => falhas-- > 0
                ? Task.FromResult(Resultado<AberturaDoDocumento>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerIndisponivel)))
                : Task.FromResult(Resultado<AberturaDoDocumento>.Ok(new AberturaDoDocumento(340)));
            await t.Vm.AbrirAsync(t.Livro.Id);
            t.Atualizar();
            var botao = t.Vista.BotoesDoErro[0];
            await EsperarAsync(() => botao.IsKeyboardFocused, "foco");

            Clicar(botao); // o mesmo que Enter no botao focado (padrao Invoke)
            await EsperarAsync(() => t.Vm.Estado == EstadoDoLeitor.Lendo, "Tentar de novo nao reabriu o livro");
            Assert.Equal(2, t.Viewer.Pedidos.Count);
            await t.Vm.DisposeAsync();
        });
    }

    // ---------- viewer caiu ----------

    [Fact]
    public void Primeira_queda_oferece_Reabrir_na_pagina_gravada_sem_perder_o_foco_quando_a_posicao_chega_e_Reabrir_volta_a_ler()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor();
            await t.AbrirLivroAsync(1);
            t.Viewer.Mudou(9);
            await EsperarAsync(() => t.Vm.PaginaAtual == 9, "p. 9");
            t.Viewer.Cair();
            await EsperarAsync(() => t.Vm.Estado == EstadoDoLeitor.Erro, "queda");
            t.Atualizar();
            var primeiro = t.Vista.BotoesDoErro[0];
            await EsperarAsync(() => primeiro.IsKeyboardFocused, "foco inicial");

            // A posicao gravada chega depois da queda: o botao muda no lugar, a mesma instancia, sem perder o foco.
            await EsperarAsync(() => t.Vm.ApresentacaoDoErro?.PaginaParaReabrir == 9, "o Reabrir nao ficou na p. 9");
            t.Atualizar();
            Assert.Same(primeiro, t.Vista.BotoesDoErro[0]);
            Assert.True(primeiro.IsKeyboardFocused, "trocar 'Tentar de novo' por 'Reabrir na p. 9' nao pode tirar o foco");
            Assert.Equal("A leitura foi interrompida", t.Vista.TituloDoBlocoDeErro.Text);
            Assert.Equal(
                ["A parte do ALEXANDRIA que mostra as páginas fechou sem aviso.", "Sua posição na p. 9 e as anotações deste livro continuam salvas."],
                t.Vista.ParagrafosDoBlocoDeErro.Children.OfType<TextBlock>().Select(p => p.Text));
            Assert.Equal("Reabrir na p. 9", primeiro.Content);
            Assert.Equal("Reabrir na página 9", AutomationProperties.GetName(primeiro));
            Assert.True(ReferenceEquals(Estilo(t, H.Principal), primeiro.Style));

            Clicar(primeiro);
            await EsperarAsync(() => t.Vm.Estado == EstadoDoLeitor.Lendo, "Reabrir nao voltou a ler");
            Assert.Equal(2, t.Viewer.Pedidos.Count);
            Assert.Equal(9, t.Salvar.Gravada(t.Livro.Id)!.Pagina.Valor);
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Segunda_queda_do_mesmo_livro_acrescenta_a_frase_de_fechar_e_abrir_o_app_e_a_posicao_1_vira_Tentar_de_novo()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor();
            await t.AbrirLivroAsync(1);
            t.Viewer.Mudou(12);
            await EsperarAsync(() => t.Vm.PaginaAtual == 12, "p. 12");
            t.Viewer.Cair();
            await EsperarAsync(() => t.Vm.ApresentacaoDoErro?.PaginaParaReabrir == 12, "1a queda");
            t.Atualizar();
            Assert.Equal(2, t.Vista.ParagrafosDoBlocoDeErro.Children.Count); // 1a queda: sem a frase de fechar e abrir

            await t.Vm.TentarDeNovoAsync();
            await EsperarAsync(() => t.Vm.Estado == EstadoDoLeitor.Lendo, "reabriu");
            t.Viewer.Cair();
            await EsperarAsync(() => t.Vm.Estado == EstadoDoLeitor.Erro && t.Vm.ApresentacaoDoErro?.Estado == EstadoDeErroDoLeitor.ViewerCaiuDeNovo, "2a queda");
            await EsperarAsync(() => t.Vm.ApresentacaoDoErro?.PaginaParaReabrir == 12, "posicao da 2a queda");
            t.Atualizar();

            Assert.Equal("A leitura foi interrompida", t.Vista.TituloDoBlocoDeErro.Text);
            Assert.Equal(
                [
                    "A parte do ALEXANDRIA que mostra as páginas fechou sem aviso, pela segunda vez.",
                    "Sua posição na p. 12 e as anotações deste livro continuam salvas.",
                    "Se acontecer de novo, feche e abra o ALEXANDRIA.",
                ],
                t.Vista.ParagrafosDoBlocoDeErro.Children.OfType<TextBlock>().Select(p => p.Text));
            Assert.Equal("Reabrir na p. 12", t.Vista.BotoesDoErro.Single().Content);
            await t.Vm.DisposeAsync();
        });

        Sta(async () =>
        {
            // Livro que nunca saiu da p. 1: nao ha "p. 1" para reabrir; o botao diz Tentar de novo e a linha firme so fala das anotacoes.
            using var t = new TelaDoLeitor();
            await t.Vm.AbrirAsync(t.Livro.Id);
            t.Viewer.Cair();
            await EsperarAsync(() => t.Vm.Estado == EstadoDoLeitor.Erro, "queda");
            t.Atualizar();
            Assert.Equal(DeTentarDeNovo, t.Vista.BotoesDoErro.Single().Content);
            Assert.Equal(
                ["A parte do ALEXANDRIA que mostra as páginas fechou sem aviso.", "As anotações deste livro continuam salvas."],
                t.Vista.ParagrafosDoBlocoDeErro.Children.OfType<TextBlock>().Select(p => p.Text));
            await t.Vm.DisposeAsync();
        });
    }

    // ---------- Detalhes, Copiar, pastas ----------

    [Fact]
    public void Detalhes_abre_a_direita_com_codigo_e_log_a_ordem_de_Tab_segue_a_spec_e_Detalhes_e_expandir_recolher()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor();
            await t.AbrirLivroAsync(1);
            t.Viewer.Cair();
            await EsperarAsync(() => t.Vm.Estado == EstadoDoLeitor.Erro, "queda");
            t.Atualizar();
            var detalhes = t.Vista.BotaoDosDetalhes!;
            var peer = (System.Windows.Automation.Provider.IExpandCollapseProvider)UIElementAutomationPeer.CreatePeerForElement(detalhes).GetPattern(PatternInterface.ExpandCollapse)!;

            Assert.Equal(Visibility.Collapsed, t.Vista.RegiaoDeDetalhes.Visibility);
            Assert.Equal(ExpandCollapseState.Collapsed, peer.ExpandCollapseState);
            detalhes.IsChecked = true;
            t.Atualizar();
            Assert.Equal(ExpandCollapseState.Expanded, peer.ExpandCollapseState);
            Assert.Equal(Visibility.Visible, t.Vista.RegiaoDeDetalhes.Visibility);
            Assert.Equal(["Código: viewer_caiu", @"Detalhes no log: %LOCALAPPDATA%\ALEXANDRIA\logs"], t.Vista.LinhasDosDetalhes.Children.OfType<TextBlock>().Select(x => x.Text));
            Assert.Equal(["Copiar", "Abrir pasta de logs"], t.Vista.AcoesDentroDosDetalhes.Children.OfType<Button>().Select(b => b.Content));
            Assert.Equal(
                ["Copiar detalhes do erro", "Abrir pasta de logs"],
                t.Vista.AcoesDentroDosDetalhes.Children.OfType<Button>().Select(AutomationProperties.GetName));

            // Ordem de Tab: Biblioteca (barra) > botoes do bloco > Detalhes > Copiar > Abrir pasta de logs.
            t.Vista.BotaoVoltarDaBarra.Focus();
            var ordem = new List<string> { Nome(Keyboard.FocusedElement) };
            for (var i = 0; i < 4; i++)
            {
                ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                ordem.Add(Nome(Keyboard.FocusedElement));
            }

            Assert.Equal(["Voltar para a biblioteca", "Tentar de novo", "Detalhes do erro", "Copiar detalhes do erro", "Abrir pasta de logs"], ordem);

            detalhes.IsChecked = false;
            t.Atualizar();
            Assert.Equal(ExpandCollapseState.Collapsed, peer.ExpandCollapseState);
            Assert.Equal(Visibility.Collapsed, t.Vista.RegiaoDeDetalhes.Visibility);
            await t.Vm.DisposeAsync();

            static string Nome(IInputElement e) => AutomationProperties.GetName((DependencyObject)e) is { Length: > 0 } n ? n : ((ContentControl)e).Content.ToString()!;
        });
    }

    [Fact]
    public void Copiar_poe_o_texto_curto_vira_Copiado_por_2_segundos_com_regiao_viva_Polite_e_volta_a_Copiar()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor();
            await t.AbrirLivroAsync(1);
            t.Viewer.Cair();
            await EsperarAsync(() => t.Vm.Estado == EstadoDoLeitor.Erro, "queda");
            t.Atualizar();
            t.Vista.BotaoDosDetalhes!.IsChecked = true;
            t.Atualizar();
            var copiar = t.Vista.BotaoDeCopiar!;
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(copiar));
            Assert.Equal("Copiar", copiar.Content);

            Clicar(copiar);
            await EsperarAsync(() => t.Vm.Copiado, "Copiar nao copiou");
            t.Atualizar();
            var texto = Assert.Single(t.Area.Textos);
            Assert.StartsWith("ALEXANDRIA 1.0.0 · Leitor · viewer_caiu · ", texto);
            Assert.DoesNotContain("Meditações", texto);
            Assert.DoesNotContain(@":\", texto);
            Assert.Equal("✓ Copiado", copiar.Content);
            Assert.Equal("Copiado", AutomationProperties.GetName(copiar)); // o anuncio Polite diz o que aconteceu, nao a acao

            t.Relogio.Avancar(TimeSpan.FromSeconds(1.9));
            t.Atualizar();
            Assert.Equal("✓ Copiado", copiar.Content);
            t.Relogio.Avancar(TimeSpan.FromSeconds(0.1));
            t.Atualizar();
            Assert.Equal("Copiar", copiar.Content);
            Assert.Equal("Copiar detalhes do erro", AutomationProperties.GetName(copiar));
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Abrir_pasta_de_logs_chama_o_explorador_e_o_botao_some_se_ele_falhar_sem_mostrar_caminho()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor();
            await t.AbrirLivroAsync(1);
            t.Viewer.Cair();
            await EsperarAsync(() => t.Vm.Estado == EstadoDoLeitor.Erro, "queda");
            t.Atualizar();
            t.Vista.BotaoDosDetalhes!.IsChecked = true;
            t.Atualizar();
            var logs = t.Vista.AcoesDentroDosDetalhes.Children.OfType<Button>().Single(b => b.Content is "Abrir pasta de logs");

            Clicar(logs);
            await EsperarAsync(() => t.Explorador.PastasAbertas.Count == 1, "o explorador nao foi chamado");
            Assert.Equal([@"C:\logs"], t.Explorador.PastasAbertas);
            t.Atualizar();
            Assert.True(logs.IsVisible);
            Assert.DoesNotContain(@"C:\logs", string.Join("\n", Descendentes<TextBlock>(t.Vista.BlocoDeErro).Select(x => x.Text))); // o caminho nunca aparece

            t.Explorador.AbrirPastaFunciona = false;
            Clicar(logs);
            await EsperarAsync(() => !t.Vm.PodeAbrirPastaDeLogs, "a falha do explorador nao desligou o botao");
            t.Atualizar();
            Assert.False(logs.IsVisible, "se o Explorer falhar o botao some");
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Abrir_a_pasta_do_livro_chama_o_explorador_e_o_botao_some_se_ele_falhar()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor();
            t.Abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
            await t.Vm.AbrirAsync(t.Livro.Id);
            t.Atualizar();
            var pasta = t.Vista.BotoesDoErro.Single(b => b.Content is "Abrir a pasta do livro");
            Assert.Equal("Abrir a pasta do livro", AutomationProperties.GetName(pasta));

            Clicar(pasta);
            await EsperarAsync(() => t.Explorador.PastasAbertas.Count == 1, "o explorador nao foi chamado");
            Assert.Equal([@"C:\dados\livros\x"], t.Explorador.PastasAbertas);

            t.Explorador.AbrirPastaFunciona = false;
            Clicar(pasta);
            await EsperarAsync(() => !t.Vm.PodeAbrirPastaDoLivro, "a falha nao desligou o botao");
            t.Atualizar();
            Assert.False(pasta.IsVisible);
            await t.Vm.DisposeAsync();
        });
    }

    // ---------- (3) automacao dos botoes do erro ----------

    [Fact]
    public void O_bloco_tem_Name_titulo_HelpText_corpo_o_titulo_e_regiao_viva_Assertive_e_os_botoes_os_nomes_da_spec()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor();
            t.Abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
            await t.Vm.AbrirAsync(t.Livro.Id);
            t.Atualizar();

            var erro = (FrameworkElement)t.Vista.FindName("Erro");
            Assert.Equal("O PDF deste livro não está mais na pasta", AutomationProperties.GetName(erro));
            Assert.Equal(
                "O arquivo “arquivo.pdf” pode ter sido movido, renomeado ou apagado por fora do ALEXANDRIA. Os marcadores, destaques e notas deste livro continuam salvos. "
                + "Se ele foi apagado, restaure-o pela Lixeira do Windows e tente de novo. Se não precisa mais dele, remova o livro da biblioteca.",
                AutomationProperties.GetHelpText(erro));
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(t.Vista.TituloDoBlocoDeErro));

            Assert.Equal(
                ["Tentar de novo", "Abrir a pasta do livro", "Remover o livro da biblioteca…"],
                t.Vista.BotoesDoErro.Select(AutomationProperties.GetName));
            Assert.Equal("Abre a confirmação", AutomationProperties.GetHelpText(t.Vista.BotoesDoErro[2]));
            Assert.Equal("Voltar para a biblioteca", AutomationProperties.GetName(t.Vista.BotaoVoltarDaBarra));

            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void O_aviso_de_marcador_tem_o_X_com_nome_e_o_texto_como_regiao_viva_Assertive()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 97);
            await t.AbrirLivroAsync(112);
            t.Marcadores.Recusar = () => Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar));
            await t.Vm.AlternarMarcadorCommand.ExecuteAsync(null);
            t.Atualizar();

            var aviso = t.Vista.AvisoDoMarcador;
            Assert.True(aviso.IsVisible);
            var texto = (TextBlock)t.Vista.FindName("TextoDoAvisoDeMarcador");
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(texto));
            Assert.Equal("Não deu para marcar a p. 112. Nada foi alterado; tente de novo.", AutomationProperties.GetName(texto));
            Assert.Equal("Dispensar o aviso", AutomationProperties.GetName((DependencyObject)t.Vista.FindName("BotaoDispensarAviso")));
            await t.Vm.DisposeAsync();
        });
    }

    // ---------- (8) medidas ----------

    [Fact]
    public void O_bloco_de_erro_tem_440_no_total_com_o_filete_a_esquerda_como_nos_prints_e_o_texto_comeca_a_26_do_filete()
    {
        // Contradicao entre o texto da secao 7 ("StackPanel Width=440 e, em volta, o Border": 466) e o prototipo/prints (.erro{width:440; border-left:2;
        // padding-left:24} com box-sizing border-box: 440 no total, filete em x=420 num corpo de 1280). Vale o aprovado nos prints: 440 no total.
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768);
            t.Abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
            await t.Vm.AbrirAsync(t.Livro.Id);
            t.Atualizar();

            var area = t.Vista.AreaDaPaginaDoLeitor;
            Assert.Equal(1280, area.ActualWidth); // sem painel no erro
            var bloco = t.Vista.BlocoDeErro;
            Assert.Equal(440, bloco.ActualWidth);
            Assert.Equal(420, bloco.TranslatePoint(new Point(0, 0), area).X, 1);          // o filete (420-421 no print 1280x800)
            var borda = (Border)bloco;
            Assert.Equal(new Thickness(2, 0, 0, 0), borda.BorderThickness);
            Assert.Equal(new Thickness(24, 0, 0, 0), borda.Padding);
            Assert.Equal(446, t.Vista.TituloDoBlocoDeErro.TranslatePoint(new Point(0, 0), area).X, 0); // 420 + 2 + 24
            Assert.Equal(((SolidColorBrush)t.Vista.FindResource("Terracota")).Color, ((SolidColorBrush)borda.BorderBrush).Color);
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void O_bloco_nunca_passa_da_area_menos_48_em_janela_estreita()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(400, 600);
            t.Abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
            await t.Vm.AbrirAsync(t.Livro.Id);
            t.Atualizar();
            Assert.True(t.Vista.BlocoDeErro.ActualWidth <= t.Vista.AreaDaPaginaDoLeitor.ActualWidth - 48 + 0.5);
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void O_aviso_de_marcador_tem_32_de_altura_total_o_filete_a_16_o_texto_a_30_e_o_X_de_28_no_canto()
    {
        // Prints (1280x800): faixa de 32 no total (borda de cima de 1 px DENTRO dos 32, box-sizing border-box), filete 2x14 em x=16..17, texto em x=30 (16 + 2 + 12 de vao).
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 97);
            await t.AbrirLivroAsync(112);
            t.Marcadores.Recusar = () => Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar));
            await t.Vm.AlternarMarcadorCommand.ExecuteAsync(null);
            t.Atualizar();

            var aviso = t.Vista.AvisoDoMarcador;
            Assert.Equal(32, aviso.ActualHeight, 0); // precisao 0: o arredondamento de layout a 125% de DPI da 32,8 para os 33 antigos; 32 fica 32
            Assert.Equal(new Thickness(0, 1, 0, 0), aviso.BorderThickness);
            var filete = Descendentes<System.Windows.Shapes.Rectangle>(aviso).Single(r => r.Width == 2);
            Assert.Equal(14, filete.ActualHeight, 0);
            Assert.Equal(16, filete.TranslatePoint(new Point(0, 0), aviso).X, 0);
            var centro = filete.TranslatePoint(new Point(0, 7), aviso).Y; // centro vertical da area util (abaixo da borda de 1 px)
            Assert.InRange(centro, 16.5 - 0.8, 16.5 + 0.8); // 0,8 = o arredondamento de pixel a 125% de DPI
            var texto = (TextBlock)t.Vista.FindName("TextoDoAvisoDeMarcador");
            Assert.Equal(30, texto.TranslatePoint(new Point(0, 0), aviso).X, 0);
            var x = Descendentes<Button>(aviso).Single();
            Assert.Equal(28, x.ActualWidth, 0);
            Assert.Equal(28, x.ActualHeight, 0);
            Assert.Equal(aviso.ActualWidth - 8, x.TranslatePoint(new Point(28, 0), aviso).X, 0); // 8 de respiro a direita
            await t.Vm.DisposeAsync();
        });
    }
}
