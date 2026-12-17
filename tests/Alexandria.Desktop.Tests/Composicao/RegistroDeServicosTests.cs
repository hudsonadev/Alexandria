using Alexandria.Application.Configuracao;
using Alexandria.Desktop.Composicao;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Configuracao;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Logs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Tests.Composicao;

[Collection(ColecaoWpf.Nome)]
public sealed class RegistroDeServicosTests
{
    [Fact]
    public async Task O_provedor_resolve_todos_os_servicos_registrados()
    {
        using var raiz = new RaizTemporaria();
        var pastas = new PastasDoAplicativo(raiz.Caminho);
        pastas.GarantirCriadas();
        using var instancia = InstanciaUnica.Adquirir(RaizTemporaria.NovoIdentificador());
        using var log = FabricaDeLog.Criar(pastas.Logs);
        var contexto = new ContextoDePartida(
            instancia, pastas, new ArquivoDeConfiguracaoLocal(pastas.ArquivoDeConfiguracao), ConfiguracaoLocal.Padrao,
            FabricaDeLog.ComoFabricaDeLoggers(log), new AvisoGravador(), new WebView2Falso("1"), "1.0.0");
        var colecao = new ServiceCollection();
        RegistroDeServicos.Registrar(colecao, contexto);
        var resolvidos = new List<Type>();

        // ValidateOnBuild: dependencia faltando falha aqui, nao no uso.
        var provedor = colecao.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        EmThreadSta(() =>
        {
            foreach (var descritor in colecao)
            {
                var tipo = descritor.ServiceType.IsGenericTypeDefinition
                    ? descritor.ServiceType.MakeGenericType(typeof(RegistroDeServicosTests))
                    : descritor.ServiceType;
                Assert.NotNull(provedor.GetRequiredService(tipo));
                resolvidos.Add(tipo);
            }
        });

        // LeitorViewModel e JanelaDoLeitor so sao IAsyncDisposable (o Partida.Dispose faz o mesmo).
        await provedor.DisposeAsync();

        Assert.Contains(typeof(MainWindow), resolvidos);
        Assert.Contains(typeof(Alexandria.Desktop.Leitor.LeitorViewModel), resolvidos);
        Assert.Contains(typeof(Alexandria.Desktop.Leitor.IShell), resolvidos);
        Assert.Contains(typeof(Alexandria.Desktop.Leitor.IJanelaDoLeitor), resolvidos);
        Assert.Contains(typeof(Alexandria.Desktop.Leitor.LigacaoEstanteLeitor), resolvidos);
        Assert.Contains(typeof(PastasDoAplicativo), resolvidos);
        Assert.Contains(typeof(ArquivoDeConfiguracaoLocal), resolvidos);
        Assert.Contains(typeof(InstanciaUnica), resolvidos);
        Assert.Contains(typeof(ILoggerFactory), resolvidos);
        Assert.Contains(typeof(Alexandria.Infrastructure.Persistencia.MigradorDeBanco), resolvidos);
        Assert.Contains(typeof(ILogger<RegistroDeServicosTests>), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Catalogo.IImportarUmLivro), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Catalogo.IImportarLivros), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Catalogo.IEditarMetadados), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Catalogo.IListadorDePastas), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Extracao.IExtratorTexto), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Armazenamento.IArmazenamentoArquivos), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Persistencia.IConsultasDeLivros), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Persistencia.IFabricaDeUnidadeDeTrabalho), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Persistencia.IConsultasDePosicoes), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Leitura.IAbrirLivroParaLeitura), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Leitura.ISalvarPosicao), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Leitura.IAlternarMarcador), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Leitura.IExcluirMarcador), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Leitura.IListarMarcadores), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Capas.IServicoDeCapas), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Capas.IObterCapaDoLivro), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Capas.IDefinirCapaDoLivro), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Capas.ICacheDeCapas), resolvidos);
        Assert.Contains(typeof(Alexandria.Desktop.Servicos.IMiniaturasDaEdicao), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Capas.IRenderizadorDePagina), resolvidos);
        Assert.Contains(typeof(Alexandria.Application.Capas.IConversorDeCapa), resolvidos);
        Assert.Contains(typeof(Alexandria.Desktop.Composicao.ManutencaoDasCapasNaPartida), resolvidos);
    }

    internal static void EmThreadSta(Action acao)
    {
        Exception? falha = null;
        var thread = new Thread(() =>
        {
            try
            {
                acao();
            }
            catch (Exception ex)
            {
                falha = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (falha is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(falha).Throw();
        }
    }
}
