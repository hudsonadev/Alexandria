using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Leitor;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E3-2 de ponta a ponta no que existe antes da tela: LeitorViewModel REAL + casos de uso REAIS + SQLite REAL (raiz temporaria) +
/// viewer REAL (WebView2/PDF.js) sobre COPIAS dos livros da amostra. Categoria Viewer.
/// Criterio 3 (ARCHITECTURE 8.5), em duas versoes: um processo (abrir, ir a p. 112, voltar, reabrir) e "dois processos"
/// parcial (a posicao e gravada por um processo que sai; outro processo abre e restaura). A versao com o APP INTEIRO nos dois lados
/// precisa da janela principal (parte 2 do E3-2).
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class LeitorIntegracaoTests : IClassFixture<AmbienteDoViewer>
{
    private const int PaginaAlvo = 112;
    private const double ZoomAlvo = 1.5;

    private readonly AmbienteDoViewer _amb;

    public LeitorIntegracaoTests(AmbienteDoViewer ambiente) => _amb = ambiente;

    /// <summary>Banco real migrado numa raiz temporaria, com os livros da amostra (copias) cadastrados.</summary>
    private sealed class Biblioteca
    {
        public required string ArquivoDoBanco { get; init; }

        public required FabricaDeConexaoSqlite Fabrica { get; init; }

        public required Livro Livro { get; init; }

        public ConsultasDeLivros Consultas => new(Fabrica);

        public ConsultasDePosicoes Posicoes => new(Fabrica);

        public ConsultasDeMarcadores Marcadores => new(Fabrica);

        public FabricaDeUnidadeDeTrabalho Escrita => new(Fabrica);
    }

    private async Task<Biblioteca> PrepararBibliotecaAsync(string nomeDoBanco)
    {
        var arquivo = Path.Combine(_amb.Raiz, nomeDoBanco);
        var fabrica = new FabricaDeConexaoSqlite(arquivo);
        new MigradorDeBanco(fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();

        // Um livro com paginas de sobra para a p. 112; os outros dois entram so para a Estante ter com o que comparar.
        var candidatos = _amb.Livros.Where(l => _amb.PaginasEsperadas[l] >= PaginaAlvo + 8).Take(3).ToList();
        Assert.True(candidatos.Count >= 3, "A amostra deveria ter 3 livros com mais de 120 paginas.");
        Livro? alvo = null;
        var agora = DateTimeOffset.UtcNow.AddMinutes(-10);
        foreach (var relativo in candidatos)
        {
            var nome = Path.GetFileName(relativo);
            var id = LivroId.Novo(agora);
            var livro = new Livro(
                id, Path.GetFileNameWithoutExtension(nome), null, null, null, null, FonteDosMetadados.NomeDoArquivo, relativo, nome,
                new FileInfo(Path.Combine(_amb.PastaDasCopias, nome)).Length, new HashSha256(_amb.HashDosOriginais[nome].ToLowerInvariant()),
                _amb.PaginasEsperadas[relativo], SituacaoTexto.Ok, 1, agora, null);
            await using var trabalho = await new FabricaDeUnidadeDeTrabalho(fabrica).CriarAsync(CancellationToken.None);
            await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
            alvo ??= livro;
            agora = agora.AddSeconds(1);
        }

        return new Biblioteca { ArquivoDoBanco = arquivo, Fabrica = fabrica, Livro = alvo! };
    }

    private LeitorViewModel NovoLeitor(Biblioteca biblioteca, ShellFalso shell) =>
        new(
            new AbrirLivroParaLeitura(biblioteca.Consultas, biblioteca.Posicoes, biblioteca.Marcadores, _amb.Armazenamento, NullLogger<AbrirLivroParaLeitura>.Instance),
            new SalvarPosicao(biblioteca.Escrita, TimeProvider.System, NullLogger<SalvarPosicao>.Instance),
            new AlternarMarcador(biblioteca.Escrita, TimeProvider.System, NullLogger<AlternarMarcador>.Instance),
            new ExcluirMarcador(biblioteca.Escrita, NullLogger<ExcluirMarcador>.Instance),
            new JanelaDeTeste(_amb),
            shell,
            TimeProvider.System,
            NullLoggerFactory.Instance);

    private sealed class JanelaDeTeste(AmbienteDoViewer ambiente) : IJanelaDoLeitor
    {
        public Task<Resultado<IViewerDoLeitor>> ObterViewerAsync(CancellationToken ct) =>
            Task.FromResult(Resultado<IViewerDoLeitor>.Ok(ambiente.Controlador));
    }

    private async Task<(int Pagina, double Fracao, double? Zoom)> PosicaoDoViewerAsync()
    {
        var p = await _amb.JsAsync("window.__alexDiag.posicao()");
        var zoom = p.GetProperty("zoom");
        return (
            p.GetProperty("pagina").GetInt32(),
            p.GetProperty("fracao").GetDouble(),
            zoom.TryGetProperty("valor", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null);
    }

    /// <summary>Espera a posicao do viewer parar de mudar (duas leituras iguais com 200 ms de intervalo).</summary>
    private async Task<(int Pagina, double Fracao, double? Zoom)> PosicaoEstavelAsync()
    {
        var anterior = await PosicaoDoViewerAsync();
        for (var i = 0; i < 40; i++)
        {
            await Task.Delay(200);
            var atual = await PosicaoDoViewerAsync();
            if (atual == anterior)
            {
                return atual;
            }

            anterior = atual;
        }

        throw new TimeoutException("A posicao do viewer nao estabilizou em 8 s.");
    }

    private async Task LerAteAPaginaAlvoAsync(LeitorViewModel vm)
    {
        Assert.True((await _amb.EsperarDiagnosticoAsync(EventoDeDiagnostico.PrimeiroTexto, TimeSpan.FromSeconds(30))) is not null, "O livro nao mostrou o primeiro texto.");
        await _amb.Executar(() => vm.IrParaPaginaAsync(PaginaAlvo));
        await _amb.Executar(() => vm.DefinirZoomAsync(ZoomDoViewer.ComFator(ZoomAlvo)));
        Assert.True(await _amb.EsperarAsync(
            async () => await _amb.NaUi(() => vm.PaginaAtual == PaginaAlvo && Math.Abs((vm.ZoomAtual.Valor ?? 0) - ZoomAlvo) < 0.01),
            TimeSpan.FromSeconds(15)), "O leitor nao registrou a p. 112 com zoom 150%.");
    }

    [FatoDoViewer]
    public async Task Criterio_3_um_processo_abre_vai_a_p112_volta_reabre_na_mesma_pagina_fracao_e_zoom_e_o_Continuar_aponta_para_o_livro()
    {
        var biblioteca = await PrepararBibliotecaAsync("alexandria-um-processo.db");
        var shell = new ShellFalso(new Registro());
        var vm = NovoLeitor(biblioteca, shell);
        var id = biblioteca.Livro.Id;
        _amb.LimparFilas();

        // 1. Abre, vai a p. 112 com zoom 150% e volta (o Voltar grava o que esta pendente e fecha o documento).
        await _amb.Executar(() => vm.AbrirAsync(id));
        Assert.Equal(EstadoDoLeitor.Lendo, vm.Estado);
        Assert.Equal(_amb.PaginasEsperadas[biblioteca.Livro.ArquivoRelativo], vm.TotalPaginas);
        await LerAteAPaginaAlvoAsync(vm);
        var visto = await PosicaoEstavelAsync();
        await _amb.Executar(() => vm.VoltarAsync());

        Assert.Equal(1, shell.Estantes);
        Assert.Equal(EstadoDoViewer.Pronto, _amb.Controlador.Estado);
        var salva = await biblioteca.Posicoes.ObterAsync(id, CancellationToken.None);
        Assert.NotNull(salva);
        Assert.Equal(PaginaAlvo, salva.Pagina.Valor);
        Assert.Equal(ZoomAlvo, salva.Zoom.Fator!.Value, precision: 2);
        Assert.InRange(Math.Abs(salva.FracaoDaPagina - visto.Fracao), 0, 0.02); // a ultima posicaoMudou pode ter chegado um pouco antes da estabilizacao

        // 2. A Estante, ao voltar, mostra este livro no Continuar, na pagina certa.
        var estante = (await new ConsultarEstante(biblioteca.Consultas, NullLogger<ConsultarEstante>.Instance).ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor;
        Assert.Equal(id, estante.Continuar!.Id);
        Assert.Equal(PaginaAlvo, estante.Continuar.PaginaAtual);
        Assert.NotNull(estante.Continuar.UltimaLeituraEm);

        // 3. Reabre: o viewer confirma a posicao restaurada, igual a gravada (3.4 regra 5: pagina e zoom iguais, fracao <= 1e-6).
        var restauradas = new List<PosicaoRestaurada>();
        void Captura(PosicaoRestaurada p) => restauradas.Add(p);
        _amb.Controlador.AoRestaurarPosicao += Captura;
        try
        {
            _amb.LimparFilas();
            await _amb.Executar(() => vm.AbrirAsync(id));
            Assert.Equal(EstadoDoLeitor.Lendo, vm.Estado);
            Assert.True(await _amb.EsperarAsync(() => Task.FromResult(restauradas.Count > 0), TimeSpan.FromSeconds(15)), "O viewer nao confirmou a posicao restaurada.");
        }
        finally
        {
            _amb.Controlador.AoRestaurarPosicao -= Captura;
        }

        var restaurada = restauradas[0];
        Assert.Equal(salva.Pagina.Valor, restaurada.Pagina);
        Assert.InRange(Math.Abs(restaurada.Fracao - salva.FracaoDaPagina), 0, 1e-6);
        Assert.Equal(ModoDeZoomDoViewer.Fator, restaurada.Zoom.Modo);
        Assert.Equal(salva.Zoom.Fator!.Value, restaurada.Zoom.Valor!.Value, precision: 6);
        var depois = await PosicaoEstavelAsync();
        Assert.Equal(salva.Pagina.Valor, depois.Pagina);

        // 4. Encerrar (o fechamento da janela) fecha o documento no viewer com destroy.
        await _amb.Executar(() => vm.EncerrarAsync());
        Assert.Equal(EstadoDoViewer.Pronto, _amb.Controlador.Estado);
        var fechamento = (await _amb.EsperarDiagnosticoAsync(EventoDeDiagnostico.Fechamento, TimeSpan.FromSeconds(10)))?.Diag;
        Assert.True(fechamento?.TarefaDestruida, "O loadingTask nao foi destruido ao encerrar o leitor.");
        _amb.VerificarOriginaisIntactos();
    }

    [FatoDoViewer]
    public async Task Criterio_3_dois_processos_um_processo_grava_a_posicao_e_sai_e_o_outro_abre_exatamente_ali()
    {
        var biblioteca = await PrepararBibliotecaAsync("alexandria-dois-processos.db");
        var id = biblioteca.Livro.Id;
        const double fracao = 0.375;

        // Processo 1: outro executavel (Sonda), mesmos casos de uso do app, grava e SAI antes de o 2o abrir.
        var saida = await ExecutarSondaAsync(
            "--gravar-posicao", biblioteca.ArquivoDoBanco, id.Valor.ToString("D"), PaginaAlvo.ToString(CultureInfo.InvariantCulture),
            fracao.ToString(CultureInfo.InvariantCulture), ZoomAlvo.ToString(CultureInfo.InvariantCulture));
        Assert.Equal("GRAVOU", saida);

        // Processo 2 (este): um LeitorViewModel NOVO, sem nada em memoria, lista o livro e abre na mesma pagina, fracao e zoom.
        var estante = (await new ConsultarEstante(biblioteca.Consultas, NullLogger<ConsultarEstante>.Instance).ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor;
        Assert.Equal(id, estante.Continuar!.Id);
        Assert.Equal(PaginaAlvo, estante.Continuar.PaginaAtual);

        var restauradas = new List<PosicaoRestaurada>();
        void Captura(PosicaoRestaurada p) => restauradas.Add(p);
        _amb.Controlador.AoRestaurarPosicao += Captura;
        var shell = new ShellFalso(new Registro());
        var vm = NovoLeitor(biblioteca, shell);
        try
        {
            _amb.LimparFilas();
            await _amb.Executar(() => vm.AbrirAsync(id));
            Assert.Equal(EstadoDoLeitor.Lendo, vm.Estado);
            Assert.True(await _amb.EsperarAsync(() => Task.FromResult(restauradas.Count > 0), TimeSpan.FromSeconds(15)), "O viewer nao confirmou a posicao restaurada.");
        }
        finally
        {
            _amb.Controlador.AoRestaurarPosicao -= Captura;
        }

        var restaurada = restauradas[0];
        Assert.Equal(PaginaAlvo, restaurada.Pagina);
        // A fracao 0,375 foi escolhida a mao (nao veio do viewer): o viewer a arredonda ao pixel da pagina (~1/1263 a 150%).
        // A igualdade de 1e-6 vale para valores que o proprio viewer reportou (teste de um processo, acima).
        Assert.InRange(Math.Abs(restaurada.Fracao - fracao), 0, 0.001);
        Assert.Equal(ZoomAlvo, restaurada.Zoom.Valor!.Value, precision: 6);

        await _amb.Executar(() => vm.EncerrarAsync());
        _amb.VerificarOriginaisIntactos();
    }

    /// <summary>
    /// E3-3 de ponta a ponta: marcar paginas (botao e Ctrl+D REAL no viewer), usar a regua e o painel, voltar, FECHAR, reabrir com um
    /// ViewModel novo e confirmar os marcadores no painel, na regua, no viewer (pagina restaurada) e no SQLite. Categoria Viewer.
    /// </summary>
    [FatoDoViewer]
    public async Task Marcadores_marca_paginas_pelo_botao_e_pelo_Ctrl_D_usa_regua_e_painel_fecha_reabre_e_confirma_no_banco()
    {
        var biblioteca = await PrepararBibliotecaAsync("alexandria-marcadores.db");
        var id = biblioteca.Livro.Id;
        var shell = new ShellFalso(new Registro());
        var vm = NovoLeitor(biblioteca, shell);
        _amb.LimparFilas();

        async Task IrParaAsync(LeitorViewModel leitor, int pagina)
        {
            await _amb.Executar(() => leitor.IrParaPaginaAsync(pagina));
            Assert.True(await _amb.EsperarAsync(async () => await _amb.NaUi(() => leitor.PaginaAtual == pagina), TimeSpan.FromSeconds(15)), $"O leitor nao chegou a p. {pagina}.");
        }

        Task TeclaCtrlD() => _amb.Executar(async () =>
        {
            foreach (var tipo in new[] { "rawKeyDown", "keyUp" })
            {
                var parametros = JsonSerializer.Serialize(new { type = tipo, modifiers = 2, key = "d", code = "KeyD", windowsVirtualKeyCode = 68 });
                await _amb.Ponte.Core!.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent", parametros);
            }
        });

        // 1. Abre sem marcadores e marca: p. 40 pelo comando (o botao), p. 112 pelo Ctrl+D que o viewer captura, p. 118 pelo comando.
        await _amb.Executar(() => vm.AbrirAsync(id));
        Assert.Equal(EstadoDoLeitor.Lendo, vm.Estado);
        Assert.True((await _amb.EsperarDiagnosticoAsync(EventoDeDiagnostico.PrimeiroTexto, TimeSpan.FromSeconds(30))) is not null, "O livro nao mostrou o primeiro texto.");
        Assert.Empty(vm.Marcadores);

        await IrParaAsync(vm, 40);
        await _amb.Executar(() => vm.AlternarMarcadorAsync());
        await IrParaAsync(vm, 112);
        await TeclaCtrlD();
        Assert.True(await _amb.EsperarAsync(async () => await _amb.NaUi(() => vm.ContagemDeMarcadores == 2), TimeSpan.FromSeconds(10)), "O Ctrl+D do viewer nao marcou a p. 112.");
        await IrParaAsync(vm, 118);
        await _amb.Executar(() => vm.AlternarMarcadorAsync());

        Assert.Equal([40, 112, 118], vm.Marcadores.Select(m => m.Pagina));
        Assert.True(vm.PaginaAtualMarcada);
        Assert.Equal("Marcadores 3 · Destaques 0 · Notas 0", vm.ResumoDasContagens);
        Assert.Equal([40, 112, 118], (await biblioteca.Marcadores.ListarAsync(id, CancellationToken.None)).Select(m => m.Pagina.Valor));

        // 2. A regua: o clique na posicao da p. 40 leva o viewer la; o painel exclui o marcador da p. 40.
        var posicaoDe40 = vm.Regua.PosicaoDaPagina(40);
        Assert.Equal(40, vm.Regua.PaginaNaPosicao(posicaoDe40));
        await _amb.Executar(() => vm.IrParaPosicaoDaReguaAsync(posicaoDe40));
        Assert.True(await _amb.EsperarAsync(async () => await _amb.NaUi(() => vm.PaginaAtual == 40 && vm.PaginaAtualMarcada), TimeSpan.FromSeconds(15)), "O clique na regua nao levou a p. 40.");
        await _amb.Executar(() => vm.ExcluirMarcadorAsync(vm.Marcadores.Single(m => m.Pagina == 40)));
        Assert.False(vm.PaginaAtualMarcada);
        await IrParaAsync(vm, 118);
        var textoDaDica = vm.Regua.Marcas.Single(m => m.Pagina == 112).Dica;
        Assert.Equal("p. 112 · Marcador · clique para ir", textoDaDica);

        // 3. Volta para a Estante (fecha o documento) e o viewer fica pronto para outro livro.
        await _amb.Executar(() => vm.VoltarAsync());
        Assert.Equal(1, shell.Estantes);
        Assert.Equal(EstadoDoViewer.Pronto, _amb.Controlador.Estado);
        Assert.Empty(vm.Marcadores);
        Assert.Equal([112, 118], (await biblioteca.Marcadores.ListarAsync(id, CancellationToken.None)).Select(m => m.Pagina.Valor));
        Assert.Equal(ContagensDoLivro.Zero with { Marcadores = 2 }, await biblioteca.Marcadores.ContarAsync(id, CancellationToken.None));

        // 4. "Fecha o app": um LeitorViewModel NOVO e casos de uso novos sobre o mesmo banco. Abre na p. 118 (onde parou) e ja traz tudo.
        var restauradas = new List<PosicaoRestaurada>();
        void Captura(PosicaoRestaurada p) => restauradas.Add(p);
        _amb.Controlador.AoRestaurarPosicao += Captura;
        var reaberto = NovoLeitor(biblioteca, new ShellFalso(new Registro()));
        try
        {
            _amb.LimparFilas();
            await _amb.Executar(() => reaberto.AbrirAsync(id));
            Assert.Equal(EstadoDoLeitor.Lendo, reaberto.Estado);
            Assert.True(await _amb.EsperarAsync(() => Task.FromResult(restauradas.Count > 0), TimeSpan.FromSeconds(15)), "O viewer nao confirmou a posicao restaurada.");
        }
        finally
        {
            _amb.Controlador.AoRestaurarPosicao -= Captura;
        }

        Assert.Equal(118, restauradas[0].Pagina);
        Assert.Equal([112, 118], reaberto.Marcadores.Select(m => m.Pagina));
        Assert.Equal(2, reaberto.ContagemDeMarcadores);
        Assert.Equal([112, 118], reaberto.Regua.Marcas.Select(m => m.Pagina));
        Assert.True(reaberto.PaginaAtualMarcada);
        Assert.True(reaberto.Marcadores.Single(m => m.EhPaginaAtual).Pagina == 118);

        // 5. Ctrl+D na pagina marcada desmarca; o banco confirma e um clique no item do painel leva o viewer a p. 112.
        Assert.True(await _amb.EsperarAsync(async () => await _amb.NaUi(() => reaberto.PaginaAtual == 118), TimeSpan.FromSeconds(15)));
        await TeclaCtrlD();
        Assert.True(await _amb.EsperarAsync(async () => await _amb.NaUi(() => reaberto.ContagemDeMarcadores == 1), TimeSpan.FromSeconds(10)), "O Ctrl+D nao desmarcou a p. 118.");
        Assert.False(reaberto.PaginaAtualMarcada);
        await _amb.Executar(() => reaberto.IrParaMarcadorAsync(reaberto.Marcadores.Single()));
        Assert.True(await _amb.EsperarAsync(async () => await _amb.NaUi(() => reaberto.PaginaAtual == 112 && reaberto.PaginaAtualMarcada), TimeSpan.FromSeconds(15)));
        Assert.Equal([112], (await biblioteca.Marcadores.ListarAsync(id, CancellationToken.None)).Select(m => m.Pagina.Valor));

        await _amb.Executar(() => reaberto.EncerrarAsync());
        Assert.Equal(EstadoDoViewer.Pronto, _amb.Controlador.Estado);
        _amb.VerificarOriginaisIntactos();
    }

    private static async Task<string> ExecutarSondaAsync(params string[] argumentos)
    {
        var info = new ProcessStartInfo(LocalizarSonda())
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in argumentos)
        {
            info.ArgumentList.Add(a);
        }

        using var processo = Process.Start(info) ?? throw new InvalidOperationException("A sonda nao iniciou.");
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            var saida = await processo.StandardOutput.ReadToEndAsync(limite.Token);
            await processo.WaitForExitAsync(limite.Token);
            Assert.True(processo.ExitCode == 0, $"A sonda terminou com codigo {processo.ExitCode}: {saida} {await processo.StandardError.ReadToEndAsync(limite.Token)}");
            Assert.True(processo.HasExited);
            return saida.Trim();
        }
        catch (OperationCanceledException)
        {
            processo.Kill(entireProcessTree: true);
            throw;
        }
    }

    private static string LocalizarSonda()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var bin = Path.Combine(dir.FullName, "tests", "Alexandria.Sonda", "bin");
            if (Directory.Exists(bin))
            {
                var achado = Directory.EnumerateFiles(bin, "Alexandria.Sonda.exe", SearchOption.AllDirectories)
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if (achado is not null)
                {
                    return achado;
                }
            }
        }

        throw new FileNotFoundException("Alexandria.Sonda.exe nao encontrado: compile a solucao antes (dotnet build).");
    }
}
