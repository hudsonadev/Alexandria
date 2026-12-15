using System.Windows;
using System.Windows.Controls;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Configuracao;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Estante.Dialogos;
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
using static Alexandria.Desktop.Tests.Leitor.AjudaDeUi;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E3-5 pela janela COMPLETA (DI real, MainWindow real, camada de dialogos real, SQLite real numa raiz temporaria): o livro cujo PDF sumiu abre a
/// tela de erro certa com o titulo, Remover… abre o dialogo SEM PDF, confirmar volta a Estante com o aviso certo e o livro some do banco. A Lixeira
/// e um falso (nunca a do Windows) e o seletor tambem; o livro nem tem arquivo, e livros/ do repositorio nunca e tocado.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class RemoverPeloLeitorPelaJanelaTests
{
    private sealed class LixeiraDeTeste : ILixeira
    {
        public List<string> Enviados { get; } = [];

        public Resultado EnviarParaLixeira(string caminhoAbsoluto)
        {
            Enviados.Add(caminhoAbsoluto);
            return Resultado.Ok();
        }
    }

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
    public void Arquivo_ausente_Remover_abre_o_dialogo_sem_PDF_confirma_volta_a_Estante_com_o_aviso_certo_e_o_livro_some()
    {
        var raiz = new RaizTemporaria();
        var pastas = new PastasDoAplicativo(raiz.Caminho);
        pastas.GarantirCriadas();
        var id = LivroId.Novo(DateTimeOffset.UtcNow.AddMinutes(-5));
        var fabrica = new FabricaDeConexaoSqlite(pastas.ArquivoDoBanco);
        new MigradorDeBanco(fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();
        var livro = new Livro(
            id, "Livro de teste", "Autora", null, null, null, FonteDosMetadados.Pdf, "livros/" + id + "/livro-de-teste.pdf", "livro-de-teste.pdf", 1234,
            new HashSha256(new string('c', 64)), 10, SituacaoTexto.Ok, 1, DateTimeOffset.UtcNow.AddMinutes(-5), null); // sem arquivo no disco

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
            var lixeira = new LixeiraDeTeste();
            var colecao = new ServiceCollection();
            RegistroDeServicos.Registrar(colecao, contexto);
            colecao.AddSingleton<ILixeira>(lixeira);                                        // o ultimo registro vence: nunca a Lixeira do Windows
            colecao.AddSingleton<ISeletorDeArquivos>(new Estante.SeletorFalso());          // nunca o OpenFileDialog
            await using var provedor = colecao.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

            var janela = provedor.GetRequiredService<MainWindow>();
            var estante = provedor.GetRequiredService<EstanteViewModel>();
            var leitor = provedor.GetRequiredService<LeitorViewModel>();
            var ligacao = provedor.GetRequiredService<LigacaoEstanteLeitor>();
            var shell = provedor.GetRequiredService<ShellDaJanela>();
            janela.Left = -20000;
            janela.Top = 0;
            janela.ShowInTaskbar = false;
            JanelasDeTeste.Mostrar(janela);
            try
            {
                var alternar = provedor.GetRequiredService<IAlternarMarcador>();
                Assert.True((await alternar.ExecutarAsync(id, new NumeroPagina(2), CancellationToken.None)).Sucesso);
                Assert.True((await alternar.ExecutarAsync(id, new NumeroPagina(3), CancellationToken.None)).Sucesso);
                await estante.CarregarAsync();
                Assert.Equal(1, estante.Livros.Count(l => l.EhLivro));

                // 1) Abrir: a tela de erro certa, com o titulo e o autor do livro na barra e sem caminho.
                estante.Livros.First(l => l.EhLivro).AbrirCommand.Execute(null);
                await ligacao.UltimaAbertura;
                AjudaDeUi.Bombear(janela.Dispatcher);
                Assert.Equal(EstadoDoLeitor.Erro, leitor.Estado);
                Assert.Equal(Visibility.Visible, janela.LeitorView.Visibility);
                Assert.Equal("O PDF deste livro não está mais na pasta", janela.LeitorView.TituloDoBlocoDeErro.Text);
                Assert.Equal("Livro de teste", leitor.Titulo);
                Assert.Contains("“livro-de-teste.pdf”", janela.LeitorView.ParagrafosDoBlocoDeErro.Children.OfType<TextBlock>().First().Text);
                Assert.DoesNotContain(@":\", string.Concat(janela.LeitorView.ParagrafosDoBlocoDeErro.Children.OfType<TextBlock>().Select(t => t.Text)));

                // 2) Remover…: o dialogo da camada, sem os radios, com a frase da perda e a linha do PDF ausente.
                var remover = janela.LeitorView.BotoesDoErro.Single(b => b.Content is "Remover…");
                remover.Focus();
                Clicar(remover);
                await EsperarAsync(() => estante.Dialogos.Atual is RemocaoViewModel, "o dialogo de remocao nao abriu sobre o Leitor");
                AjudaDeUi.Bombear(janela.Dispatcher);
                Assert.True(janela.Dialogos.Veu.IsVisible);
                Assert.Equal(Visibility.Collapsed, janela.EstanteView.Visibility);
                var textos = Descendentes<TextBlock>(janela.Dialogos).Where(t => t.IsVisible).Select(t => t.Text).ToList();
                Assert.Contains("Remover “Livro de teste”?", textos);
                Assert.Contains("Os 2 marcadores deste livro são apagados de vez.", textos);
                Assert.Contains("O PDF já não estava na pasta da biblioteca.", textos);
                Assert.DoesNotContain(Descendentes<RadioButton>(janela.Dialogos), r => r.IsVisible);

                // 3) Confirmar: volta a Estante, com o aviso certo (sem a frase do PDF), e o livro some.
                Clicar(Descendentes<Button>(janela.Dialogos).Single(b => b.Content is "Remover"));
                await EsperarAsync(() => shell.Tela == TelaDaJanela.Estante, "a remocao nao voltou para a Estante");
                await shell.RecargaDaEstante;
                AjudaDeUi.Bombear(janela.Dispatcher);

                Assert.Equal(Visibility.Visible, janela.EstanteView.Visibility);
                Assert.Equal(Visibility.Collapsed, janela.LeitorView.Visibility);
                Assert.False(janela.Dialogos.Veu.IsVisible);
                Assert.DoesNotContain(estante.Livros, l => l.EhLivro);
                var aviso = estante.Avisos.Ativos.Single();
                Assert.Equal("“Livro de teste” saiu da biblioteca", aviso.Titulo);
                Assert.Equal("2 marcadores apagados.", aviso.Detalhe);
                Assert.Equal(IconeDoAviso.Lixeira, aviso.Icone);
                Assert.Empty(lixeira.Enviados); // nao havia PDF: nada foi para a Lixeira (e nunca a do Windows)

                await using var conexao = fabrica.Abrir();
                foreach (var tabela in new[] { "book", "bookmark" })
                {
                    await using var cmd = conexao.CreateCommand();
                    cmd.CommandText = $"SELECT COUNT(*) FROM {tabela}";
                    Assert.Equal(0, Convert.ToInt32(await cmd.ExecuteScalarAsync()));
                }
            }
            finally
            {
                await leitor.EncerrarAsync();
                janela.Close();
            }
        });

        LimparRaiz(raiz);
    }
}
