using System.Security.Cryptography;
using System.Text;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>Um script SQL numerado (DATA-MODEL 5.1). Um arquivo = uma versao; nunca editar um script liberado.</summary>
public sealed record ScriptDeMigracao(int Versao, string Nome, string Sql)
{
    /// <summary>SHA-256 hexadecimal minusculo do texto com quebras de linha normalizadas para LF (CRLF do checkout nao altera).</summary>
    public string Sha256 => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Sql.Replace("\r\n", "\n"))));
}
