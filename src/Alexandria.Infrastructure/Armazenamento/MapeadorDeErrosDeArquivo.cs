using System.Security;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Armazenamento;

/// <summary>Traduz excecoes de E/S em erros tipados. As mensagens nunca levam caminho (podem ir ao log e a tela).</summary>
internal static class MapeadorDeErrosDeArquivo
{
    private const int ViolacaoDeCompartilhamento = 0x20;
    private const int ViolacaoDeBloqueio = 0x21;
    private const int DiscoCheio = 0x70;
    private const int DiscoCheioNoHandle = 0x27;

    public static bool EhFalhaDeArquivo(Exception e) =>
        e is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException;

    public static Erro Mapear(Exception e, bool daOrigem)
    {
        var codigo = e switch
        {
            _ when EhDiscoCheio(e) => CodigosDeErro.Armazenamento.EspacoInsuficiente,
            FileNotFoundException or DirectoryNotFoundException when daOrigem => CodigosDeErro.Armazenamento.OrigemInexistente,
            UnauthorizedAccessException or SecurityException when daOrigem => CodigosDeErro.Armazenamento.OrigemSemPermissao,
            PathTooLongException or NotSupportedException or ArgumentException when daOrigem => CodigosDeErro.Armazenamento.OrigemInvalida,
            IOException when daOrigem && EhEmUso(e) => CodigosDeErro.Armazenamento.OrigemEmUso,
            _ => CodigosDeErro.Armazenamento.FalhaDeEscrita,
        };

        return CodigosDeErro.ErroPadrao(codigo);
    }

    private static bool EhDiscoCheio(Exception e) =>
        e is IOException && (e.HResult & 0xFFFF) is DiscoCheio or DiscoCheioNoHandle;

    private static bool EhEmUso(Exception e) =>
        (e.HResult & 0xFFFF) is ViolacaoDeCompartilhamento or ViolacaoDeBloqueio;
}
