using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace Alexandria.Desktop.Tests;

/// <summary>
/// Ponto unico para MOSTRAR uma janela nos testes sem que ela apareca para quem esta usando o computador: fora da area visivel de todos os
/// monitores, sem ativar, sem barra de tarefas, sem Alt+Tab (WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW) e nunca Topmost. Depois de mostrar, confere
/// (a) que o retangulo nao cruza a tela virtual e (b) que o processo de teste nao tomou o primeiro plano; qualquer das duas coisas reprova o teste.
/// Os numeros ficam em <see cref="Resumo"/> (gravados em %TEMP% ao fim do processo).
/// </summary>
internal static class JanelasDeTeste
{
    /// <summary>Posicao X fora de qualquer monitor (ate 8 telas de 2.500 px empilhadas cabem muito aquem).</summary>
    public const double ForaDaTela = -20000;

    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x80;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExAppWindow = 0x40000;

    private static int _mostradas;
    private static int _naTela;
    private static int _focoTomado;
    private static readonly ConcurrentQueue<string> Ocorrencias = new();

    static JanelasDeTeste() => AppDomain.CurrentDomain.ProcessExit += (_, _) => Gravar();

    public static int Mostradas => Volatile.Read(ref _mostradas);

    public static int NaTela => Volatile.Read(ref _naTela);

    public static int FocoTomado => Volatile.Read(ref _focoTomado);

    /// <summary>Argumentos do Chromium so para o WebView2 dos TESTES (o app de producao nao muda): a janela fora da tela nao pode pausar a renderizacao.</summary>
    public const string ArgumentosDoWebView2DeTeste =
        "--disable-features=CalculateNativeWinOcclusion --disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-background-timer-throttling";

    /// <summary>Prepara a janela (antes do Show) e a mostra. Use no lugar de <c>janela.Show()</c>.</summary>
    public static void Mostrar(Window janela)
    {
        Preparar(janela);
        var antes = GetForegroundWindow();
        janela.Show();
        SimularAtivacao(janela);
        Conferir(janela, antes);
    }

    /// <summary>So as propriedades e o estilo estendido; para quem precisa criar a janela e mostrar em outro ponto.</summary>
    public static void Preparar(Window janela)
    {
        janela.WindowStartupLocation = WindowStartupLocation.Manual;
        janela.Left = ForaDaTela;
        janela.Top = 0;
        janela.ShowInTaskbar = false;
        janela.Topmost = false;
        janela.ShowActivated = false;
        janela.SourceInitialized -= AoInicializar;
        janela.SourceInitialized += AoInicializar;
    }

    /// <summary>
    /// Entrega a janela, direto ao procedimento dela, o que o Windows entregaria ao ativa-la (WM_ACTIVATE e WM_SETFOCUS), SEM mudar a janela ativa do
    /// sistema: o WPF passa a ter janela ativa e foco de teclado logico/fisico nos seus controles (os testes de Tab, Esc e F6 dependem disso) e o usuario
    /// continua digitando onde estava.
    /// </summary>
    /// <summary>Entrega WM_ACTIVATE(WA_INACTIVE) a janela (sem mexer na janela ativa do sistema): o WPF passa a ver IsActive=False.</summary>
    internal static void SimularDesativacao(Window janela)
    {
        var hwnd = new WindowInteropHelper(janela).Handle;
        if (hwnd != IntPtr.Zero)
        {
            SendMessage(hwnd, 0x0006 /* WM_ACTIVATE */, IntPtr.Zero /* WA_INACTIVE */, IntPtr.Zero);
        }
    }

    private static void SimularAtivacao(Window janela)
    {
        var hwnd = new WindowInteropHelper(janela).Handle;
        if (hwnd != IntPtr.Zero)
        {
            SendMessage(hwnd, 0x0006 /* WM_ACTIVATE */, new IntPtr(1 /* WA_ACTIVE */), IntPtr.Zero);
            SendMessage(hwnd, 0x0007 /* WM_SETFOCUS */, IntPtr.Zero, IntPtr.Zero);
        }
    }

    private static void AoInicializar(object? remetente, EventArgs e)
    {
        var janela = (Window)remetente!;
        var hwnd = new WindowInteropHelper(janela).Handle;
        var estilo = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, (estilo | WsExToolWindow | WsExNoActivate) & ~WsExAppWindow);
    }

    private static void Conferir(Window janela, IntPtr primeiroPlanoAntes)
    {
        Interlocked.Increment(ref _mostradas);
        var hwnd = new WindowInteropHelper(janela).Handle;
        var problemas = new StringBuilder();
        if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var r) && IsWindowVisible(hwnd))
        {
            // O retangulo do HWND e a tela virtual (GetSystemMetrics) estao ambos em pixels fisicos.
            var telaPx = new Rect(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
            var rect = new Rect(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));
            if (rect.IntersectsWith(telaPx) && rect.Width > 0 && rect.Height > 0)
            {
                Interlocked.Increment(ref _naTela);
                problemas.Append(CultureInfo.InvariantCulture, $"janela {janela.GetType().Name} intersecta a tela: [{r.Left},{r.Top},{r.Right},{r.Bottom}] x tela virtual {telaPx}; ");
            }

        }

        var depois = GetForegroundWindow();
        if (depois != primeiroPlanoAntes && depois != IntPtr.Zero)
        {
            GetWindowThreadProcessId(depois, out var pid);
            if (pid == Environment.ProcessId)
            {
                Interlocked.Increment(ref _focoTomado);
                problemas.Append(CultureInfo.InvariantCulture, $"a janela {janela.GetType().Name} tomou o primeiro plano; ");
            }
        }

        if (problemas.Length > 0)
        {
            Ocorrencias.Enqueue(problemas.ToString());
            throw new InvalidOperationException("Janela de teste visivel ou com foco: " + problemas);
        }
    }

    /// <summary>
    /// Mede a situacao AGORA: janelas visiveis do processo de teste que cruzam a tela e se o primeiro plano pertence a este processo.
    /// Serve ao teste-guardiao (independe de quem mostrou a janela).
    /// </summary>
    public static (int NaTela, int Visiveis) Medir()
    {
        var naTela = 0;
        var visiveis = 0;
        var telaPx = new Rect(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
        // Enumera o desktop REAL do usuario ("Default"), onde nenhuma janela deste processo deveria estar visivel e cruzando a tela.
        var real = OpenDesktop("Default", 0, false, 0x0100 /* DESKTOP_ENUMERATE */);
        EnumDesktopWindows(real, (hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == Environment.ProcessId && IsWindowVisible(hwnd) && GetWindowRect(hwnd, out var r))
            {
                visiveis++;
                var rect = new Rect(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));
                if (rect.Width > 0 && rect.Height > 0 && rect.IntersectsWith(telaPx))
                {
                    naTela++;
                }
            }

            return true;
        }, IntPtr.Zero);
        if (real != IntPtr.Zero)
        {
            CloseDesktop(real);
        }

        return (naTela, visiveis);
    }

    /// <summary>A janela em primeiro plano agora (de qualquer processo): o teste-guardiao compara antes e depois.</summary>
    public static IntPtr PrimeiroPlano() => GetForegroundWindow();

    public static string Resumo() =>
        string.Create(CultureInfo.InvariantCulture, $"janelas mostradas pelo helper: {Mostradas}; na tela: {NaTela}; com primeiro plano tomado: {FocoTomado}");

    private static void Gravar()
    {
        try
        {
            var texto = Resumo() + Environment.NewLine + string.Join(Environment.NewLine, Ocorrencias);
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "alexandria-guardia-janelas.txt"), texto, Encoding.UTF8);
        }
        catch (IOException)
        {
            // Nada a fazer ao encerrar.
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RectNativo
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr parametro);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RectNativo rect);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);

    [DllImport("user32.dll")]
    private static extern bool EnumDesktopWindows(IntPtr desktop, EnumWindowsProc proc, IntPtr parametro);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenDesktop(string nome, int flags, bool herdavel, uint acesso);

    [DllImport("user32.dll")]
    private static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int indice);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int mensagem, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int indice);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int indice, int valor);
}
