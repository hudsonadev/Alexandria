using System.Windows;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Configuracao;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Servicos;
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
/// E3-5 pela janela COMPLETA (DI real, MainWindow real, WebView2/PDF.js reais, SQLite real numa raiz temporaria, copia do livro): arquivo
/// ausente com titulo, PDF com senha e PDF invalido, queda do viewer e Reabrir na pagina gravada, desfazer a exclusao de um marcador de ponta
/// a ponta e a tecla Ctrl+O com o foco no viewer. Nunca abre OpenFileDialog; o seletor e um falso registrado depois do registro real.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class ErrosDoLeitorPelaJanelaTests : IClassFixture<AmbienteDoViewer>
{
    private readonly AmbienteDoViewer _amb;

    public ErrosDoLeitorPelaJanelaTests(AmbienteDoViewer ambiente) => _amb = ambiente;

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

    /// <summary>Semeia um livro (com o arquivo dado, ou sem arquivo) e monta a aplicacao inteira; <paramref name="teste"/> roda na thread STA.</summary>
    private void Executar(string? pdfDeOrigem, int totalPaginas, Func<Cenario, Task> teste)
    {
        var raiz = new RaizTemporaria();
        var pastas = new PastasDoAplicativo(raiz.Caminho);
        pastas.GarantirCriadas();
        var id = LivroId.Novo(DateTimeOffset.UtcNow.AddMinutes(-5));
        var nome = "livro-de-teste.pdf";
        var relativo = "livros/" + id + "/" + nome;
        var destino = Path.Combine(pastas.Livros, id.ToString(), nome);
        long tamanho = 1234;
        if (pdfDeOrigem is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            File.Copy(pdfDeOrigem, destino); // sempre uma copia; livros/ do repositorio nunca e fonte direta
            tamanho = new FileInfo(destino).Length;
        }

        var fabrica = new FabricaDeConexaoSqlite(pastas.ArquivoDoBanco);
        new MigradorDeBanco(fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();
        var livro = new Livro(
            id, "Livro de teste", "Autora", null, null, null, FonteDosMetadados.Pdf, relativo, nome, tamanho,
            new HashSha256(new string('b', 64)), totalPaginas, SituacaoTexto.Ok, 1, DateTimeOffset.UtcNow.AddMinutes(-5), null);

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
            var seletor = new Estante.SeletorFalso();
            var colecao = new ServiceCollection();
            RegistroDeServicos.Registrar(colecao, contexto);
            colecao.AddSingleton<ISeletorDeArquivos>(seletor); // o ultimo registro vence: nunca o OpenFileDialog de verdade
            await using var provedor = colecao.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

            var janela = provedor.GetRequiredService<MainWindow>();
            var cenario = new Cenario(
                janela, provedor.GetRequiredService<EstanteViewModel>(), provedor.GetRequiredService<LeitorViewModel>(),
                provedor.GetRequiredService<LigacaoEstanteLeitor>(), provedor.GetRequiredService<JanelaDoLeitor>(), seletor, fabrica, livro);
            cenario.Host.Diagnostico = true;
            janela.Left = -20000;
            janela.Top = 0;
            janela.ShowInTaskbar = false;
            JanelasDeTeste.Mostrar(janela);
            try
            {
                await cenario.Estante.CarregarAsync();
                await teste(cenario);
            }
            finally
            {
                janela.Close();
            }
        });

        LimparRaiz(raiz);
    }

    private sealed record Cenario(
        MainWindow Janela, EstanteViewModel Estante, LeitorViewModel Leitor, LigacaoEstanteLeitor Ligacao, JanelaDoLeitor Host,
        Estante.SeletorFalso Seletor, FabricaDeConexaoSqlite Fabrica, Livro Livro)
    {
        public async Task EsperarAsync(Func<bool> condicao, string motivo, int segundos = 30)
        {
            for (var i = 0; i < segundos * 20 && !condicao(); i++)
            {
                await Task.Delay(50);
            }

            Assert.True(condicao(), motivo);
        }

        public async Task AbrirAsync()
        {
            Estante.Livros[0].AbrirCommand.Execute(null);
            await Ligacao.UltimaAbertura;
        }

        public async Task TeclaNoViewerAsync(string tecla, string codigo, int vk, int modificadores)
        {
            foreach (var tipo in new[] { "rawKeyDown", "keyUp" })
            {
                var parametros = System.Text.Json.JsonSerializer.Serialize(new { type = tipo, modifiers = modificadores, key = tecla, code = codigo, windowsVirtualKeyCode = vk });
                await Host.Controle!.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", parametros);
            }
        }

        public async Task<int> LinhasAsync(string tabela)
        {
            await using var c = Fabrica.Abrir();
            await using var cmd = c.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM {tabela}";
            return Convert.ToInt32(await cmd.ExecuteScalarAsync());
        }
    }

    [FatoDoViewer]
    public void Arquivo_ausente_mostra_o_erro_com_o_titulo_do_livro_e_sem_caminho()
    {
        Executar(pdfDeOrigem: null, totalPaginas: 10, async c =>
        {
            await c.AbrirAsync();

            Assert.Equal(EstadoDoLeitor.Erro, c.Leitor.Estado);
            Assert.Equal("Livro de teste", c.Leitor.Titulo);
            Assert.Equal("Autora", c.Leitor.Autor);
            var a = c.Leitor.ApresentacaoDoErro!;
            Assert.Equal(EstadoDeErroDoLeitor.ArquivoAusente, a.Estado);
            Assert.DoesNotContain(@":\", string.Join("\n", a.Paragrafos.Select(p => p.Texto)));
            Assert.Contains("livro-de-teste.pdf", string.Join("\n", a.Paragrafos.Select(p => p.Texto)));
        });
    }

    [FatoDoViewer]
    public void PDF_com_senha_vira_o_estado_pdf_senha_e_o_invalido_vira_pdf_invalido_ambos_com_titulo()
    {
        var fixtures = PdfsDeTeste.PastaDeFixtures();
        Executar(Path.Combine(fixtures, "protegido_senha_abrir.pdf"), 10, async c =>
        {
            await c.AbrirAsync();
            await c.EsperarAsync(() => c.Leitor.Estado == EstadoDoLeitor.Erro, "o PDF com senha nao virou erro");
            Assert.Equal(EstadoDeErroDoLeitor.PdfSenha, c.Leitor.ApresentacaoDoErro!.Estado);
            Assert.Equal("Livro de teste", c.Leitor.Titulo);
        });

        Executar(Path.Combine(fixtures, "nao_e_pdf.pdf"), 10, async c =>
        {
            await c.AbrirAsync();
            await c.EsperarAsync(() => c.Leitor.Estado == EstadoDoLeitor.Erro, "o arquivo invalido nao virou erro");
            Assert.Equal(EstadoDeErroDoLeitor.PdfInvalido, c.Leitor.ApresentacaoDoErro!.Estado);
            Assert.Equal("Livro de teste", c.Leitor.Titulo);
        });
    }

    [FatoDoViewer]
    public void Queda_do_viewer_abre_o_erro_e_Reabrir_volta_na_pagina_gravada()
    {
        var original = _amb.Livros.First(l => _amb.PaginasEsperadas[l] >= 30);
        Executar(Path.Combine(_amb.PastaDasCopias, Path.GetFileName(original)), _amb.PaginasEsperadas[original], async c =>
        {
            await c.AbrirAsync();
            Assert.Equal(EstadoDoLeitor.Lendo, c.Leitor.Estado);
            await c.EsperarAsync(() => c.Host.Controle is { } w && w.CoreWebView2 is not null, "WebView2 nao iniciou");
            await c.Leitor.IrParaPaginaAsync(7);
            await c.EsperarAsync(() => c.Leitor.PaginaAtual == 7, "o viewer nao chegou a p. 7");

            // O renderer morre no meio da chamada: ela nunca responde, entao nao se espera por ela.
            _ = c.Host.Controle!.CoreWebView2.CallDevToolsProtocolMethodAsync("Page.crash", "{}").ContinueWith(
                static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

            await c.EsperarAsync(() => c.Leitor.Estado == EstadoDoLeitor.Erro, "a queda do renderer nao abriu o erro");
            await c.EsperarAsync(() => c.Leitor.ApresentacaoDoErro?.PaginaParaReabrir == 7, "o Reabrir nao ficou na p. 7 (T-2)");
            Assert.Equal(EstadoDeErroDoLeitor.ViewerCaiu, c.Leitor.ApresentacaoDoErro!.Estado);

            await c.Leitor.TentarDeNovoCommand.ExecuteAsync(null);
            await c.EsperarAsync(() => c.Leitor.Estado == EstadoDoLeitor.Lendo, "Reabrir nao voltou a ler");
            await c.EsperarAsync(() => c.Leitor.PaginaAtual == 7, "o Reabrir nao voltou na p. 7");
        });
    }

    [FatoDoViewer]
    public void Desfazer_a_exclusao_de_um_marcador_de_ponta_a_ponta_com_o_SQLite_real()
    {
        var original = _amb.Livros.First(l => _amb.PaginasEsperadas[l] >= 30);
        Executar(Path.Combine(_amb.PastaDasCopias, Path.GetFileName(original)), _amb.PaginasEsperadas[original], async c =>
        {
            await c.AbrirAsync();
            await c.EsperarAsync(() => c.Leitor.Estado == EstadoDoLeitor.Lendo, "nao abriu");
            await c.Leitor.IrParaPaginaAsync(5);
            await c.EsperarAsync(() => c.Leitor.PaginaAtual == 5, "nao chegou a p. 5");
            await c.Leitor.AlternarMarcadorCommand.ExecuteAsync(null);
            Assert.Equal(1, await c.LinhasAsync("bookmark"));
            var id = c.Leitor.Marcadores.Single().Id;

            await c.Leitor.ExcluirMarcadorCommand.ExecuteAsync(c.Leitor.Marcadores.Single());
            Assert.Equal(0, await c.LinhasAsync("bookmark")); // a exclusao e gravada na hora

            await c.Leitor.DesfazerExclusaoCommand.ExecuteAsync(c.Leitor.Marcadores.Single(m => m.ExclusaoRecente));
            Assert.Equal(1, await c.LinhasAsync("bookmark"));
            var volta = c.Leitor.Marcadores.Single();
            Assert.Equal(id, volta.Id);
            Assert.Equal(5, volta.Pagina);
            Assert.True(c.Leitor.PaginaAtualMarcada);
        });
    }

    [FatoDoViewer]
    public void Ctrl_O_com_o_foco_no_viewer_so_chega_ao_app_pela_lista_de_atalhos_e_abre_o_seletor_sem_sair_do_livro_se_cancelar()
    {
        var original = _amb.Livros.First(l => _amb.PaginasEsperadas[l] >= 30);
        Executar(Path.Combine(_amb.PastaDasCopias, Path.GetFileName(original)), _amb.PaginasEsperadas[original], async c =>
        {
            var chegouAoWpf = 0;
            c.Janela.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.O && (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
                {
                    chegouAoWpf++;
                }
            };
            var atalhos = new List<string>();
            await c.AbrirAsync();
            c.Leitor.AtalhoPressionado += (_, a) => atalhos.Add(a);
            await c.EsperarAsync(() => c.Host.Controle is { } w && w.CoreWebView2 is not null, "WebView2 nao iniciou");

            await c.TeclaNoViewerAsync("o", "KeyO", 79, 2);
            await Task.Delay(800);

            // Verificado no E3-5: sem "Ctrl+O" na lista de atalhos a tecla nao chegava nem ao WPF nem ao host (wpf=0, atalhos vazio).
            await c.EsperarAsync(() => c.Seletor.Chamadas == 1, "o Ctrl+O do viewer nao abriu o seletor (falso)");
            Assert.Equal(0, chegouAoWpf);                        // continua nao passando pelo WPF: e o protocolo que o entrega
            Assert.Empty(atalhos);                               // o ViewModel consome o Ctrl+O; a tela nao o recebe de volta
            Assert.Equal(EstadoDoLeitor.Lendo, c.Leitor.Estado); // cancelou (Escolha nula): o Leitor continua aberto
        });
    }
}
