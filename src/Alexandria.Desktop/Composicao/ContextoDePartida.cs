using Alexandria.Application.Backup;
using Alexandria.Application.Configuracao;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Configuracao;
using Alexandria.Infrastructure.Instancia;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Composicao;

/// <summary>
/// O que a sequencia de partida ja criou e a raiz de composicao registra no conteiner de DI. <paramref name="Recuperacao"/> e o que a rotina de
/// recuperacao da restauracao fez nesta partida (E6-4); a interface do E6-5 mostra "Restaurado: N livros" ou o erro a partir dele.
/// <paramref name="RaizDosDadosDoAmbiente"/> e a raiz pedida por ALEXANDRIA_RAIZ_DE_DADOS (null = a padrao): o reinicio a repassa ao novo processo.
/// </summary>
internal sealed record ContextoDePartida(
    InstanciaUnica Instancia,
    PastasDoAplicativo Pastas,
    ArquivoDeConfiguracaoLocal ArquivoDeConfiguracao,
    ConfiguracaoLocal Configuracao,
    ILoggerFactory FabricaDeLoggers,
    IAvisoDeInicializacao Aviso,
    IVerificadorDeWebView2 VerificadorDeWebView2,
    string VersaoDoAplicativo,
    ResultadoDaRecuperacao? Recuperacao = null,
    string? RaizDosDadosDoAmbiente = null);
