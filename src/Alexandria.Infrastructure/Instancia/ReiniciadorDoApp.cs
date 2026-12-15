using System.Globalization;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Instancia;

/// <summary>Como iniciar o ALEXANDRIA: o executavel e os argumentos fixos (quando o host e o <c>dotnet</c>, a dll de entrada vem primeiro).</summary>
public sealed record ComandoDoApp(string Executavel, IReadOnlyList<string> Argumentos)
{
    /// <summary>O comando do processo em execucao, ou null se o sistema nao informa o executavel.</summary>
    public static ComandoDoApp? DoProcessoAtual()
    {
        var executavel = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executavel))
        {
            return null;
        }

        // `dotnet Alexandria.Desktop.dll` (desenvolvimento): o executavel e o host e o aplicativo e o primeiro argumento. Instalado, e o proprio .exe.
        var ehHost = string.Equals(Path.GetFileNameWithoutExtension(executavel), "dotnet", StringComparison.OrdinalIgnoreCase);
        var entrada = ehHost ? Environment.GetCommandLineArgs().FirstOrDefault() : null;
        return new ComandoDoApp(executavel, entrada is null ? [] : [entrada]);
    }
}

/// <summary>
/// <see cref="IReiniciadorDoApp"/> real (E6-5): inicia um NOVO processo do mesmo executavel e devolve sucesso; quem chamou (a interface) encerra
/// o processo atual em seguida. Contrato do E6-4 resolvido assim: o atual NAO solta a instancia unica antes (continua protegido se a
/// inicializacao falhar); o NOVO espera o atual TERMINAR (<see cref="EsperaDoReinicio"/>) antes de adquirir a instancia unica e rodar a
/// recuperacao, o que tambem garante que nenhum arquivo de <c>dados\</c> esta aberto na troca.
///
/// Leva para o novo processo: o id do atual (<see cref="EsperaDoReinicio.VariavelDoProcessoAnterior"/>) e as variaveis de ambiente pedidas na
/// criacao (a raiz de dados, quando o atual foi iniciado com <c>ALEXANDRIA_RAIZ_DE_DADOS</c>). Nao leva argumentos de linha de comando.
/// Falha ao iniciar (executavel desconhecido, recusado pelo sistema): <see cref="Resultado.Falhou"/> com <c>restauracao_reinicio_falhou</c>;
/// nada foi iniciado, o aplicativo segue aberto e a restauracao segue agendada. Nenhum caminho vai para o log (so o tipo da excecao).
/// Chamar de novo depois de um sucesso nao inicia um segundo processo.
/// </summary>
public sealed class ReiniciadorDoApp : IReiniciadorDoApp
{
    private readonly IIniciadorDeProcesso _iniciador;
    private readonly ComandoDoApp? _comando;
    private readonly IReadOnlyDictionary<string, string?> _ambiente;
    private readonly int _idDoProcessoAtual;
    private readonly ILogger _log;
    private readonly object _trava = new();
    private bool _iniciado;

    /// <param name="ambiente">Variaveis a repassar ao novo processo (ex.: a raiz de dados). A do processo anterior e acrescentada aqui.</param>
    /// <param name="idDoProcessoAtual">Normalmente <see cref="Environment.ProcessId"/>; os testes simulam outro.</param>
    public ReiniciadorDoApp(
        IIniciadorDeProcesso iniciador,
        ComandoDoApp? comando,
        IReadOnlyDictionary<string, string?> ambiente,
        int idDoProcessoAtual,
        ILogger<ReiniciadorDoApp>? log = null)
    {
        _iniciador = iniciador ?? throw new ArgumentNullException(nameof(iniciador));
        _comando = comando;
        _ambiente = ambiente ?? throw new ArgumentNullException(nameof(ambiente));
        _idDoProcessoAtual = idDoProcessoAtual;
        _log = log ?? NullLogger<ReiniciadorDoApp>.Instance;
    }

    /// <summary>O reiniciador de producao: processo real, o executavel deste processo e o id deste processo.</summary>
    public static ReiniciadorDoApp ParaOProcessoAtual(IReadOnlyDictionary<string, string?> ambiente, ILogger<ReiniciadorDoApp>? log = null) =>
        new(new IniciadorDeProcessoDoWindows(), ComandoDoApp.DoProcessoAtual(), ambiente, Environment.ProcessId, log);

    public Resultado Reiniciar()
    {
        lock (_trava)
        {
            if (_iniciado)
            {
                return Resultado.Ok();
            }

            if (_comando is null)
            {
                _log.LogWarning("Reinicio: o sistema nao informou o executavel do aplicativo.");
                return Falha();
            }

            var ambiente = new Dictionary<string, string?>(_ambiente)
            {
                [EsperaDoReinicio.VariavelDoProcessoAnterior] = _idDoProcessoAtual.ToString(CultureInfo.InvariantCulture),
            };
            try
            {
                var novo = _iniciador.Iniciar(new PedidoDeProcesso(_comando.Executavel, _comando.Argumentos, ambiente));
                _iniciado = true;
                _log.LogInformation("Reinicio: novo processo {Processo} iniciado; este deve encerrar.", novo);
                return Resultado.Ok();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // So o tipo: a mensagem de Win32Exception e FileNotFoundException traz o caminho do executavel.
                _log.LogWarning("Reinicio: o novo processo nao foi iniciado ({Tipo}).", e.GetType().Name);
                return Falha();
            }
        }
    }

    private static Resultado Falha() => Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.ReinicioFalhou));
}
