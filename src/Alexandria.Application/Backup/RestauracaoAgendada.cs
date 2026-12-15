namespace Alexandria.Application.Backup;

/// <summary>
/// A restauracao foi preparada, verificada e REGISTRADA no diario (<c>pronto-para-trocar</c>), mas ainda NAO aconteceu: <c>dados\</c> segue
/// intacto e em uso. A troca so ocorre na proxima partida do aplicativo (ARCHITECTURE 5.5, passos 3 a 5). Quem recebe isto deve reiniciar o
/// aplicativo (<see cref="IReiniciadorDoApp"/>); se nao conseguir, a restauracao continua agendada e acontece na proxima vez que o usuario
/// abrir o ALEXANDRIA, ou pode ser desistida com <see cref="IRestaurarBackup.CancelarAgendadaAsync"/>.
/// </summary>
/// <param name="Id">Identificador da restauracao (o guid do diario e da area).</param>
/// <param name="NomeDoBackup">Nome do arquivo de backup (so para exibir; nunca o caminho).</param>
/// <param name="Contagens">O que o aplicativo tera depois da troca (livros, marcadores, destaques, notas).</param>
/// <param name="ContagensAtuais">O que o aplicativo tem agora e sera substituido (null se nao foi possivel contar).</param>
/// <param name="Migrado">O banco restaurado foi atualizado de um esquema mais antigo (so na copia preparada).</param>
/// <param name="Ausentes">PDFs que o banco conhece e que o backup nao trazia (D3): a Estante mostrara "PDF nao esta na pasta".</param>
/// <param name="AgendadaEm">Instante (UTC) em que o diario foi gravado.</param>
public sealed record RestauracaoAgendada(
    Guid Id,
    string NomeDoBackup,
    ContagensDoBackup Contagens,
    ContagensDoBackup? ContagensAtuais,
    bool Migrado,
    IReadOnlyList<string> Ausentes,
    DateTimeOffset AgendadaEm)
{
    /// <summary>Sempre verdadeiro: a restauracao so se completa reiniciando o aplicativo (nada de arquivo, banco ou WebView2 aberto na troca).</summary>
    public bool ExigeReinicio => true;
}
