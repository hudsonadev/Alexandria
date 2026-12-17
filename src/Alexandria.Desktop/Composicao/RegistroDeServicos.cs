using System.Windows;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Backup;
using Alexandria.Application.Backup.Guardas;
using Alexandria.Application.Busca;
using Alexandria.Application.Capas;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Configuracao;
using Alexandria.Application.Extracao;
using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Desktop.Backup;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Servicos;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Capas;
using Alexandria.Infrastructure.Configuracao;
using Alexandria.Infrastructure.Extracao;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Composicao;

/// <summary>
/// Raiz de composicao (ARCHITECTURE 1.2): o unico lugar do Desktop que conhece as classes concretas de Infrastructure.
/// O conteiner valida o grafo ao ser montado (ValidateOnBuild), entao uma dependencia faltando falha na partida e no teste.
/// Os objetos ja criados pela sequencia de partida entram como instancias e sao liberados por <see cref="Partida"/>,
/// na ordem inversa da criacao; o conteiner so libera o que ele mesmo cria.
/// </summary>
internal static class RegistroDeServicos
{
    public static ServiceProvider Criar(ContextoDePartida contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);

        var servicos = new ServiceCollection();
        Registrar(servicos, contexto);
        return servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    public static void Registrar(IServiceCollection servicos, ContextoDePartida contexto)
    {
        servicos.AddSingleton(contexto.Instancia);
        servicos.AddSingleton(contexto.Recuperacao ?? Alexandria.Application.Backup.ResultadoDaRecuperacao.NadaAFazer);
        servicos.AddSingleton(contexto.Pastas);
        servicos.AddSingleton(contexto.ArquivoDeConfiguracao);
        servicos.AddSingleton(contexto.Configuracao);
        servicos.AddSingleton(contexto.Aviso);
        servicos.AddSingleton(contexto.VerificadorDeWebView2);
        servicos.AddSingleton(contexto.FabricaDeLoggers);
        servicos.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        servicos.AddSingleton(TimeProvider.System);

        servicos.AddSingleton(sp => new FabricaDeConexaoSqlite(sp.GetRequiredService<PastasDoAplicativo>().ArquivoDoBanco));
        servicos.AddSingleton(sp => new MigradorDeBanco(
            sp.GetRequiredService<FabricaDeConexaoSqlite>(),
            ScriptsEmbutidos.Carregar(),
            sp.GetRequiredService<TimeProvider>(),
            contexto.VersaoDoAplicativo,
            // Copia de seguranca do banco antes de migrar (DATA-MODEL 5.3): em dados\migracoes\, fora do backup.
            new CopiaPreMigracao(
                sp.GetRequiredService<PastasDoAplicativo>().Migracoes,
                sp.GetRequiredService<TimeProvider>(),
                log: sp.GetRequiredService<ILogger<CopiaPreMigracao>>())));

        servicos.AddSingleton<IConsultasDeLivros>(sp => new ConsultasDeLivros(sp.GetRequiredService<FabricaDeConexaoSqlite>()));
        servicos.AddSingleton<IConsultasDePosicoes>(sp => new ConsultasDePosicoes(sp.GetRequiredService<FabricaDeConexaoSqlite>()));
        servicos.AddSingleton<IConsultasDeMarcadores>(sp => new ConsultasDeMarcadores(sp.GetRequiredService<FabricaDeConexaoSqlite>()));
        servicos.AddSingleton<IConsultasDeDestaques>(sp => new ConsultasDeDestaques(sp.GetRequiredService<FabricaDeConexaoSqlite>()));
        servicos.AddSingleton<IConsultasDeNotas>(sp => new ConsultasDeNotas(sp.GetRequiredService<FabricaDeConexaoSqlite>()));
        servicos.AddSingleton<IFabricaDeUnidadeDeTrabalho>(sp => new FabricaDeUnidadeDeTrabalho(sp.GetRequiredService<FabricaDeConexaoSqlite>()));

        servicos.AddSingleton<ILixeira, LixeiraDoWindows>();
        // Uma instancia so: o armazenamento sabe quais copias de staging estao em andamento neste processo.
        servicos.AddSingleton<IArmazenamentoArquivos>(sp => new ArmazenamentoDeArquivos(
            sp.GetRequiredService<PastasDoAplicativo>(), sp.GetRequiredService<ILixeira>()));
        // Um cliente so do extrator para as duas portas (inspecao e extracao de paginas); cada chamada inicia o seu processo.
        servicos.AddSingleton(sp => new ExtratorEmProcessoSeparado(
            new OpcoesDoExtrator(CaminhoDoExtrator.Padrao()) with { PastaDasCapas = ManutencaoDasCapasNaPartida.PastaDosBitmapsEm(sp.GetRequiredService<PastasDoAplicativo>()) }));
        servicos.AddSingleton<IExtratorTexto>(sp => sp.GetRequiredService<ExtratorEmProcessoSeparado>());
        servicos.AddSingleton<IExtratorDePaginas>(sp => sp.GetRequiredService<ExtratorEmProcessoSeparado>());
        // Capa do livro (1.1.0, DEC-055): a imagem vem do comando "capa" do mesmo extrator, vira JPEG com o WPF e fica em cache\covers (fora de dados\ e do backup);
        // a escolha (Primeira, Pagina N, Desenhada) e do banco e passa pela guarda do backup como as outras gravacoes.
        servicos.AddSingleton<IRenderizadorDePagina>(sp => sp.GetRequiredService<ExtratorEmProcessoSeparado>());
        servicos.AddSingleton<IConversorDeCapa, ConversorDeCapaWpf>();
        servicos.AddSingleton<ICacheDeCapas>(sp => new CacheDeCapasEmDisco(
            sp.GetRequiredService<PastasDoAplicativo>().CacheDeCapas, relogio: sp.GetRequiredService<TimeProvider>(), log: sp.GetRequiredService<ILogger<CacheDeCapasEmDisco>>()));
        servicos.AddSingleton<IServicoDeCapas>(sp => new ServicoDeCapas(
            sp.GetRequiredService<IConsultasDeLivros>(),
            sp.GetRequiredService<IConsultasDeReferenciaDosArquivos>(),
            sp.GetRequiredService<IInspetorDeArquivoDoLivro>(),
            sp.GetRequiredService<IArmazenamentoArquivos>(),
            sp.GetRequiredService<ICacheDeCapas>(),
            sp.GetRequiredService<IRenderizadorDePagina>(),
            sp.GetRequiredService<IConversorDeCapa>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<ServicoDeCapas>>()));
        servicos.AddSingleton<IObterCapaDoLivro, ObterCapaDoLivro>();
        Guardar<IDefinirCapaDoLivro, DefinirCapaDoLivro>(servicos, (interno, c) => new DefinirCapaDoLivroGuardado(interno, c));
        servicos.AddSingleton<ManutencaoDasCapasNaPartida>();
        // Miniatura de uma pagina qualquer em Editar informacoes (Pagina 1, Pagina N, a escolha atual): mesmo cache e mesma chave do servico de capas.
        servicos.AddSingleton<IMiniaturasDaEdicao>(sp => new MiniaturasDaEdicao(
            sp.GetRequiredService<IConsultasDeLivros>(),
            sp.GetRequiredService<IInspetorDeArquivoDoLivro>(),
            sp.GetRequiredService<IArmazenamentoArquivos>(),
            sp.GetRequiredService<ICacheDeCapas>(),
            sp.GetRequiredService<IRenderizadorDePagina>(),
            sp.GetRequiredService<IConversorDeCapa>(),
            sp.GetRequiredService<ILogger<MiniaturasDaEdicao>>(),
            ImagensDeCapa.EscalaDoMonitor));
        // Texto e indice (E5-2): normalizador e classificador puros, a extracao com recuperacao de queda, e a reindexacao de um livro ja importado.
        servicos.AddSingleton<INormalizadorDeTexto, NormalizadorDeTexto>();
        servicos.AddSingleton<IClassificadorDeTexto>(sp => new ClassificadorDeTexto(sp.GetRequiredService<INormalizadorDeTexto>()));
        servicos.AddSingleton<IExtrairTextoDoPdf, ExtrairTextoDoPdf>();
        // A reindexacao de um livro passa pela guarda do coordenador (E5-5: escrita estrutural, como a importacao); a fila automatica usa a versao guardada.
        Guardar<IExtrairEIndexarLivro, ExtrairEIndexarLivro>(servicos, (interno, c) => new ExtrairEIndexarLivroGuardado(interno, c));
        servicos.AddSingleton(sp => new RecuperacaoDoIndiceInterrompido(
            sp.GetRequiredService<FabricaDeConexaoSqlite>(), sp.GetRequiredService<ILogger<RecuperacaoDoIndiceInterrompido>>()));
        // As gravacoes que o backup precisa bloquear (E6-5) passam por uma guarda (decorador) que consulta o coordenador.
        // A importacao recebe a extracao de texto de forma explicita: sem ela o livro entraria como "nao indexado" sem ninguem notar.
        servicos.AddSingleton(sp => new ImportarUmLivro(
            sp.GetRequiredService<IArmazenamentoArquivos>(),
            sp.GetRequiredService<IExtratorTexto>(),
            sp.GetRequiredService<IConsultasDeLivros>(),
            sp.GetRequiredService<IFabricaDeUnidadeDeTrabalho>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<ImportarUmLivro>>(),
            sp.GetRequiredService<IExtrairTextoDoPdf>()));
        servicos.AddSingleton<IImportarUmLivro>(sp => new ImportarUmLivroGuardado(sp.GetRequiredService<ImportarUmLivro>(), sp.GetRequiredService<ICoordenadorDeBackup>()));
        Guardar<IEditarMetadados, EditarMetadados>(servicos, (interno, c) => new EditarMetadadosGuardado(interno, c));
        servicos.AddSingleton<IConsultasDeArquivosDosLivros>(sp => new ConsultasDeArquivosDosLivros(sp.GetRequiredService<FabricaDeConexaoSqlite>()));
        // Busca no livro (E5-3): construtor puro de consulta FTS5, leitura do indice em conexao propria e o caso de uso. A tela e do E5-4.
        servicos.AddSingleton<IConstrutorDeConsultaFts, ConstrutorDeConsultaFts>();
        servicos.AddSingleton<IConsultasDoIndice>(sp => new ConsultasDoIndice(sp.GetRequiredService<FabricaDeConexaoSqlite>()));
        servicos.AddSingleton<IBuscarNoLivro, BuscarNoLivro>();
        // Reindexacao automatica por versao e nova tentativa de ExtracaoFalhou (E5-5): a fila so comeca quando o App chama Iniciar() (depois da janela e da
        // recuperacao do indice interrompido, que e da partida); o conteiner a descarta (cancela) ao fechar.
        servicos.AddSingleton<IReindexarBiblioteca>(sp => new ReindexarBiblioteca(
            sp.GetRequiredService<IConsultasDoIndice>(),
            sp.GetRequiredService<IExtrairEIndexarLivro>(),
            sp.GetRequiredService<IExtratorDePaginas>(),
            sp.GetRequiredService<INormalizadorDeTexto>(),
            sp.GetRequiredService<ICoordenadorDeBackup>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<ReindexarBiblioteca>>()));
        servicos.AddSingleton(sp => new ReindexacaoEmSegundoPlano(
            sp.GetRequiredService<IReindexarBiblioteca>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<ReindexacaoEmSegundoPlano>>()));
        servicos.AddSingleton<IVerificadorDePdfs, VerificadorDePdfs>();
        // Arquivo alterado (E7-5): referencia do banco, medida do arquivo, memoria local em avisos\arquivos-alterados.json (fora de dados\, sem migracao),
        // selo barato da Estante (so metadados, sem hash), conferencia ao abrir o livro e dispensa por versao do arquivo.
        servicos.AddSingleton<IConsultasDeReferenciaDosArquivos>(sp => new ConsultasDeReferenciaDosArquivos(sp.GetRequiredService<FabricaDeConexaoSqlite>()));
        servicos.AddSingleton<IInspetorDeArquivoDoLivro>(sp => new InspetorDeArquivoDoLivro(sp.GetRequiredService<IArmazenamentoArquivos>()));
        servicos.AddSingleton<IRegistroDeArquivosConferidos>(sp => new RegistroDeArquivosConferidosEmArquivo(
            sp.GetRequiredService<PastasDoAplicativo>().ArquivoDosArquivosAlterados,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<RegistroDeArquivosConferidosEmArquivo>>()));
        servicos.AddSingleton<IVerificadorDeArquivosAlterados, VerificadorDeArquivosAlterados>();
        servicos.AddSingleton<IConferirArquivoDoLivro, ConferirArquivoDoLivro>();
        // Dispensar grava so em avisos\ (fora de dados\): nao passa pela guarda do backup, como o aviso da restauracao.
        servicos.AddSingleton<IDispensarAvisoDeArquivoAlterado, DispensarAvisoDeArquivoAlterado>();
        servicos.AddSingleton<IListarLivros, ListarLivros>();
        servicos.AddSingleton<IConsultarEstante, ConsultarEstante>();
        // Leitor (E3-2).
        servicos.AddSingleton<IAbrirLivroParaLeitura, AbrirLivroParaLeitura>();
        Guardar<ISalvarPosicao, SalvarPosicao>(servicos, (interno, c) => new SalvarPosicaoGuardado(interno, c));
        // Marcadores (E3-3).
        Guardar<IAlternarMarcador, AlternarMarcador>(servicos, (interno, c) => new AlternarMarcadorGuardado(interno, c));
        Guardar<IExcluirMarcador, ExcluirMarcador>(servicos, (interno, c) => new ExcluirMarcadorGuardado(interno, c));
        servicos.AddSingleton<IListarMarcadores, ListarMarcadores>();
        // Erros do Leitor e desfazer da exclusao (E3-5).
        servicos.AddSingleton<IIdentificarLivro, IdentificarLivro>();
        Guardar<IReinserirMarcador, ReinserirMarcador>(servicos, (interno, c) => new ReinserirMarcadorGuardado(interno, c));
        Guardar<ICriarDestaque, CriarDestaque>(servicos, (interno, c) => new CriarDestaqueGuardado(interno, c));
        servicos.AddSingleton<IListarDestaquesDoLivro, ListarDestaquesDoLivro>();
        Guardar<IExcluirDestaque, ExcluirDestaque>(servicos, (interno, c) => new ExcluirDestaqueGuardado(interno, c));
        // Desfazer da exclusao de destaque (E7-5): a mesma exclusao devolvendo a linha, e a reinsercao dela (as duas sao escrita de conteudo).
        servicos.AddSingleton<IExcluirDestaqueComDesfazer>(sp => new ExcluirDestaqueComDesfazerGuardado(sp.GetRequiredService<ExcluirDestaque>(), sp.GetRequiredService<ICoordenadorDeBackup>()));
        Guardar<IDesfazerExclusaoDeDestaque, DesfazerExclusaoDeDestaque>(servicos, (interno, c) => new DesfazerExclusaoDeDestaqueGuardado(interno, c));
        // Notas (E4-3).
        Guardar<ICriarNota, CriarNota>(servicos, (interno, c) => new CriarNotaGuardado(interno, c));
        Guardar<IAtualizarNota, AtualizarNota>(servicos, (interno, c) => new AtualizarNotaGuardado(interno, c));
        Guardar<IExcluirNota, ExcluirNota>(servicos, (interno, c) => new ExcluirNotaGuardado(interno, c));
        servicos.AddSingleton<IListarNotasDoLivro, ListarNotasDoLivro>();
        servicos.AddSingleton<IPrevisaoRemocao, PrevisaoRemocao>();
        Guardar<IRemoverLivro, RemoverLivro>(servicos, (interno, c) => new RemoverLivroGuardado(interno, c));
        servicos.AddSingleton<IListadorDePastas, ListadorDePastas>();
        // Instancia unica: a maquina de estados do lote precisa enxergar todos os pedidos (um lote por vez).
        Guardar<IImportarLivros, ImportarLivros>(servicos, (interno, c) => new ImportarLivrosGuardado(interno, c));

        RegistrarBackup(servicos, contexto);

        servicos.AddSingleton(sp =>
        {
            var configuracao = sp.GetRequiredService<ConfiguracaoLocal>();
            var area = SystemParameters.WorkArea;
            return TamanhoDaJanela.Calcular(configuracao.LarguraDaJanela, configuracao.AlturaDaJanela, area.Width, area.Height);
        });
        servicos.AddSingleton<IDespachanteDaUi, DespachanteWpf>();
        servicos.AddSingleton<ISeletorDeArquivos, SeletorDeArquivosWpf>();
        servicos.AddSingleton<IExploradorDeArquivos, ExploradorDeArquivosWpf>();
        servicos.AddSingleton<EstanteViewModel>();
        // Backup e restauracao na Estante (E6-5 parte 2): a tela so enxerga as interfaces; a logica e a do IServicoDeBackup.
        servicos.AddSingleton<IEscolhedorDeBackup, EscolhedorDeBackupWpf>();
        servicos.AddSingleton<IEncerradorDoApp, EncerradorDoAppWpf>();
        servicos.AddSingleton<ILocaisDoAplicativo>(sp => new LocaisDoAplicativo(sp.GetRequiredService<PastasDoAplicativo>()));
        servicos.AddSingleton<IFechadorDoLeitor, FechadorDoLeitor>();
        servicos.AddSingleton(sp => new BackupDaEstanteViewModel(
            sp.GetRequiredService<IServicoDeBackup>(),
            sp.GetRequiredService<EstanteViewModel>(),
            sp.GetRequiredService<IEscolhedorDeBackup>(),
            sp.GetRequiredService<IExploradorDeArquivos>(),
            sp.GetRequiredService<IReiniciadorDoApp>(),
            sp.GetRequiredService<IFechadorDoLeitor>(),
            sp.GetRequiredService<IEncerradorDoApp>(),
            sp.GetRequiredService<ILocaisDoAplicativo>(),
            sp.GetRequiredService<IDespachanteDaUi>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<BackupDaEstanteViewModel>>(),
            contexto.VersaoDoAplicativo));
        // A tela do Leitor (parte 2 do E3-2). IShell e IJanelaDoLeitor sao da janela principal; o LeitorViewModel so as enxerga pelas interfaces.
        servicos.AddSingleton<ShellDaJanela>();
        servicos.AddSingleton<IShell>(sp => sp.GetRequiredService<ShellDaJanela>());
        servicos.AddSingleton<JanelaDoLeitor>();
        servicos.AddSingleton<IJanelaDoLeitor>(sp => sp.GetRequiredService<JanelaDoLeitor>());
        servicos.AddSingleton<IAreaDeTransferencia, AreaDeTransferenciaWpf>();
        servicos.AddSingleton<IPastasDoLeitor, PastasDoLeitor>();
        servicos.AddSingleton<IPonteDaEstante, PonteDaEstante>();
        servicos.AddSingleton(sp => new ColaboradoresDoLeitor
        {
            Identificar = sp.GetRequiredService<IIdentificarLivro>(),
            Reinserir = sp.GetRequiredService<IReinserirMarcador>(),
            CriarDestaque = sp.GetRequiredService<ICriarDestaque>(),
            ListarDestaques = sp.GetRequiredService<IListarDestaquesDoLivro>(),
            ExcluirDestaque = sp.GetRequiredService<IExcluirDestaque>(),
            ExcluirDestaqueComDesfazer = sp.GetRequiredService<IExcluirDestaqueComDesfazer>(),
            DesfazerExclusaoDeDestaque = sp.GetRequiredService<IDesfazerExclusaoDeDestaque>(),
            ConferirArquivo = sp.GetRequiredService<IConferirArquivoDoLivro>(),
            DispensarAvisoDeArquivoAlterado = sp.GetRequiredService<IDispensarAvisoDeArquivoAlterado>(),
            CriarNota = sp.GetRequiredService<ICriarNota>(),
            AtualizarNota = sp.GetRequiredService<IAtualizarNota>(),
            ExcluirNota = sp.GetRequiredService<IExcluirNota>(),
            ListarNotas = sp.GetRequiredService<IListarNotasDoLivro>(),
            ObterCapa = sp.GetRequiredService<IObterCapaDoLivro>(),
            DefinirCapa = sp.GetRequiredService<IDefinirCapaDoLivro>(),
            Estante = sp.GetRequiredService<IPonteDaEstante>(),
            Seletor = sp.GetRequiredService<ISeletorDeArquivos>(),
            Explorador = sp.GetRequiredService<IExploradorDeArquivos>(),
            Pastas = sp.GetRequiredService<IPastasDoLeitor>(),
            Area = sp.GetRequiredService<IAreaDeTransferencia>(),
            Ui = sp.GetRequiredService<IDespachanteDaUi>(),
            Busca = sp.GetRequiredService<IBuscarNoLivro>(),
            Reindexacao = sp.GetRequiredService<ReindexacaoEmSegundoPlano>(),
            ConstrutorDeConsulta = sp.GetRequiredService<IConstrutorDeConsultaFts>(),
            VersaoDoAplicativo = contexto.VersaoDoAplicativo,
        });
        servicos.AddSingleton<LeitorViewModel>();
        servicos.AddSingleton<LigacaoEstanteLeitor>();
        servicos.AddTransient<MainWindow>();
    }

    /// <summary>Registra <typeparamref name="TConcreta"/> e expoe <typeparamref name="TInterface"/> ja embrulhada pela guarda do backup (E6-5).</summary>
    private static void Guardar<TInterface, TConcreta>(
        IServiceCollection servicos, Func<TInterface, ICoordenadorDeBackup, TInterface> embrulhar)
        where TInterface : class
        where TConcreta : class, TInterface
    {
        servicos.AddSingleton<TConcreta>();
        servicos.AddSingleton<TInterface>(sp => embrulhar(sp.GetRequiredService<TConcreta>(), sp.GetRequiredService<ICoordenadorDeBackup>()));
    }

    /// <summary>Backup e restauracao (E6-1 a E6-5): config.json, banco, criar/inspecionar/restaurar, coordenador, fachada, aviso persistente e reinicio.</summary>
    private static void RegistrarBackup(IServiceCollection servicos, ContextoDePartida contexto)
    {
        servicos.AddSingleton<IConfiguracaoLocal>(sp => new ConfiguracaoLocalEmArquivo(sp.GetRequiredService<ArquivoDeConfiguracaoLocal>()));
        servicos.AddSingleton<IAvisosDoApp>(sp => new AvisoDaRestauracaoEmArquivo(
            sp.GetRequiredService<PastasDoAplicativo>().ArquivoDoAvisoDaRestauracao,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<AvisoDaRestauracaoEmArquivo>>()));
        servicos.AddSingleton<IBancoDeDados>(sp => new BancoDeDadosSqlite(sp.GetRequiredService<FabricaDeConexaoSqlite>()));
        servicos.AddSingleton<IVerificarBackup>(sp => new VerificadorDeBackup(
            sp.GetRequiredService<PastasDoAplicativo>(), sp.GetRequiredService<IBancoDeDados>(), sp.GetRequiredService<ILogger<VerificadorDeBackup>>()));
        servicos.AddSingleton<ICriarBackup>(sp => new CriarBackup(
            sp.GetRequiredService<PastasDoAplicativo>(),
            sp.GetRequiredService<IBancoDeDados>(),
            sp.GetRequiredService<IArmazenamentoArquivos>(),
            sp.GetRequiredService<TimeProvider>(),
            contexto.VersaoDoAplicativo,
            sp.GetRequiredService<ILogger<CriarBackup>>()));
        servicos.AddSingleton<IInspecionarBackup>(sp => new InspetorDeBackup(
            sp.GetRequiredService<IBancoDeDados>(), ScriptsEmbutidos.Carregar().Count, sp.GetRequiredService<PastasDoAplicativo>(),
            sp.GetRequiredService<ILogger<InspetorDeBackup>>()));
        servicos.AddSingleton<IPrepararRestauracao>(sp => new PrepararRestauracao(
            sp.GetRequiredService<PastasDoAplicativo>(),
            sp.GetRequiredService<IBancoDeDados>(),
            ScriptsEmbutidos.Carregar(),
            sp.GetRequiredService<TimeProvider>(),
            contexto.VersaoDoAplicativo,
            sp.GetRequiredService<ILogger<PrepararRestauracao>>()));
        servicos.AddSingleton<IRestaurarBackup>(sp => new RestaurarBackup(
            sp.GetRequiredService<PastasDoAplicativo>(),
            sp.GetRequiredService<IPrepararRestauracao>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<RestaurarBackup>>()));
        servicos.AddSingleton<ICoordenadorDeBackup, CoordenadorDeBackup>();
        servicos.AddSingleton<IServicoDeBackup, ServicoDeBackup>();
        // Reinicio real: cria o objeto sem iniciar nada; so Reiniciar() inicia um processo (a interface chama depois de fechar o leitor).
        servicos.AddSingleton<IReiniciadorDoApp>(sp => ReiniciadorDoApp.ParaOProcessoAtual(
            contexto.RaizDosDadosDoAmbiente is { } raiz
                ? new Dictionary<string, string?> { [OpcoesDePartida.VariavelDaRaizDosDados] = raiz }
                : new Dictionary<string, string?>(),
            sp.GetRequiredService<ILogger<ReiniciadorDoApp>>()));
    }
}
