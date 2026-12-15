using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;

namespace Alexandria.Infrastructure.Instancia;

/// <summary>
/// Uma instancia por usuario (ARCHITECTURE 5.2). A primeira segura um Mutex nomeado (Local\) e escuta num pipe
/// nomeado so do usuario atual; a segunda, ao ver o Mutex ocupado, manda o pedido "ativar" pelo pipe e deve sair.
/// O Mutex e so um marcador de existencia (a posse nao importa): o SO o destroi quando o ultimo processo que o
/// tem aberto morre, mesmo sem Dispose (risco R-15). <see cref="AtivacaoSolicitada"/> dispara em thread do pool:
/// quem usa WPF deve voltar para o Dispatcher.
/// </summary>
public sealed partial class InstanciaUnica : IDisposable, IPosseDaInstancia
{
    private const string PedidoDeAtivacao = "ATIVAR";
    private const string Confirmacao = "OK";
    private static readonly TimeSpan TempoDeConversa = TimeSpan.FromSeconds(3);

    private readonly string _identificador;
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _parada = new();
    private Task? _servidor;
    private bool _liberada;

    private InstanciaUnica(string identificador, Mutex mutex, bool ehPrimeira)
    {
        _identificador = identificador;
        _mutex = mutex;
        EhPrimeira = ehPrimeira;
    }

    public bool EhPrimeira { get; }

    /// <summary>Uma segunda instancia pediu para a primeira ir para frente.</summary>
    public event EventHandler? AtivacaoSolicitada;

    /// <param name="identificador">Use <see cref="IdentificadorDeInstancia.ParaUsuarioAtual"/>; testes passam um proprio.</param>
    public static InstanciaUnica Adquirir(string identificador)
    {
        ArgumentException.ThrowIfNullOrEmpty(identificador);
        if (!IdentificadorValido().IsMatch(identificador))
        {
            throw new ArgumentException("O identificador so pode ter letras, numeros, '-' e '_'.", nameof(identificador));
        }

        var mutex = new Mutex(initiallyOwned: true, @"Local\" + identificador, out var criado);
        var instancia = new InstanciaUnica(identificador, mutex, criado);
        if (criado)
        {
            instancia.IniciarServidor();
        }

        return instancia;
    }

    /// <summary>
    /// Pede para a primeira instancia ir para frente. Devolve true so quando ela confirmou o recebimento.
    /// Tenta de novo ate o limite, pois a primeira pode ainda estar abrindo o pipe.
    /// </summary>
    public bool AtivarPrimeira(TimeSpan limite)
    {
        if (EhPrimeira)
        {
            throw new InvalidOperationException("Esta e a primeira instancia: nao ha outra para ativar.");
        }

        var relogio = Stopwatch.StartNew();
        do
        {
            var restante = limite - relogio.Elapsed;
            if (restante <= TimeSpan.Zero)
            {
                break;
            }

            if (TentarEnviarPedido(restante))
            {
                return true;
            }

            Thread.Sleep(50);
        }
        while (relogio.Elapsed < limite);

        return false;
    }

    public void Dispose()
    {
        if (_liberada)
        {
            return;
        }

        _liberada = true;
        _parada.Cancel();
        try
        {
            _servidor?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // O laco ja trata suas falhas; qualquer sobra nao deve impedir o encerramento.
        }

        _mutex.Dispose();
        _parada.Dispose();
    }

    private bool TentarEnviarPedido(TimeSpan restante)
    {
        try
        {
            using var cliente = new NamedPipeClientStream(".", _identificador, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            var espera = (int)Math.Clamp(restante.TotalMilliseconds, 1, TempoDeConversa.TotalMilliseconds);
            cliente.Connect(espera);

            var pedido = Encoding.ASCII.GetBytes(PedidoDeAtivacao + "\n");
            cliente.Write(pedido);
            cliente.Flush();

            using var tempo = new CancellationTokenSource(TempoDeConversa);
            return LerLinha(cliente, tempo.Token) == Confirmacao;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return false;
        }
    }

    private void IniciarServidor() =>
        _servidor = Task.Run(() => AtenderAsync(_parada.Token));

    private async Task AtenderAsync(CancellationToken parada)
    {
        while (!parada.IsCancellationRequested)
        {
            try
            {
                await using var servidor = new NamedPipeServerStream(
                    _identificador,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await servidor.WaitForConnectionAsync(parada).ConfigureAwait(false);

                using var tempo = CancellationTokenSource.CreateLinkedTokenSource(parada);
                tempo.CancelAfter(TempoDeConversa);
                if (await LerLinhaAsync(servidor, tempo.Token).ConfigureAwait(false) == PedidoDeAtivacao)
                {
                    NotificarAtivacao();
                    await servidor.WriteAsync(Encoding.ASCII.GetBytes(Confirmacao + "\n"), tempo.Token).ConfigureAwait(false);
                    await servidor.FlushAsync(tempo.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Parada pedida, ou conversa lenta demais: segue para a proxima conexao.
            }
            catch (IOException)
            {
                // Cliente saiu no meio da conversa.
            }
        }
    }

    private void NotificarAtivacao()
    {
        try
        {
            AtivacaoSolicitada?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Defeito no tratador nao pode matar o servidor: a proxima ativacao deve continuar funcionando.
        }
    }

    // Leitura limitada (ate 16 bytes) para um processo estranho nao encher a memoria; so ASCII curto e esperado.
    private static string LerLinha(Stream fluxo, CancellationToken cancelamento) =>
        LerLinhaAsync(fluxo, cancelamento).GetAwaiter().GetResult();

    private static async Task<string> LerLinhaAsync(Stream fluxo, CancellationToken cancelamento)
    {
        var texto = new StringBuilder();
        var umByte = new byte[1];
        while (texto.Length < 16)
        {
            if (await fluxo.ReadAsync(umByte, cancelamento).ConfigureAwait(false) == 0)
            {
                break;
            }

            if (umByte[0] == (byte)'\n')
            {
                break;
            }

            texto.Append((char)umByte[0]);
        }

        return texto.ToString().TrimEnd('\r');
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,100}$")]
    private static partial Regex IdentificadorValido();
}
