using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Alexandria.Infrastructure.Extracao;

/// <summary>
/// Job Object do Windows (ARCHITECTURE 4.3): ao fechar o ultimo handle, o sistema mata todos os processos do job
/// (<c>KILL_ON_JOB_CLOSE</c>), inclusive se o app cair. Limita a memoria de cada processo e suprime a janela de erro do
/// Windows (<c>DIE_ON_UNHANDLED_EXCEPTION</c>). Um job por execucao do extrator.
/// </summary>
internal sealed class JobObjectDoWindows : IDisposable
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint LimiteMemoriaPorProcesso = 0x00000100;
    private const uint MorrerEmExcecaoNaoTratada = 0x00000400;
    private const uint MatarAoFecharOJob = 0x00002000;

    private readonly SafeJobHandle _handle;

    private JobObjectDoWindows(SafeJobHandle handle) => _handle = handle;

    /// <summary>Cria o job com os limites. Lanca <see cref="Win32Exception"/> se o Windows recusar.</summary>
    public static JobObjectDoWindows Criar(long limiteDeMemoriaPorProcessoBytes)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Job Object so existe no Windows.");
        }

        var handle = CreateJobObjectW(IntPtr.Zero, null);
        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var job = new JobObjectDoWindows(handle);
        try
        {
            var info = new JobObjectExtendedLimitInfo();
            info.Basica.LimitFlags = MatarAoFecharOJob | MorrerEmExcecaoNaoTratada;
            if (limiteDeMemoriaPorProcessoBytes > 0)
            {
                info.Basica.LimitFlags |= LimiteMemoriaPorProcesso;
                info.LimiteDeMemoriaPorProcesso = (UIntPtr)(ulong)limiteDeMemoriaPorProcessoBytes;
            }

            if (!SetInformationJobObject(handle, JobObjectExtendedLimitInformation, ref info, (uint)Marshal.SizeOf<JobObjectExtendedLimitInfo>()))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            return job;
        }
        catch
        {
            job.Dispose();
            throw;
        }
    }

    /// <summary>Coloca o processo no job. Lanca <see cref="Win32Exception"/> se falhar.</summary>
    public void Atribuir(Process processo)
    {
        if (!AssignProcessToJobObject(_handle, processo.SafeHandle))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    /// <summary>Mata todos os processos do job agora. Idempotente e sem excecao (o job pode ja estar vazio).</summary>
    public void Terminar()
    {
        try
        {
            TerminateJobObject(_handle, 1);
        }
        catch (ObjectDisposedException)
        {
            // Ja fechado: o fechamento do handle ja matou o job (KILL_ON_JOB_CLOSE).
        }
    }

    public void Dispose() => _handle.Dispose();

    private sealed class SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeJobHandle() : base(ownsHandle: true)
        {
        }

        protected override bool ReleaseHandle() => CloseHandle(handle);
    }

    // Layouts do Windows em 64 bits (o Extractor e a Infrastructure so rodam em x64; ver LixeiraDoWindows).
    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInfo
    {
        public long TempoDeUsuarioPorProcesso;
        public long TempoDeUsuarioDoJob;
        public uint LimitFlags;
        public UIntPtr TamanhoMinimoDoWorkingSet;
        public UIntPtr TamanhoMaximoDoWorkingSet;
        public uint LimiteDeProcessosAtivos;
        public UIntPtr Afinidade;
        public uint ClasseDePrioridade;
        public uint ClasseDeAgendamento;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ContadoresDeES
    {
        public ulong LeiturasOperacoes;
        public ulong EscritasOperacoes;
        public ulong OutrasOperacoes;
        public ulong LeiturasBytes;
        public ulong EscritasBytes;
        public ulong OutrosBytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInfo
    {
        public JobObjectBasicLimitInfo Basica;
        public ContadoresDeES ES;
        public UIntPtr LimiteDeMemoriaPorProcesso;
        public UIntPtr LimiteDeMemoriaDoJob;
        public UIntPtr PicoDeMemoriaDoProcesso;
        public UIntPtr PicoDeMemoriaDoJob;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeJobHandle CreateJobObjectW(IntPtr atributos, string? nome);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(SafeJobHandle job, int classe, ref JobObjectExtendedLimitInfo info, uint tamanho);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeJobHandle job, SafeProcessHandle processo);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateJobObject(SafeJobHandle job, uint codigoDeSaida);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
