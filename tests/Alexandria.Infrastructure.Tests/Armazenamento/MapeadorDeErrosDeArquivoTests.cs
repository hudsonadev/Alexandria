using System.Security;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

public sealed class MapeadorDeErrosDeArquivoTests
{
    private const string CaminhoSecreto = @"C:\Users\fulano\segredo-unico-123\livro.pdf";

    public static TheoryData<Exception, bool, string> Casos() => new()
    {
        { new FileNotFoundException("x " + CaminhoSecreto), true, "origem_inexistente" },
        { new DirectoryNotFoundException(CaminhoSecreto), true, "origem_inexistente" },
        { new UnauthorizedAccessException(CaminhoSecreto), true, "origem_sem_permissao" },
        { new SecurityException(CaminhoSecreto), true, "origem_sem_permissao" },
        { new PathTooLongException(CaminhoSecreto), true, "origem_invalida" },
        { new NotSupportedException(CaminhoSecreto), true, "origem_invalida" },
        { new IOException(CaminhoSecreto, unchecked((int)0x80070020)), true, "origem_em_uso" },
        { new IOException(CaminhoSecreto, unchecked((int)0x80070021)), true, "origem_em_uso" },
        { new IOException(CaminhoSecreto, unchecked((int)0x80070070)), true, "espaco_insuficiente" },
        { new IOException(CaminhoSecreto, unchecked((int)0x80070070)), false, "espaco_insuficiente" },
        { new IOException(CaminhoSecreto, unchecked((int)0x80070027)), false, "espaco_insuficiente" },
        { new IOException(CaminhoSecreto), true, "falha_de_arquivo" },
        { new UnauthorizedAccessException(CaminhoSecreto), false, "falha_de_arquivo" },
        { new IOException(CaminhoSecreto, unchecked((int)0x80070020)), false, "falha_de_arquivo" },
    };

    [Theory]
    [MemberData(nameof(Casos))]
    public void Mapeia_excecao_para_codigo_tipado_e_mensagem_sem_caminho(Exception excecao, bool daOrigem, string codigo)
    {
        var erro = MapeadorDeErrosDeArquivo.Mapear(excecao, daOrigem);

        Assert.Equal(codigo, erro.Codigo.Valor);
        Assert.DoesNotContain("segredo-unico-123", erro.Mensagem);
        Assert.DoesNotContain(@":\", erro.Mensagem);
    }

    [Fact]
    public void Defeitos_de_programacao_nao_sao_falhas_de_arquivo()
    {
        Assert.False(MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(new InvalidOperationException()));
        Assert.False(MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(new NullReferenceException()));
        Assert.True(MapeadorDeErrosDeArquivo.EhFalhaDeArquivo(new IOException()));
    }
}
