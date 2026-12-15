using System.Windows;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Janelas;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Tests.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using static Alexandria.Desktop.Tests.Leitor.AjudaDeUi;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// Fechar o app com uma nota que nao salva (E7-5, A-06) pela MainWindow REAL (fora da tela, sem WebView2): a ultima tentativa, a pergunta (com resposta pronta no lugar da janela modal;
/// a janela em si tem os testes dela) e o encerramento da sessao do Windows, que nunca pergunta. SQLite temporario, nada em %LocalAppData%.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class FecharOAppComNotaUiTests
{
    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    private sealed class Montagem : IDisposable
    {
        private readonly string _pasta = Path.Combine(Path.GetTempPath(), "alexandria-fechar-ui-" + Guid.NewGuid().ToString("N"));

        public Montagem()
        {
            Directory.CreateDirectory(_pasta);
            var fabrica = new FabricaDeConexaoSqlite(Path.Combine(_pasta, "alexandria.db"));
            new MigradorDeBanco(fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();
            var registro = new Registro();
            var salvar = new SalvarEmMemoria(registro);
            Abrir = new AbrirEmMemoria(salvar, new MarcadoresEmMemoria(registro));
            Viewer = new ViewerFalso(registro);
            var escrita = new FabricaDeUnidadeDeTrabalho(fabrica);
            Atualizacao = new AtualizarNotaQueFalha(new AtualizarNota(escrita, TimeProvider.System, NullLogger<AtualizarNota>.Instance));
            var colaboradores = new ColaboradoresDoLeitor
            {
                CriarDestaque = new CriarDestaque(escrita, TimeProvider.System, NullLogger<CriarDestaque>.Instance),
                ListarDestaques = new ListarDestaquesDoLivro(new ConsultasDeLivros(fabrica), new ConsultasDeDestaques(fabrica), NullLogger<ListarDestaquesDoLivro>.Instance),
                ExcluirDestaque = new ExcluirDestaque(escrita, NullLogger<ExcluirDestaque>.Instance),
                CriarNota = new CriarNota(escrita, TimeProvider.System, NullLogger<CriarNota>.Instance),
                AtualizarNota = Atualizacao,
                ExcluirNota = new ExcluirNota(escrita, NullLogger<ExcluirNota>.Instance),
                ListarNotas = new ListarNotasDoLivro(new ConsultasDeLivros(fabrica), new ConsultasDeNotas(fabrica), NullLogger<ListarNotasDoLivro>.Instance),
                Area = Area,
            };
            var cenario = new Alexandria.Desktop.Tests.Estante.Cenario();
            var shell = new ShellDaJanela(cenario.Estante, NullLogger<ShellDaJanela>.Instance);
            Leitor = new LeitorViewModel(Abrir, salvar, new MarcadoresEmMemoria(registro), new MarcadoresEmMemoria(registro), new JanelaFalsa(registro, Viewer), shell, new RelogioManual(), NullLoggerFactory.Instance, colaboradores: colaboradores);
            var janelaReal = new JanelaDoLeitor(new ArmazenamentoFalsoDoLeitor(), new PastasDoAplicativo(Path.Combine(_pasta, "sem-uso")), NullLoggerFactory.Instance);
            var ligacao = new LigacaoEstanteLeitor(cenario.Estante, Leitor, NullLogger<LigacaoEstanteLeitor>.Instance);
            Janela = new MainWindow(new TamanhoDaJanela(1280, 800), cenario.Estante, Leitor, shell, janelaReal, ligacao, NullLogger<MainWindow>.Instance);
            Livro = Abrir.Semear(340, titulo: "Meditações");
            Task.Run(async () =>
            {
                await using var trabalho = await escrita.CriarAsync(CancellationToken.None);
                await trabalho.Livros.AdicionarAsync(Livro, CancellationToken.None);
                await trabalho.ConfirmarAsync(CancellationToken.None);
            }).GetAwaiter().GetResult();
            Janela.Left = -20000;
            Janela.Top = 0;
            Janela.ShowInTaskbar = false;
            JanelasDeTeste.Mostrar(Janela);
        }

        public MainWindow Janela { get; }

        public LeitorViewModel Leitor { get; }

        public ViewerFalso Viewer { get; }

        public AbrirEmMemoria Abrir { get; }

        public AtualizarNotaQueFalha Atualizacao { get; }

        public AreaFalsa Area { get; } = new();

        public Alexandria.Domain.Livro Livro { get; }

        public async Task<NotaDoPainel> AbrirComNotaAsync(bool queFalha)
        {
            await Leitor.AbrirAsync(Livro.Id);
            Viewer.Mudou(5);
            Viewer.Selecionou(new SelecaoDoLeitor(true, [new PaginaSelecionada(5, [new RetanguloNormalizado(0.1, 0.2, 0.5, 0.25)], "trecho")], false));
            await Leitor.AnotarSelecaoCommand.ExecuteAsync(null);
            var nota = Leitor.Notas.Single();
            if (queFalha)
            {
                Atualizacao.Falha = CodigosDeErro.Persistencia.FalhaAoGravar;
            }

            nota.Corpo = "texto que nao posso perder";
            return nota;
        }

        public void Dispose()
        {
            if (Janela.IsVisible)
            {
                Janela.Close();
            }

            SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(_pasta, true);
            }
            catch (IOException)
            {
                // pasta temporaria: o proximo ciclo do sistema limpa
            }
        }
    }

    private static async Task FecharEEsperarAsync(MainWindow janela)
    {
        janela.Close();
        await Task.Delay(200);
        Bombear(janela.Dispatcher);
    }

    [Fact]
    public void Voltar_a_nota_cancela_o_fechamento_a_janela_continua_e_a_nota_volta_para_o_campo()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            var nota = await m.AbrirComNotaAsync(queFalha: true);
            NotaNaoSalvaAoFechar? vista = null;
            m.Janela.PerguntarSobreANotaNaoSalva = p =>
            {
                vista = p;
                return DecisaoDaNotaNaoSalva.VoltarANota;
            };
            PedidoDeNotaNaoSalva? pedido = null;
            m.Leitor.SaidaBloqueadaPelaNota += (_, p) => pedido = p;

            await FecharEEsperarAsync(m.Janela);

            Assert.True(m.Janela.IsVisible);
            Assert.Equal(EstadoDoLeitor.Lendo, m.Leitor.Estado);
            Assert.Equal(5, vista!.Pagina);
            Assert.Equal("Meditações", vista.TituloDoLivro);
            Assert.Equal(new PedidoDeNotaNaoSalva(nota, false), pedido);
            Assert.Equal("texto que nao posso perder", nota.Corpo);

            // Depois de "Voltar a nota" o app pode ser fechado de novo: a pergunta volta.
            var perguntas = 0;
            m.Janela.PerguntarSobreANotaNaoSalva = _ =>
            {
                perguntas++;
                return DecisaoDaNotaNaoSalva.FecharSemANota;
            };
            await FecharEEsperarAsync(m.Janela);
            Assert.Equal(1, perguntas);
            Assert.False(m.Janela.IsVisible);
        });
    }

    [Fact]
    public void Fechar_sem_a_nota_fecha_o_app()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirComNotaAsync(queFalha: true);
            m.Janela.PerguntarSobreANotaNaoSalva = _ => DecisaoDaNotaNaoSalva.FecharSemANota;

            await FecharEEsperarAsync(m.Janela);

            Assert.False(m.Janela.IsVisible);
        });
    }

    [Fact]
    public void Sem_nota_pendente_ou_com_a_nota_gravavel_o_app_fecha_sem_perguntar()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirComNotaAsync(queFalha: false); // grava na ultima tentativa
            m.Janela.PerguntarSobreANotaNaoSalva = _ => throw new InvalidOperationException("nao devia perguntar");

            await FecharEEsperarAsync(m.Janela);

            Assert.False(m.Janela.IsVisible);
        });
    }

    [Fact]
    public void Encerramento_da_sessao_do_Windows_nao_pergunta_nao_cancela_e_nao_trava()
    {
        Sta(async () =>
        {
            using var m = new Montagem();
            await m.AbrirComNotaAsync(queFalha: true);
            m.Janela.PerguntarSobreANotaNaoSalva = _ => throw new InvalidOperationException("no encerramento da sessao nao ha janela");

            m.Janela.AoEncerrarASessao(null, null!);
            await FecharEEsperarAsync(m.Janela); // o Windows fecha as janelas depois do SessionEnding

            Assert.False(m.Janela.IsVisible);
        });
    }
}
