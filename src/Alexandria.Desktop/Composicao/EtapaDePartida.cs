namespace Alexandria.Desktop.Composicao;

/// <summary>Etapas da sequencia de partida, na ordem em que acontecem.</summary>
public enum EtapaDePartida
{
    InstanciaUnica,

    /// <summary>
    /// Recuperacao da restauracao (E6-4): so com a instancia unica ja em maos e ANTES de criar pastas, abrir o log ou o banco. Uma troca
    /// interrompida deixa <c>dados\</c> ausente, e criar uma <c>dados\</c> vazia por cima a estragaria.
    /// </summary>
    RecuperacaoDaRestauracao,
    Pastas,
    Log,
    Configuracao,

    /// <summary>Antes de migrar: sem o leitor o aplicativo nao serve, e nao ha motivo para tocar no banco.</summary>
    VerificacaoDoWebView2,
    MigracaoDoBanco,
}
