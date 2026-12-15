using System.Windows;
using System.Windows.Input;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer;
using Alexandria.Domain;
using static Alexandria.Desktop.Tests.Leitor.AjudaDeUi;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>
/// E3-5, Ctrl+O no Leitor (LEITOR-ERROS 13.1) pela tela: o KeyBinding chega ao comando do ViewModel e o seletor e SEMPRE um falso
/// (ISeletorDeArquivos), nunca o OpenFileDialog. A segunda parte usa a janela completa (Estante real, Leitor, camada de dialogos).
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class CtrlODoLeitorUiTests
{
    private static void Sta(Func<Task> teste) => LeitorViewUiTests.Sta(teste);

    private static void CtrlO(TelaDoLeitor t) => t.Vista.AbrirSeletorPeloTecladoCommand.Execute(null);

    [Fact]
    public void O_Ctrl_O_esta_ligado_ao_comando_do_Leitor_e_cancelar_o_seletor_nao_muda_nada_nem_o_foco()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768, 5);
            await t.AbrirLivroAsync(12);
            Assert.Contains(t.Vista.InputBindings.OfType<KeyBinding>(), k =>
                k.Key == Key.O && k.Modifiers == ModifierKeys.Control && ReferenceEquals(k.Command, t.Vista.AbrirSeletorPeloTecladoCommand));

            t.Vista.CampoDaPaginaDoLeitor.Focus();
            var foco = Keyboard.FocusedElement;
            var gravacoes = t.Salvar.Chamadas.Count;
            t.Seletor.Escolha = null; // a pessoa cancelou

            CtrlO(t);
            await EsperarAsync(() => t.Seletor.Chamadas == 1, "o Ctrl+O nao abriu o seletor");
            t.Atualizar();

            Assert.Equal(EstadoDoLeitor.Lendo, t.Vm.Estado);
            Assert.Equal(12, t.Vm.PaginaAtual);
            Assert.Equal(0, t.Shell.Estantes);
            Assert.Empty(t.Ponte.Importados);
            Assert.Equal(0, t.Viewer.Fechamentos);
            Assert.Equal(gravacoes, t.Salvar.Chamadas.Count);
            Assert.Same(foco, Keyboard.FocusedElement);
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Escolher_arquivos_grava_a_posicao_fecha_o_documento_volta_a_Estante_e_so_entao_importa()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768);
            await t.AbrirLivroAsync(1);
            t.Viewer.Mudou(37);
            await EsperarAsync(() => t.Vm.PaginaAtual == 37, "p. 37");
            t.Seletor.Escolha = [@"C:\x\a.pdf", @"C:\x\b.pdf"];

            CtrlO(t);
            await EsperarAsync(() => t.Ponte.Importados.Count == 1, "a importacao nao comecou");

            Assert.Equal([@"C:\x\a.pdf", @"C:\x\b.pdf"], t.Ponte.Importados.Single());
            Assert.Equal(37, t.Salvar.Gravada(t.Livro.Id)!.Pagina.Valor);
            Assert.Equal(1, t.Shell.Estantes);
            var linhas = t.Registro.Linhas.ToList();
            int Onde(string prefixo) => linhas.FindIndex(l => l.StartsWith(prefixo, StringComparison.Ordinal));
            Assert.True(Onde("salvar:37") >= 0 && Onde("salvar:37") < Onde("v1:fechar"), "a posicao e gravada antes de fechar o documento");
            Assert.True(Onde("v1:fechar") < Onde("shell:estante"), "o documento fecha antes de mostrar a Estante");
            Assert.True(Onde("shell:estante") < Onde("ponte:importar"), "a importacao comeca so depois de a Estante estar a vista");
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void Com_importacao_em_andamento_o_Ctrl_O_nao_abre_o_seletor_e_sem_aviso()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor(1280, 768);
            await t.AbrirLivroAsync(1);
            t.Ponte.ImportacaoEmAndamento = true;
            t.Seletor.Escolha = [@"C:\x\a.pdf"];

            CtrlO(t);
            await Task.Delay(100);
            t.Atualizar();

            Assert.Equal(0, t.Seletor.Chamadas);
            Assert.Equal(EstadoDoLeitor.Lendo, t.Vm.Estado);
            Assert.Null(t.Vm.AvisoDeMarcador);
            Assert.Empty(t.Ponte.Importados);
            await t.Vm.DisposeAsync();
        });
    }

    [Fact]
    public void O_Ctrl_O_funciona_na_tela_de_erro_sem_posicao_para_gravar_e_na_abertura_em_andamento()
    {
        Sta(async () =>
        {
            using var t = new TelaDoLeitor();
            t.Abrir.Falha = CodigosDeErro.Armazenamento.ArquivoAusente;
            await t.Vm.AbrirAsync(t.Livro.Id);
            t.Atualizar();
            Assert.Equal(EstadoDoLeitor.Erro, t.Vm.Estado);
            t.Seletor.Escolha = [@"C:\x\novo.pdf"];

            CtrlO(t);
            await EsperarAsync(() => t.Ponte.Importados.Count == 1, "Ctrl+O no erro nao importou");

            Assert.Equal(1, t.Shell.Estantes);
            Assert.Equal(0, t.Registro.Contar("salvar:")); // nada a gravar: o livro nem abriu
        });

        Sta(async () =>
        {
            // Esqueleto ("Abrindo na p. N"): o seletor abre; cancelar nao interrompe a abertura; escolher volta (a abertura e cancelada).
            using var t = new TelaDoLeitor();
            var pendente = new TaskCompletionSource<Resultado<AberturaDoDocumento>>();
            t.Viewer.AoAbrir = (_, ct) => pendente.Task.WaitAsync(ct);
            var abrindo = t.Vm.AbrirAsync(t.Livro.Id);
            await EsperarAsync(() => t.Vm.Estado == EstadoDoLeitor.Abrindo, "abrindo");
            t.Seletor.Escolha = null;

            CtrlO(t);
            await EsperarAsync(() => t.Seletor.Chamadas == 1, "o seletor nao abriu no esqueleto");
            Assert.Equal(EstadoDoLeitor.Abrindo, t.Vm.Estado);
            Assert.Equal(0, t.Shell.Estantes);

            t.Seletor.Escolha = [@"C:\x\a.pdf"];
            CtrlO(t);
            await EsperarAsync(() => t.Ponte.Importados.Count == 1, "escolher no esqueleto nao importou");
            Assert.Equal(1, t.Shell.Estantes);
            try
            {
                await abrindo;
            }
            catch (OperationCanceledException)
            {
                // a abertura foi cancelada pelo Voltar: esperado
            }

            await t.Vm.DisposeAsync();
        });
    }

    // ---------- pela janela completa: Estante real, duplicata e dialogo ----------

    private static DuplicataViewModel? DialogoDeDuplicata(JanelaCompleta j) => j.Estante.Dialogos.Atual as DuplicataViewModel;

    private static void DuplicataNoRoteiro(JanelaCompleta j, Action<DecisaoDeDuplicata> aoDecidir) =>
        j.C.Importar.Roteiro = async (_, resolvedor, _, ct) =>
        {
            aoDecidir(await resolvedor!.ResolverAsync(Dados.Livro("Meditações"), @"C:\origem\m.pdf", 1, ct));
            return Resultado<ResumoDoLote>.Ok(Dados.Lote(2));
        };

    [Fact]
    public void Escolher_pelo_Ctrl_O_com_duplicata_mostra_o_dialogo_na_Estante_depois_de_voltar()
    {
        Sta(async () =>
        {
            var j = new JanelaCompleta();
            await j.IniciarAsync();
            await j.AbrirPelaEstanteAsync();
            Assert.Equal(Visibility.Visible, j.Janela.LeitorView.Visibility);
            Assert.Equal(Visibility.Collapsed, j.Janela.EstanteView.Visibility);
            DecisaoDeDuplicata? decisao = null;
            DuplicataNoRoteiro(j, d => decisao = d);
            j.Seletor.Escolha = [@"C:\x\a.pdf", @"C:\x\b.pdf"];

            await j.Leitor.AbrirSeletorDeImportacaoCommand.ExecuteAsync(null);
            await Cenario.AguardarAsync(() => DialogoDeDuplicata(j) is not null, "o dialogo de duplicata nao apareceu na Estante");
            j.Atualizar();

            Assert.Equal(TelaDaJanela.Estante, j.Shell.Tela);
            Assert.Equal(Visibility.Visible, j.Janela.EstanteView.Visibility);
            Assert.Equal(Visibility.Collapsed, j.Janela.LeitorView.Visibility);
            Assert.True(j.Janela.Dialogos.Veu.IsVisible);
            Assert.Null(decisao); // o lote espera a resposta

            DialogoDeDuplicata(j)!.PularCommand.Execute(null);
            await j.Leitor.ImportacaoDoLeitor;
            Assert.Equal(AcaoDeDuplicata.Pular, decisao!.Value.Acao);
            Assert.Single(j.C.Importar.Chamadas);
            await j.EncerrarAsync();
        });
    }

    [Fact]
    public void Duplicata_durante_o_Leitor_espera_sem_dialogo_sobre_ele_e_o_dialogo_aparece_na_Estante_ao_voltar_e_o_Ctrl_O_nao_abre_o_seletor_no_meio()
    {
        Sta(async () =>
        {
            var j = new JanelaCompleta();
            await j.IniciarAsync();
            DecisaoDeDuplicata? decisao = null;
            DuplicataNoRoteiro(j, d => decisao = d);
            await j.AbrirPelaEstanteAsync(); // o Leitor esta a vista

            var importacao = j.Estante.ImportarArquivosAsync([@"C:\x\a.pdf", @"C:\x\b.pdf"]);
            await Task.Delay(150);
            j.Atualizar();
            Assert.Null(DialogoDeDuplicata(j));
            Assert.False(j.Janela.Dialogos.Veu.IsVisible, "nada de dialogo sobre o Leitor");
            Assert.Equal(Visibility.Visible, j.Janela.LeitorView.Visibility);
            Assert.Null(decisao);
            Assert.True(j.Estante.ImportacaoEmAndamento);

            // Ctrl+O com a importacao em andamento: nao abre o seletor, nem a Estante volta.
            j.Seletor.Escolha = [@"C:\x\c.pdf"];
            await j.Leitor.AbrirSeletorDeImportacaoCommand.ExecuteAsync(null);
            Assert.Equal(0, j.Seletor.Chamadas);
            Assert.Equal(TelaDaJanela.Leitor, j.Shell.Tela);

            await j.Leitor.VoltarAsync();
            await Cenario.AguardarAsync(() => DialogoDeDuplicata(j) is not null, "o dialogo de duplicata nao apareceu ao voltar");
            j.Atualizar();
            Assert.Equal(Visibility.Visible, j.Janela.EstanteView.Visibility);
            Assert.True(j.Janela.Dialogos.Veu.IsVisible);

            DialogoDeDuplicata(j)!.PularCommand.Execute(null);
            await importacao;
            Assert.Equal(AcaoDeDuplicata.Pular, decisao!.Value.Acao);
            await j.EncerrarAsync();
        });
    }
}
