using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

/// <summary>
/// A Lixeira real NUNCA recebe arquivo nestes testes (nada fora da raiz de testes). Valida so a chamada
/// P/Invoke (assinatura e layout) com um caminho inexistente e as recusas anteriores a chamada.
/// </summary>
public sealed class LixeiraDoWindowsTests : IDisposable
{
    private readonly RaizTemporaria _raiz = new();

    public void Dispose() => _raiz.Dispose();

    [Fact]
    public void Chamada_nativa_com_caminho_inexistente_falha_sem_excecao_e_sem_efeito()
    {
        Directory.CreateDirectory(_raiz.Caminho);
        var inexistente = Path.Combine(_raiz.Caminho, "nao-existe.pdf");

        var resultado = new LixeiraDoWindows().EnviarParaLixeira(inexistente);

        Assert.True(resultado.Falhou);
        Assert.Equal(CodigosDeErro.Armazenamento.LixeiraIndisponivel, resultado.Erro.Codigo);
        Assert.DoesNotContain("alexandria-tests", resultado.Erro.Mensagem);
    }

    [Fact]
    public void Caminho_acima_de_max_path_e_recusado_antes_do_shell_porque_ele_poderia_apagar_em_definitivo()
    {
        var longo = Path.Combine(_raiz.Caminho, new string('a', 300) + ".pdf");

        var resultado = new LixeiraDoWindows().EnviarParaLixeira(longo);

        Assert.Equal(CodigosDeErro.Armazenamento.LixeiraIndisponivel, resultado.Erro.Codigo);
    }

    [Fact]
    public void Caminho_vazio_e_defeito()
    {
        Assert.Throws<ArgumentException>(() => new LixeiraDoWindows().EnviarParaLixeira(" "));
    }
}
