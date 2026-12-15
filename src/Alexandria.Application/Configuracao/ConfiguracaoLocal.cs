namespace Alexandria.Application.Configuracao;

/// <summary>
/// Configuracao da maquina (config.json, ARCHITECTURE 5.1 e DATA-MODEL 12): fica FORA do banco para uma restauracao
/// de backup nao desfaze-la. Nao guarda segredo nem credencial. Todo campo e opcional: ausente significa "padrao".
/// </summary>
public sealed record ConfiguracaoLocal
{
    public static ConfiguracaoLocal Padrao { get; } = new();

    /// <summary>Instante (UTC) em que o ultimo backup terminou com sucesso; null se nunca houve. O nome, a contagem e o aviso abaixo so valem junto com ele.</summary>
    public DateTimeOffset? UltimoBackupEm { get; init; }

    /// <summary>So o NOME do arquivo do ultimo backup (nunca o caminho).</summary>
    public string? UltimoBackupNome { get; init; }

    public int? UltimoBackupLivros { get; init; }

    /// <summary>O ultimo backup concluiu com aviso (PDF ausente ou divergente).</summary>
    public bool UltimoBackupComAviso { get; init; }

    /// <summary>Pasta de destino usada no ultimo backup; a interface a oferece de novo se ainda existir. Nao e caminho de PDF.</summary>
    public string? PastaDeBackup { get; init; }

    public int? LarguraDaJanela { get; init; }

    public int? AlturaDaJanela { get; init; }

    /// <summary>"title", "author" ou "added" (DATA-MODEL 11); a validacao do valor e de quem consome.</summary>
    public string? OrdenacaoDaEstante { get; init; }

    /// <summary>Habilita o nivel Debug do log (ARCHITECTURE 6.6). Mesmo assim sem conteudo de livro.</summary>
    public bool LogDeDepuracao { get; init; }
}
