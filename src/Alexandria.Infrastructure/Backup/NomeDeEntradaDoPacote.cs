using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Regras do nome de uma entrada do ZIP de backup (ARCHITECTURE 6.5, zip-slip): relativo, com '/', sem '..', sem unidade, sem '\',
/// sem nome de dispositivo do Windows, sem caractere de controle ou invalido no Windows. O backup so grava nomes que passam aqui;
/// a restauracao (E6-3) reaplica as mesmas regras ao que le do pacote.
/// </summary>
internal static class NomeDeEntradaDoPacote
{
    public const int LimiteDoSegmento = 255;
    public const int LimiteDoNome = 1024;

    private static readonly char[] Invalidos = ['"', '<', '>', ':', '|', '?', '*', '\\'];

    public static bool EhSeguro(string? nome)
    {
        if (string.IsNullOrEmpty(nome) || nome.Length > LimiteDoNome || nome[0] == '/' || nome[^1] == '/')
        {
            return false;
        }

        foreach (var segmento in nome.Split('/'))
        {
            if (!SegmentoEhSeguro(segmento))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SegmentoEhSeguro(string segmento)
    {
        if (segmento.Length is 0 or > LimiteDoSegmento || segmento is "." or "..")
        {
            return false;
        }

        if (segmento[^1] is ' ' or '.' || segmento[0] == ' ' || NomeDeArquivoSeguro.EhNomeReservado(segmento))
        {
            return false;
        }

        foreach (var c in segmento)
        {
            if (char.IsControl(c) || Array.IndexOf(Invalidos, c) >= 0)
            {
                return false;
            }
        }

        return true;
    }
}
