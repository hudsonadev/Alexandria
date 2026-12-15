using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace Alexandria.Infrastructure.Instancia;

/// <summary>
/// Identificador estavel da instancia unica por usuario (ARCHITECTURE 5.2): ALEXANDRIA-&lt;hash do SID&gt;.
/// O hash evita expor o SID e o nome do usuario em objetos do kernel visiveis a outros processos.
/// </summary>
public static class IdentificadorDeInstancia
{
    public static string ParaUsuarioAtual()
    {
        var usuario = OperatingSystem.IsWindows()
            ? WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName
            : Environment.UserName;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(usuario));
        return "ALEXANDRIA-" + Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
    }
}
