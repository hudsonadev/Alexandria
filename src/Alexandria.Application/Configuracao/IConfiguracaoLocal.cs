namespace Alexandria.Application.Configuracao;

/// <summary>
/// Porta do <c>config.json</c> (ARCHITECTURE 2.6): configuracao da maquina FORA do banco, para que restaurar um backup nunca a desfaca.
/// Leitura tolerante: arquivo ausente, vazio ou corrompido volta ao padrao, sem derrubar o aplicativo. Gravacao atomica.
/// Falha de gravacao (disco cheio, permissao) lanca <see cref="IOException"/> ou <see cref="UnauthorizedAccessException"/>; quem grava
/// algo secundario (como o "ultimo backup") decide se isso e erro.
/// </summary>
public interface IConfiguracaoLocal
{
    ConfiguracaoLocal Ler();

    void Gravar(ConfiguracaoLocal configuracao);

    /// <summary>
    /// Le, aplica a alteracao e grava, sem que outra gravacao do mesmo processo se intrometa no meio (nao perde o que outro campo gravou).
    /// Extensao ao ARCHITECTURE 2.6: o "ultimo backup" e o tamanho da janela moram no mesmo arquivo.
    /// </summary>
    ConfiguracaoLocal Atualizar(Func<ConfiguracaoLocal, ConfiguracaoLocal> alteracao);
}
