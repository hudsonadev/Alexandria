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
/// E3-4 pela janela COMPLETA (DI real, MainWindow real, WebView2/PDF.js reais, SQLite real, copia do livro): com o foco no viewer, Ctrl+G
/// abre o campo "Ir para a pagina" na barra, digitar e Enter vai a pagina, e Ctrl+= muda o zoom mostrado na barra. As teclas entram pelo CDP
/// (Input.dispatchKeyEvent) no renderer: provam viewer, protocolo, ViewModel e tela juntos (o roteamento do teclado FISICO e do harness do app real).
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class TecladoPelaJanelaTests : IClassFixture<AmbienteDoViewer>
{
    private readonly AmbienteDoViewer _amb;

    public TecladoPelaJanelaTests(AmbienteDoViewer ambiente) => _amb = ambiente;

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
    public void Ctrl_G_com_o_foco_no_viewer_abre_o_campo_Enter_vai_a_pagina_e_Ctrl_igual_muda_o_zoom_na_barra()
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

            async Task TeclaNoViewerAsync(string tecla, string codigo, int vk, int modificadores)
            {
                foreach (var tipo in new[] { "rawKeyDown", "keyUp" })
                {
                    var parametros = System.Text.Json.JsonSerializer.Serialize(new { type = tipo, modifiers = modificadores, key = tecla, code = codigo, windowsVirtualKeyCode = vk });
                    await host.Controle!.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", parametros);
                }
            }

            try
            {
                await estante.CarregarAsync();
                estante.Livros[0].AbrirCommand.Execute(null);
                await ligacao.UltimaAbertura;
                Assert.Equal(EstadoDoLeitor.Lendo, leitor.Estado);
                await EsperarAsync(() => host.Controle is { } c && c.CoreWebView2 is not null, "WebView2 nao iniciou");
                await EsperarAsync(() => leitor.ZoomAtual.Valor is not null && vista.MostrarZoom, "a barra nao mostrou o zoom");
                var campo = vista.CampoDaPaginaDoLeitor;
                var zoomInicial = vista.TextoDoZoom;

                // 1. Ctrl+G (tecla real do navegador, foco no viewer): o campo da barra ganha o foco com a pagina atual selecionada.
                await TeclaNoViewerAsync("g", "KeyG", 71, 2);
                await EsperarAsync(() => campo.IsKeyboardFocused, "o Ctrl+G do viewer nao focou o campo");
                Assert.Equal(leitor.PaginaAtual.ToString(), campo.SelectedText);

                // 2. Digitar uma pagina valida e Enter: o viewer vai a ela e o foco volta ao viewer.
                var destino = Math.Min(7, livro.TotalPaginas);
                campo.Text = destino.ToString();
                campo.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(campo)!, 0, System.Windows.Input.Key.Enter)
                    { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                await EsperarAsync(() => leitor.PaginaAtual == destino, $"o Enter nao levou o viewer a p. {destino}");
                await EsperarAsync(() => campo.Text == destino.ToString() && !campo.IsKeyboardFocused, "o campo nao mostrou a pagina nova ou manteve o foco");

                // 3. Pagina fora do livro: erro ao lado, o viewer nao se mexe.
                await TeclaNoViewerAsync("g", "KeyG", 71, 2);
                await EsperarAsync(() => campo.IsKeyboardFocused, "o segundo Ctrl+G nao focou o campo");
                campo.Text = (livro.TotalPaginas + 1).ToString();
                campo.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(campo)!, 0, System.Windows.Input.Key.Enter)
                    { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                await EsperarAsync(() => vista.TemErroDoCampo, "a pagina fora do livro nao mostrou erro");
                Assert.Equal($"Digite uma página de 1 a {livro.TotalPaginas}", vista.TextoDoErroDoCampo.Text);
                Assert.Equal(destino, leitor.PaginaAtual);
                campo.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(campo)!, 0, System.Windows.Input.Key.Escape)
                    { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                await EsperarAsync(() => !vista.TemErroDoCampo && !campo.IsKeyboardFocused, "o Esc nao cancelou o campo");
                Assert.Equal(EstadoDoLeitor.Lendo, leitor.Estado);

                // 4. Ctrl+= (zoom +) com o foco no viewer: o texto do zoom na barra muda; Ctrl+0 volta ao ajuste.
                await TeclaNoViewerAsync("=", "Equal", 187, 2);
                await EsperarAsync(() => vista.TextoDoZoom != zoomInicial, "o Ctrl+= do viewer nao mudou o zoom da barra");
                Assert.Equal(EstadoDoLeitor.Lendo, leitor.Estado);
                await TeclaNoViewerAsync("0", "Digit0", 48, 2);
                await EsperarAsync(() => vista.TextoDoZoom == zoomInicial, "o Ctrl+0 do viewer nao voltou ao ajuste");

                // 5. F6 com o foco no viewer: sem marcas na regua, o painel (sempre com as abas Marcadores, Destaques e Notas desde o E4-3) e a proxima
                // regiao.
                await TeclaNoViewerAsync("F6", "F6", 117, 0);
                await EsperarAsync(() => vista.BotaoDaAbaMarcadores.IsKeyboardFocused, "o F6 do viewer nao levou o foco ao painel (aba Marcadores)");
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
