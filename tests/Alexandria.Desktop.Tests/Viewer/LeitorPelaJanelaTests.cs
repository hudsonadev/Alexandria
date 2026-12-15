using System.Windows;
using System.Windows.Threading;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Configuracao;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Leitor;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Configuracao;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Logs;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Extensions.DependencyInjection;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E3-2, caminho completo da INTERFACE em processo: DI real, MainWindow real, WebView2/PDF.js reais, SQLite real numa raiz temporaria e
/// uma COPIA do livro. Abre pelo comando da capa (nunca por OpenFileDialog), confirma a pagina desenhada, volta e confere o Continuar.
/// Categoria Viewer.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class LeitorPelaJanelaTests : IClassFixture<AmbienteDoViewer>
{
    private readonly AmbienteDoViewer _amb;

    public LeitorPelaJanelaTests(AmbienteDoViewer ambiente) => _amb = ambiente;

    /// <summary>O processo do navegador solta o perfil um instante depois do Close; tenta de novo por ate 10 s e, se nao der, deixa na pasta temporaria.</summary>
    private static void LimparRaiz(RaizTemporaria raiz)
    {
        for (var i = 0; i < 40; i++)
        {
            try
            {
                raiz.Dispose();
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(250);
            }
        }
    }

    [FatoDoViewer]
    public void Capa_abre_o_livro_na_janela_real_renderiza_a_pagina_volta_e_a_Estante_mostra_o_Continuar()
    {
        var raiz = new RaizTemporaria();
        var pastas = new PastasDoAplicativo(raiz.Caminho);
        pastas.GarantirCriadas();
        var original = _amb.Livros.First(l => _amb.PaginasEsperadas[l] >= 30);
        var nome = Path.GetFileName(original);
        var id = LivroId.Novo(DateTimeOffset.UtcNow.AddMinutes(-5));
        var relativo = "livros/" + id + "/" + nome;
        var destino = Path.Combine(pastas.Livros, id.ToString(), nome);
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        File.Copy(Path.Combine(_amb.PastaDasCopias, nome), destino); // copia da copia; livros/ do repositorio nunca e fonte direta

        var fabrica = new FabricaDeConexaoSqlite(pastas.ArquivoDoBanco);
        new MigradorDeBanco(fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();
        var livro = new Livro(
            id, "Livro de teste", "Autora", null, null, null, FonteDosMetadados.Pdf, relativo, nome,
            new FileInfo(destino).Length, new HashSha256(_amb.HashDosOriginais[nome].ToLowerInvariant()),
            _amb.PaginasEsperadas[original], SituacaoTexto.Ok, 1, DateTimeOffset.UtcNow.AddMinutes(-5), null);

        LeitorViewUiTests.Sta(async () =>
        {
            await using (var trabalho = await new FabricaDeUnidadeDeTrabalho(fabrica).CriarAsync(CancellationToken.None))
            {
                await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
                await trabalho.ConfirmarAsync(CancellationToken.None);
            }

            using var instancia = InstanciaUnica.Adquirir(RaizTemporaria.NovoIdentificador());
            using var log = FabricaDeLog.Criar(pastas.Logs);
            var contexto = new ContextoDePartida(
                instancia, pastas, new ArquivoDeConfiguracaoLocal(pastas.ArquivoDeConfiguracao), ConfiguracaoLocal.Padrao,
                FabricaDeLog.ComoFabricaDeLoggers(log), new AvisoGravador(), new WebView2Falso("1"), "1.0.0");
            var colecao = new ServiceCollection();
            RegistroDeServicos.Registrar(colecao, contexto);
            await using var provedor = colecao.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

            var janela = provedor.GetRequiredService<MainWindow>();
            var estante = provedor.GetRequiredService<EstanteViewModel>();
            var leitor = provedor.GetRequiredService<LeitorViewModel>();
            var shell = provedor.GetRequiredService<ShellDaJanela>();
            var ligacao = provedor.GetRequiredService<LigacaoEstanteLeitor>();
            var host = provedor.GetRequiredService<JanelaDoLeitor>();
            host.Diagnostico = true;
            janela.Left = -20000;
            janela.Top = 0;
            janela.ShowInTaskbar = false;
            JanelasDeTeste.Mostrar(janela);
            try
            {
                await estante.CarregarAsync();
                Assert.Single(estante.Livros);
                Assert.Null(estante.Continuar);

                // 1. O comando da capa (o mesmo do clique e do Enter) abre o livro no Leitor.
                estante.Livros[0].AbrirCommand.Execute(null);
                await ligacao.UltimaAbertura;
                Assert.True(leitor.Estado == EstadoDoLeitor.Lendo, "Estado: " + leitor.Estado + " " + leitor.CodigoDoErro + " " + leitor.MensagemDoErro);
                Assert.Equal(TelaDaJanela.Leitor, shell.Tela);
                Assert.Equal(Visibility.Visible, janela.LeitorView.Visibility);
                Assert.Equal(Visibility.Collapsed, janela.EstanteView.Visibility);

                // 2. A pagina foi desenhada de verdade (canvas com tamanho no DOM do PDF.js).
                var desenhou = false;
                for (var i = 0; i < 100 && !desenhou; i++)
                {
                    var js = await host.Controle!.CoreWebView2.ExecuteScriptAsync("document.querySelectorAll('#paginas canvas').length");
                    desenhou = int.TryParse(js, out var n) && n > 0;
                    if (!desenhou)
                    {
                        await Task.Delay(300);
                    }
                }

                Assert.True(desenhou, "Nenhuma pagina foi desenhada em 30 s.");
                await leitor.IrParaPaginaAsync(3);
                await Task.Delay(800); // a posicao chega ao ViewModel pelo evento do viewer

                // 3. Voltar: salva, fecha o documento, mostra a Estante, recarrega e o Continuar aponta para o livro.
                await leitor.VoltarAsync();
                await shell.RecargaDaEstante;
                Assert.Equal(TelaDaJanela.Estante, shell.Tela);
                Assert.Equal(Visibility.Visible, janela.EstanteView.Visibility);
                Assert.NotNull(estante.Continuar);
                Assert.Equal(id, estante.Continuar!.Id);
                Assert.Contains("Lido hoje", estante.Continuar.Quando);
                Assert.Equal(1, host.ViewersCriados);
            }
            finally
            {
                janela.Close();
            }

            _amb.VerificarOriginaisIntactos();
        });

        LimparRaiz(raiz);
    }

    /// <summary>
    /// E3-3 pela janela COMPLETA (DI real, MainWindow real, WebView2/PDF.js reais, SQLite real, copia do livro): marca pelo botao da barra e
    /// pelo Ctrl+D com o foco no viewer, ve a marca na regua e no painel, vai ao marcador pelo painel e pela regua, exclui, volta e reabre.
    /// Ctrl+D e a tecla de verdade do navegador (CDP Input.dispatchKeyEvent): alterna UMA vez so (o KeyBinding do WPF nao entra em jogo).
    /// </summary>
    [FatoDoViewer]
    public void Marcadores_pela_janela_real_botao_Ctrl_D_regua_painel_ir_excluir_voltar_e_reabrir()
    {
        var raiz = new RaizTemporaria();
        var pastas = new PastasDoAplicativo(raiz.Caminho);
        pastas.GarantirCriadas();
        var original = _amb.Livros.First(l => _amb.PaginasEsperadas[l] >= 60);
        var nome = Path.GetFileName(original);
        var id = LivroId.Novo(DateTimeOffset.UtcNow.AddMinutes(-5));
        var relativo = "livros/" + id + "/" + nome;
        var destino = Path.Combine(pastas.Livros, id.ToString(), nome);
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        File.Copy(Path.Combine(_amb.PastaDasCopias, nome), destino); // copia da copia; livros/ do repositorio nunca e fonte direta

        var fabrica = new FabricaDeConexaoSqlite(pastas.ArquivoDoBanco);
        new MigradorDeBanco(fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();
        var livro = new Livro(
            id, "Livro de teste", "Autora", null, null, null, FonteDosMetadados.Pdf, relativo, nome,
            new FileInfo(destino).Length, new HashSha256(_amb.HashDosOriginais[nome].ToLowerInvariant()),
            _amb.PaginasEsperadas[original], SituacaoTexto.Ok, 1, DateTimeOffset.UtcNow.AddMinutes(-5), null);

        LeitorViewUiTests.Sta(async () =>
        {
            await using (var trabalho = await new FabricaDeUnidadeDeTrabalho(fabrica).CriarAsync(CancellationToken.None))
            {
                await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
                await trabalho.ConfirmarAsync(CancellationToken.None);
            }

            using var instancia = InstanciaUnica.Adquirir(RaizTemporaria.NovoIdentificador());
            using var log = FabricaDeLog.Criar(pastas.Logs);
            var contexto = new ContextoDePartida(
                instancia, pastas, new ArquivoDeConfiguracaoLocal(pastas.ArquivoDeConfiguracao), ConfiguracaoLocal.Padrao,
                FabricaDeLog.ComoFabricaDeLoggers(log), new AvisoGravador(), new WebView2Falso("1"), "1.0.0");
            var colecao = new ServiceCollection();
            RegistroDeServicos.Registrar(colecao, contexto);
            await using var provedor = colecao.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

            var janela = provedor.GetRequiredService<MainWindow>();
            var estante = provedor.GetRequiredService<EstanteViewModel>();
            var leitor = provedor.GetRequiredService<LeitorViewModel>();
            var ligacao = provedor.GetRequiredService<LigacaoEstanteLeitor>();
            var shell = provedor.GetRequiredService<ShellDaJanela>();
            var host = provedor.GetRequiredService<JanelaDoLeitor>();
            host.Diagnostico = true;
            janela.Left = -20000;
            janela.Top = 0;
            janela.ShowInTaskbar = false;
            JanelasDeTeste.Mostrar(janela);
            var vista = janela.LeitorView;

            async Task EsperarAsync(Func<bool> condicao, string motivo, int segundos = 20)
            {
                for (var i = 0; i < segundos * 20 && !condicao(); i++)
                {
                    await Task.Delay(50);
                }

                Assert.True(condicao(), motivo);
            }

            async Task IrParaAsync(int pagina)
            {
                await leitor.IrParaPaginaAsync(pagina);
                await EsperarAsync(() => leitor.PaginaAtual == pagina, $"o viewer nao chegou a p. {pagina}");
            }

            async Task TeclaCtrlDNoViewerAsync()
            {
                foreach (var tipo in new[] { "rawKeyDown", "keyUp" })
                {
                    var parametros = System.Text.Json.JsonSerializer.Serialize(new { type = tipo, modifiers = 2, key = "d", code = "KeyD", windowsVirtualKeyCode = 68 });
                    await host.Controle!.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", parametros);
                }
            }

            static void Clicar(System.Windows.Controls.Primitives.ButtonBase botao) =>
                typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(botao, null);

            try
            {
                await estante.CarregarAsync();
                estante.Livros[0].AbrirCommand.Execute(null);
                await ligacao.UltimaAbertura;
                Assert.Equal(EstadoDoLeitor.Lendo, leitor.Estado);
                await EsperarAsync(() => host.Controle is { } c && c.CoreWebView2 is not null, "WebView2 nao iniciou");
                Assert.Empty(vista.ReguaDoLeitor.Marcas);
                Assert.Equal(Visibility.Visible, vista.PainelDoLeitor.Visibility);

                // 1. Botao da barra marca a p. 1; Ctrl+D (tecla real do navegador, foco no viewer) marca a p. 40: uma troca cada.
                Clicar(vista.BotaoDoMarcador);
                await EsperarAsync(() => leitor.ContagemDeMarcadores == 1 && vista.BotaoDoMarcador.IsChecked == true, "o botao nao marcou a p. 1");
                await IrParaAsync(40);
                await TeclaCtrlDNoViewerAsync();
                await EsperarAsync(() => leitor.ContagemDeMarcadores == 2, "o Ctrl+D do viewer nao marcou a p. 40");
                await Task.Delay(600); // se a tecla chegasse tambem ao WPF, a segunda troca desmarcaria a p. 40
                Assert.Equal(2, leitor.ContagemDeMarcadores);
                Assert.True(leitor.PaginaAtualMarcada);
                Assert.True(vista.BotaoDoMarcador.IsChecked);

                // 2. A marca aparece na regua (2 marcas, posicao proporcional) e no painel (2 itens, ESTA PAGINA na p. 40).
                vista.UpdateLayout();
                Assert.Equal([1, 40], vista.ReguaDoLeitor.Marcas.Select(x => x.Marca.Pagina));
                Assert.Equal(2, vista.ListaDoPainel.Items.Count);
                Assert.Contains($"Posição: página 40 de {livro.TotalPaginas}", System.Windows.Automation.AutomationProperties.GetName(vista.ReguaDoLeitor));

                // 3. Ir ao marcador pelo painel (p. 1) e pela marca da regua (p. 40).
                leitor.IrParaMarcadorCommand.Execute(leitor.Marcadores[0]);
                await EsperarAsync(() => leitor.PaginaAtual == 1, "o painel nao levou a p. 1");
                Clicar(vista.ReguaDoLeitor.Marcas[1]);
                await EsperarAsync(() => leitor.PaginaAtual == 40, "a marca da regua nao levou a p. 40");
                vista.ReguaDoLeitor.EscolherPelaCoordenada(24 + (vista.ReguaDoLeitor.ActualWidth - 48) / 2);
                await EsperarAsync(() => leitor.PaginaAtual == (int)Math.Round(0.5 * (livro.TotalPaginas - 1), MidpointRounding.AwayFromZero) + 1, "o trilho nao levou ao meio do livro");

                // 4. Excluir o marcador da p. 1 pelo painel; o banco confirma.
                leitor.ExcluirMarcadorCommand.Execute(leitor.Marcadores[0]);
                await EsperarAsync(() => leitor.ContagemDeMarcadores == 1, "excluir nao tirou o marcador da p. 1");
                Assert.Equal([40], leitor.Marcadores.Where(x => !x.ExclusaoRecente).Select(x => x.Pagina)); // a linha de desfazer (E3-5) fica 5 s

                // 5. Voltar, reabrir pela capa: o marcador persiste (regua e painel carregados ANTES do viewer terminar de abrir).
                await leitor.VoltarAsync();
                await shell.RecargaDaEstante;
                estante.Livros[0].AbrirCommand.Execute(null);
                await ligacao.UltimaAbertura;
                Assert.Equal(EstadoDoLeitor.Lendo, leitor.Estado);
                Assert.Equal([40], leitor.Marcadores.Select(x => x.Pagina));
                vista.UpdateLayout();
                Assert.Equal([40], vista.ReguaDoLeitor.Marcas.Select(x => x.Marca.Pagina));
                Assert.Equal(1, host.ViewersCriados);
            }
            finally
            {
                janela.Close();
            }

            _amb.VerificarOriginaisIntactos();
        });

        LimparRaiz(raiz);
    }
}
