using System.Diagnostics;

namespace Alexandria.Infrastructure.Instancia;

/// <summary>Um processo a iniciar. <see cref="Ambiente"/>: valor null REMOVE a variavel do ambiente do novo processo.</summary>
public sealed record PedidoDeProcesso(
    string Executavel, IReadOnlyList<string> Argumentos, IReadOnlyDictionary<string, string?> Ambiente, string? PastaDeTrabalho = null);

/// <summary>
/// Inicia um processo do sistema. Existe para os testes NUNCA iniciarem o aplicativo de verdade: eles usam uma dupla. Falha ao iniciar lanca
/// excecao (arquivo inexistente, sem permissao, recusado pelo sistema); sucesso devolve o id do novo processo.
/// </summary>
public interface IIniciadorDeProcesso
{
    int Iniciar(PedidoDeProcesso pedido);
}

/// <summary>Iniciador real: <see cref="Process.Start(ProcessStartInfo)"/> sem shell, sem janela de console, sem redirecionar nada e sem esperar.</summary>
public sealed class IniciadorDeProcessoDoWindows : IIniciadorDeProcesso
{
    public int Iniciar(PedidoDeProcesso pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var info = new ProcessStartInfo(pedido.Executavel)
        {
            UseShellExecute = false,
            WorkingDirectory = pedido.PastaDeTrabalho ?? Path.GetDirectoryName(pedido.Executavel) ?? string.Empty,
        };
        foreach (var argumento in pedido.Argumentos)
        {
            info.ArgumentList.Add(argumento);
        }

        foreach (var (nome, valor) in pedido.Ambiente)
        {
            if (valor is null)
            {
                info.Environment.Remove(nome);
            }
            else
            {
                info.Environment[nome] = valor;
            }
        }

        using var processo = Process.Start(info) ?? throw new InvalidOperationException("O sistema nao iniciou o processo.");
        return processo.Id;
    }
}
