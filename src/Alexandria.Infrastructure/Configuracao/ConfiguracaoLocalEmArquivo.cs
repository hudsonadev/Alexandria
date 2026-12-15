using Alexandria.Application.Configuracao;

namespace Alexandria.Infrastructure.Configuracao;

/// <summary>
/// <see cref="IConfiguracaoLocal"/> sobre o <see cref="ArquivoDeConfiguracaoLocal"/> (config.json): a leitura tolerante e a gravacao atomica
/// (temporario + troca) ja sao dele. Aqui entra so a trava do processo, para duas gravacoes (ultimo backup e tamanho da janela, por exemplo)
/// nunca se perderem uma a outra no ciclo ler-alterar-gravar.
/// </summary>
public sealed class ConfiguracaoLocalEmArquivo : IConfiguracaoLocal
{
    private readonly ArquivoDeConfiguracaoLocal _arquivo;
    private readonly object _trava = new();

    public ConfiguracaoLocalEmArquivo(ArquivoDeConfiguracaoLocal arquivo)
    {
        ArgumentNullException.ThrowIfNull(arquivo);
        _arquivo = arquivo;
    }

    public ConfiguracaoLocal Ler()
    {
        lock (_trava)
        {
            return _arquivo.Ler();
        }
    }

    public void Gravar(ConfiguracaoLocal configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        lock (_trava)
        {
            _arquivo.Gravar(configuracao);
        }
    }

    public ConfiguracaoLocal Atualizar(Func<ConfiguracaoLocal, ConfiguracaoLocal> alteracao)
    {
        ArgumentNullException.ThrowIfNull(alteracao);
        lock (_trava)
        {
            var nova = alteracao(_arquivo.Ler()) ?? throw new InvalidOperationException("A alteracao nao devolveu a configuracao.");
            _arquivo.Gravar(nova);
            return nova;
        }
    }
}
