using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Alexandria.Infrastructure.Instancia;

/// <summary>
/// A metade "novo processo" do reinicio do aplicativo (E6-5). O processo ATUAL inicia o novo (<see cref="ReiniciadorDoApp"/>) levando no ambiente o
/// id dele mesmo em <see cref="VariavelDoProcessoAnterior"/>; o novo, ANTES de adquirir a instancia unica e de rodar a recuperacao da
/// restauracao, espera esse processo TERMINAR (ate o limite). Por que esperar o processo, e nao so soltar o mutex antes: o mutex some quando
/// o atual o solta, mas o banco, os PDFs e o WebView2 do atual so ficam livres quando ele morre; a recuperacao troca <c>dados\</c> por
/// renomeacao e nao pode fazer isso com arquivo aberto. Se o limite estoura, o novo segue normalmente: se o atual ainda segura a instancia,
/// o novo vira "segunda instancia", chama o atual e sai (nada e perdido; a restauracao continua agendada).
/// </summary>
public static class EsperaDoReinicio
{
    public const string VariavelDoProcessoAnterior = "ALEXANDRIA_REINICIO_AGUARDAR_PID";

    public static readonly TimeSpan LimitePadrao = TimeSpan.FromSeconds(30);

    /// <summary>O id do processo a esperar, vindo do ambiente. Ausente, nao numerico, nao positivo ou o do proprio processo: null (nao espera).</summary>
    public static int? LerProcessoAnterior(Func<string, string?> lerVariavel, int idDoProcessoAtual)
    {
        ArgumentNullException.ThrowIfNull(lerVariavel);
        return int.TryParse(lerVariavel(VariavelDoProcessoAnterior), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && id > 0 && id != idDoProcessoAtual
                ? id
                : null;
    }

    /// <summary>
    /// Espera o processo terminar. true = ja nao existe (ou terminou dentro do limite); false = ainda vivo no limite, ou nao foi possivel observa-lo.
    /// Nunca lanca por causa do processo observado.
    /// </summary>
    public static bool Aguardar(int idDoProcesso, TimeSpan limite)
    {
        try
        {
            using var processo = Process.GetProcessById(idDoProcesso);
            return processo.WaitForExit(limite);
        }
        catch (ArgumentException)
        {
            return true; // nao existe (mais): era o que se queria
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return false;
        }
    }
}
