using System.Runtime.InteropServices;
using Alexandria.Desktop.Composicao;
using Microsoft.Web.WebView2.Core;

namespace Alexandria.Desktop.Tests.Composicao;

/// <summary>
/// E7-4: a deteccao do WebView2 Runtime (ARCHITECTURE 7e) mapeia o que a API do SDK devolve ou lanca para "versao" ou "ausente",
/// sem nunca baixar nem instalar nada. A API real e simulada por uma funcao: nada e desinstalado na maquina.
/// </summary>
public class VerificadorDeWebView2Tests
{
    [Theory]
    [InlineData("158.0.3700.55")]
    [InlineData("1")]
    public void Devolve_a_versao_que_o_runtime_informa(string versao) =>
        Assert.Equal(versao, new VerificadorDeWebView2(() => versao).VersaoInstalada());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Resposta_vazia_do_runtime_vale_como_ausente(string? resposta) =>
        Assert.Null(new VerificadorDeWebView2(() => resposta).VersaoInstalada());

    [Fact]
    public void Runtime_nao_encontrado_vale_como_ausente() =>
        Assert.Null(new VerificadorDeWebView2(() => throw new WebView2RuntimeNotFoundException()).VersaoInstalada());

    [Theory]
    [MemberData(nameof(ExcecoesDeRuntimeQuebrado))]
    public void Runtime_quebrado_vale_como_ausente(Exception excecao) =>
        Assert.Null(new VerificadorDeWebView2(() => throw excecao).VersaoInstalada());

    public static TheoryData<Exception> ExcecoesDeRuntimeQuebrado() => new()
    {
        new COMException("falha", unchecked((int)0x80070002)),
        new ArgumentException("pasta invalida"),
        new InvalidOperationException("estado invalido"),
    };

    [Fact]
    public void Erro_inesperado_nao_e_engolido() =>
        Assert.Throws<NotSupportedException>(() => new VerificadorDeWebView2(() => throw new NotSupportedException()).VersaoInstalada());
}
