namespace Alexandria.Desktop.Composicao;

/// <summary>Mostra ao usuario uma falha que impede o aplicativo de abrir, ou um erro geral durante o uso. Existe para a partida ser testavel sem janela.</summary>
public interface IAvisoDeInicializacao
{
    /// <summary>Janela de partida (PARTIDA.md secao 3). Bloqueia ate a pessoa fechar.</summary>
    void MostrarFalha(FalhaDePartida falha);

    /// <summary>
    /// Falha geral durante o uso (PARTIDA.md secao 3, geral-continua e geral-fecha): dialogo modal sobre a janela principal.
    /// <paramref name="encerra"/> = o aplicativo vai fechar depois do dialogo.
    /// </summary>
    void MostrarFalhaGeral(bool encerra);
}
